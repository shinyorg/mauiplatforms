using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.LinuxHost;

namespace Microsoft.Maui.Platform.MauiGraphics.Linux;

/// <summary>
/// One MAUI window on Linux: a GTK 4 window whose content is a GtkDrawingArea that Microsoft.Maui.Graphics draws into
/// with Cairo (<see cref="CairoCanvas"/>).
/// </summary>
/// <remarks>
/// The page's MenuBarItems are drawn by the backend along the top of the window (the web host does the same), with
/// their keyboard accelerators: GTK 4 has no global menu bar, and a GtkPopoverMenuBar would sit outside the scene.
/// </remarks>
public sealed class LinuxMgWindowHost : IMgWindowHost, IMgPositionedWindowHost, IMgFullScreenWindowHost, ILinuxDropSink
{
	readonly LinuxMgApplication _application;
	readonly Gtk.ApplicationWindow _window;
	readonly Gtk.Widget _surface;
	readonly Gtk.Overlay _overlay;
	readonly Gtk.DrawingArea _area;
	readonly Gtk.IMMulticontext _im;
	readonly Gdk.Clipboard _clipboard;
	readonly Dictionary<MgCursor, Gdk.Cursor?> _cursors = new();
	MgRoot? _root;
	Accessibility.LinuxAccessibility? _accessibility;
	bool _closing;

	public LinuxMgWindowHost(LinuxMgApplication application, IWindow virtualWindow)
	{
		_application = application;
		var width = virtualWindow.Width > 0 && double.IsFinite(virtualWindow.Width) ? virtualWindow.Width : 1024;
		var height = virtualWindow.Height > 0 && double.IsFinite(virtualWindow.Height) ? virtualWindow.Height : 720;
		_window = Gtk.ApplicationWindow.New(application.GtkApplication);
		_window.SetTitle(virtualWindow is ITitledElement { Title: { Length: > 0 } title } ? title : DefaultTitle);
		_window.SetDefaultSize((int)width, (int)height);
		_window.SetSizeRequest(320, 240);

		_area = Gtk.DrawingArea.New();
		_area.SetDrawFunc((_, context, width, height) => Draw(context, width, height));
		_area.OnResize += (_, _) => _root?.OnHostResized();
		_surface = _area;
		_surface.SetHexpand(true);
		_surface.SetVexpand(true);
		_surface.SetFocusable(true);
		_surface.SetCanFocus(true);
		_surface.SetFocusOnClick(true);
		_surface.OnNotify += (_, args) =>
		{
			if (args.Pspec.GetName() == "scale-factor")
				_root?.OnHostResized();
		};
		// The surface, with the accessibility layer (invisible proxy widgets, see LinuxAccessibility) over it.
		_overlay = Gtk.Overlay.New();
		_overlay.SetChild(_surface);
		_window.SetChild(_overlay);
		_clipboard = _surface.GetClipboard();
		Clipboard = new LinuxClipboard(_clipboard);

		_im = Gtk.IMMulticontext.New();
		_im.SetClientWidget(_surface);
		_im.SetUsePreedit(true);
		AttachInput();

		_window.OnCloseRequest += (_, _) =>
		{
			OnClosed();
			return false;
		};
		_window.OnNotify += (_, args) =>
		{
			switch (args.Pspec.GetName())
			{
				case "is-active":
					OnActiveChanged();
					break;
				case "fullscreened":
					FullScreenChanged?.Invoke(this, EventArgs.Empty);
					break;
				case "default-width":
				case "default-height":
					// Before the first allocation the requested size stands in for the widget's.
					if (_surface.GetWidth() <= 0)
						_root?.OnHostResized();
					break;
			}
		};
		_window.Present();
		_surface.GrabFocus();
	}

	static string DefaultTitle => LinuxAppInfo.Setting("ApplicationTitle") ?? System.Diagnostics.Process.GetCurrentProcess().ProcessName;

	internal MgRoot? Root => _root;

	/// <summary>The GTK window (for platform code: dialogs' transient parent, window icons).</summary>
	public Gtk.Window Window => _window;

	/// <summary>The widget the scene is drawn into and input enters through.</summary>
	public Gtk.Widget Surface => _surface;

	/// <summary>Whether the window is on screen (its frame clock runs).</summary>
	internal bool IsMapped => !_closing && _surface.GetMapped();

	internal uint AddTickCallback(Func<bool> callback) => _surface.AddTickCallback((_, _) => callback());

	internal void RemoveTickCallback(uint id) => _surface.RemoveTickCallback(id);

	public void Attach(MgRoot root)
	{
		_root = root;
		_accessibility?.Dispose();
		_accessibility = Accessibility.LinuxAccessibility.TryCreate(_surface, _overlay, root);
	}

	public Size Size
	{
		get
		{
			var width = _surface.GetWidth();
			var height = _surface.GetHeight();
			if (width > 0 && height > 0)
				return new Size(width, height);
			_window.GetDefaultSize(out var w, out var h);
			return new Size(Math.Max(1, w), Math.Max(1, h));
		}
	}

	/// <summary>Device pixels per unit: the surface's (possibly fractional) scale, else GTK's integer scale factor.</summary>
	public double Scale
	{
		get
		{
			var surface = _window.GetSurface();
			var scale = surface?.GetScale() ?? 0;
			return scale > 0 ? scale : Math.Max(1, _surface.GetScaleFactor());
		}
	}

	public void RequestFrame()
	{
		if (_closing)
			return;
		// GTK drops a redraw queued from inside the draw function: ask again on the next frame instead.
		if (_inRender)
			_renderAgain = true;
		else
			_area.QueueDraw();
	}

	public void SetCursor(MgCursor cursor)
	{
		if (!_cursors.TryGetValue(cursor, out var gdkCursor))
		{
			var name = cursor switch
			{
				MgCursor.Hand => "pointer",
				MgCursor.IBeam => "text",
				MgCursor.Move => "move",
				MgCursor.ResizeHorizontal => "ew-resize",
				MgCursor.ResizeVertical => "ns-resize",
				MgCursor.NotAllowed => "not-allowed",
				_ => "default",
			};
			gdkCursor = Gdk.Cursor.NewFromName(name, null);
			_cursors[cursor] = gdkCursor;
		}
		_surface.SetCursor(gdkCursor);
	}

	/// <summary>
	/// The window's content size. GTK 4 doesn't let apps place their windows (Wayland has no global coordinates), so the
	/// position is always reported as 0,0 and Window.X/Y are ignored; Width and Height resize the window.
	/// </summary>
	public Rect WindowFrame => new(Point.Zero, Size);

	public void SetWindowFrame(Rect frame)
	{
		if (frame.Width > 0 && frame.Height > 0 && double.IsFinite(frame.Width) && double.IsFinite(frame.Height))
			_window.SetDefaultSize((int)frame.Width, (int)frame.Height);
	}

	public void SetTitle(string? title) => _window.SetTitle(string.IsNullOrEmpty(title) ? DefaultTitle : title);

	public IMgClipboard Clipboard { get; }

	// ── Fullscreen ──────────────────────────────────────────────────────────

	public bool IsFullScreen => _window.IsFullscreen();

	public event EventHandler? FullScreenChanged;

	public void SetFullScreen(bool fullScreen)
	{
		if (fullScreen == IsFullScreen)
			return;
		if (fullScreen)
			_window.Fullscreen();
		else
			_window.Unfullscreen();
	}

	public void Close()
	{
		if (_closing)
			return;
		_closing = true;
		DisposeAccessibility();
		_application.OnHostClosed(this);
		_window.Destroy();
	}

	void OnClosed()
	{
		if (_closing)
			return;
		_closing = true;
		DisposeAccessibility();
		_application.OnHostClosed(this);
		if (_root is { } root)
			_application.OnWindowClosed(root);
	}

	void DisposeAccessibility()
	{
		_accessibility?.Dispose();
		_accessibility = null;
	}

	void OnActiveChanged()
	{
		if (_root is not { } root || _closing)
			return;
		if (_window.IsActive)
			_application.OnWindowActivated(root);
		else
			_application.OnWindowDeactivated(root);
	}

	// ── Drawing ─────────────────────────────────────────────────────────────

	bool _inRender;
	bool _renderAgain;
	readonly CairoCanvas _canvas = new(null!);

	/// <summary>
	/// The drawing area's draw function: the scene records the window in device pixels, then plays through
	/// Microsoft.Maui.Graphics into GTK's Cairo context (which is in units: scaled back down).
	/// </summary>
	void Draw(Cairo.Context context, int width, int height)
	{
		_inRender = true;
		_renderAgain = false;
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		try
		{
			if (_root is { } root && width > 0 && height > 0)
			{
				var scale = Scale;
				var pixelWidth = (int)Math.Ceiling(width * scale);
				var pixelHeight = (int)Math.Ceiling(height * scale);
				RenderPicture picture;
				using (var recorder = new MgCanvas(RenderRect.Create(pixelWidth, pixelHeight)))
				{
					root.RenderFrame(recorder);
					picture = recorder.EndRecording();
				}
				context.Save();
				context.Scale(1 / scale, 1 / scale);
				_canvas.Context = context;
				_canvas.DisplayScale = (float)scale;
				new MgCanvasPlayer(_canvas, MgGraphics.Platform).Play(picture);
				context.Restore();
				MgFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
			}
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled("frame", ex);
		}
		finally
		{
			_inRender = false;
		}
		if (_renderAgain)
		{
			_renderAgain = false;
			_surface.AddTickCallback((_, _) =>
			{
				if (!_closing)
					_area.QueueDraw();
				return false;
			});
		}
	}

	// ── Input ───────────────────────────────────────────────────────────────

	Point _pointer;
	MgPointerButtons _dragButton;
	MgPointerDevice _dragDevice;
	bool _dragging;
	Point _dragStart;

	// ── Drags from outside the app (ILinuxDropSink): surface points, as pointer input ──

	MgExternalDrag? _externalDrag;

	void ILinuxDropSink.DragEnter()
	{
		_externalDrag?.Leave();
		_externalDrag = _root is { } root ? new MgExternalDrag(root) : null;
	}

	DataPackageOperation ILinuxDropSink.DragOver(double x, double y)
	{
		if (_externalDrag is null && _root is { } root)
			_externalDrag = new MgExternalDrag(root);
		return _externalDrag?.Over(new Point(x, y)) ?? DataPackageOperation.None;
	}

	void ILinuxDropSink.DragLeave()
	{
		_externalDrag?.Leave();
		_externalDrag = null;
	}

	bool ILinuxDropSink.Drop(double x, double y, string? text, IReadOnlyList<string> paths)
	{
		// GTK may say the drag left before it has read the data and raised the drop: start the drag again then.
		var drag = _externalDrag ?? (_root is { } root ? new MgExternalDrag(root) : null);
		_externalDrag = null;
		if (drag is null)
			return false;
		var point = new Point(x, y);
		if (drag.Over(point) == DataPackageOperation.None)
		{
			drag.Leave();
			return false;
		}
		var files = paths.Select(path => MgDroppedFile.FromPath(path)).ToList();
		drag.Drop(point, text, files).ContinueWith(
			t => MgDiagnostics.ReportUnhandled("drop", t.Exception!), CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
		return true;
	}

	void AttachInput()
	{
		// Presses, drags and releases of any button (and single-finger touch): GtkGestureClick would stop reporting
		// once the pointer moves, so a drag gesture carries the whole press.
		var drag = Gtk.GestureDrag.New();
		drag.SetButton(0);
		drag.OnDragBegin += (gesture, args) =>
		{
			_dragStart = new Point(args.StartX, args.StartY);
			_pointer = _dragStart;
			_dragButton = Button(gesture.GetCurrentButton());
			_dragDevice = Device(gesture);
			_dragging = true;
			_surface.GrabFocus();
			_root?.OnPointerPressed(PointerId(_dragDevice), _dragStart, _dragDevice, _dragButton, Modifiers(gesture.GetCurrentEventState()));
		};
		drag.OnDragUpdate += (gesture, args) =>
		{
			_pointer = new Point(_dragStart.X + args.OffsetX, _dragStart.Y + args.OffsetY);
			_root?.OnPointerMoved(PointerId(_dragDevice), _pointer, _dragDevice, _dragButton, Modifiers(gesture.GetCurrentEventState()));
		};
		drag.OnDragEnd += (gesture, args) =>
		{
			_pointer = new Point(_dragStart.X + args.OffsetX, _dragStart.Y + args.OffsetY);
			_dragging = false;
			_root?.OnPointerReleased(PointerId(_dragDevice), _pointer, _dragDevice, _dragButton, Modifiers(gesture.GetCurrentEventState()));
		};
		drag.OnCancel += (_, _) =>
		{
			if (!_dragging)
				return;
			_dragging = false;
			_root?.OnPointerCanceled(PointerId(_dragDevice));
		};
		_surface.AddController(drag);

		var motion = Gtk.EventControllerMotion.New();
		motion.OnMotion += (controller, args) =>
		{
			_pointer = new Point(args.X, args.Y);
			if (!_dragging)
				_root?.OnPointerMoved(1, _pointer, MgPointerDevice.Mouse, MgPointerButtons.None, Modifiers(controller.GetCurrentEventState()));
		};
		motion.OnLeave += (_, _) =>
		{
			if (!_dragging)
				_root?.OnPointerExitedWindow();
		};
		_surface.AddController(motion);

		var scroll = Gtk.EventControllerScroll.New(Gtk.EventControllerScrollFlags.Vertical | Gtk.EventControllerScrollFlags.Horizontal);
		scroll.OnScroll += (controller, args) =>
		{
			// Touchpads report pixels (smooth scrolling); mouse wheels report steps.
			var precise = controller.GetUnit() == Gdk.ScrollUnit.Surface;
			var factor = precise ? 1 : 48;
			var delta = new Vector2(args.Dx * factor, args.Dy * factor);
			return _root?.OnPointerWheel(_pointer, delta, Modifiers(controller.GetCurrentEventState()), precise) ?? false;
		};
		_surface.AddController(scroll);

		// Files and text dragged in from outside the app (a file manager, a browser).
		LinuxDropTarget.Attach(_surface, this);

		var keys = Gtk.EventControllerKey.New();
		keys.OnKeyPressed += (controller, args) => OnKeyPressed(controller, args.Keyval, args.State);
		keys.OnKeyReleased += (controller, args) =>
		{
			if (TextInput is not null && controller.GetCurrentEvent() is { } e && _im.FilterKeypress(e))
				return;
			_root?.OnKeyUp(KeyName(args.Keyval), Modifiers(args.State));
		};
		// On the overlay, not the surface: when the scene's focused item has its accessibility proxy focused (see
		// LinuxAccessibility.SyncFocus), key events bubble up to the overlay from the proxy, as they do from the surface.
		_overlay.AddController(keys);

		var focus = Gtk.EventControllerFocus.New();
		focus.OnEnter += (_, _) =>
		{
			if (TextInput is not null)
				_im.FocusIn();
		};
		focus.OnLeave += (_, _) => _im.FocusOut();
		_overlay.AddController(focus);

		_im.OnCommit += (_, args) =>
		{
			if (_composing)
			{
				_composing = false;
				_root?.OnCompositionChanged("", 0);
			}
			if (!string.IsNullOrEmpty(args.Str))
				_root?.OnTextInput(args.Str);
		};
		_im.OnPreeditChanged += (_, _) =>
		{
			_im.GetPreeditString(out var text, out _, out var cursor);
			_composing = !string.IsNullOrEmpty(text);
			// GTK counts the cursor in characters; the scene in UTF-16 units.
			_root?.OnCompositionChanged(text ?? "", Utf16Index(text ?? "", cursor));
		};
		_im.OnPreeditEnd += (_, _) =>
		{
			if (!_composing)
				return;
			_composing = false;
			_root?.OnCompositionChanged("", 0);
		};
		_im.OnRetrieveSurrounding += (_, _) =>
		{
			if (TextInput is not { } state)
				return false;
			_im.SetSurrounding(state.Text, -1, Utf8Index(state.Text, state.SelectionStart));
			return true;
		};
	}

	bool _composing;

	bool OnKeyPressed(Gtk.EventControllerKey controller, uint keyval, Gdk.ModifierType state)
	{
		var root = _root;
		if (root is null)
			return false;
		var e = controller.GetCurrentEvent();
		// While the input method composes it gets the keys first (Enter commits, Escape cancels).
		if (_composing && e is not null && _im.FilterKeypress(e))
			return true;
		var modifiers = Modifiers(state);
		if (root.OnKeyDown(KeyName(keyval), modifiers, false))
			return true;
		if (TextInput is null)
			return false;
		if (e is not null && _im.FilterKeypress(e))
			return true;
		// No input method took it: a printable key types its character (shortcuts with Ctrl or Alt don't).
		if (modifiers.HasFlag(MgKeyModifiers.Control) || modifiers.HasFlag(MgKeyModifiers.Alt) || modifiers.HasFlag(MgKeyModifiers.Meta))
			return false;
		var code = Gdk.Functions.KeyvalToUnicode(keyval);
		if (code < 0x20 || code == 0x7F)
			return false;
		root.OnTextInput(char.ConvertFromUtf32((int)code));
		return true;
	}

	// ── Keyboard and the input method ───────────────────────────────────────

	/// <summary>The focused text field, or null: typing then only goes to key handlers.</summary>
	internal MgTextInputState? TextInput { get; private set; }

	public void UpdateTextInput(MgTextInputState? state)
	{
		var had = TextInput is not null;
		TextInput = state;
		if (state is null)
		{
			if (had)
			{
				_im.Reset();
				_im.FocusOut();
			}
			return;
		}
		if (!had)
			_im.FocusIn();
		var caret = state.CaretBounds;
		var rect = new Gdk.Rectangle
		{
			X = (int)caret.X,
			Y = (int)caret.Y,
			Width = Math.Max(1, (int)caret.Width),
			Height = Math.Max(1, (int)caret.Height),
		};
		_im.SetCursorLocation(rect);
	}

	static int Utf16Index(string text, int characters)
	{
		var index = 0;
		var count = 0;
		while (index < text.Length && count < characters)
		{
			index += char.IsSurrogatePair(text, index) ? 2 : 1;
			count++;
		}
		return index;
	}

	static int Utf8Index(string text, int utf16Index)
		=> System.Text.Encoding.UTF8.GetByteCount(text.AsSpan(0, Math.Clamp(utf16Index, 0, text.Length)));

	static long PointerId(MgPointerDevice device) => device == MgPointerDevice.Touch ? 2 : 1;

	static MgPointerDevice Device(Gtk.Gesture gesture)
	{
		var source = gesture.GetCurrentEventDevice()?.GetSource();
		return source switch
		{
			Gdk.InputSource.Touchscreen => MgPointerDevice.Touch,
			Gdk.InputSource.Pen => MgPointerDevice.Pen,
			_ => MgPointerDevice.Mouse,
		};
	}

	static MgPointerButtons Button(uint button) => button switch
	{
		2 => MgPointerButtons.Middle,
		3 => MgPointerButtons.Secondary,
		_ => MgPointerButtons.Primary,
	};

	static MgKeyModifiers Modifiers(Gdk.ModifierType state)
	{
		var m = MgKeyModifiers.None;
		if (state.HasFlag(Gdk.ModifierType.ShiftMask)) m |= MgKeyModifiers.Shift;
		if (state.HasFlag(Gdk.ModifierType.ControlMask)) m |= MgKeyModifiers.Control;
		if (state.HasFlag(Gdk.ModifierType.AltMask)) m |= MgKeyModifiers.Alt;
		if (state.HasFlag(Gdk.ModifierType.SuperMask) || state.HasFlag(Gdk.ModifierType.MetaMask)) m |= MgKeyModifiers.Meta;
		return m;
	}

	/// <summary>GDK key values as the scene names keys (the DOM's KeyboardEvent.key names).</summary>
	static string KeyName(uint keyval) => keyval switch
	{
		0xff0d or 0xff8d => "Enter",
		0xff09 or 0xfe20 => "Tab",
		0x020 => " ",
		0xff08 => "Backspace",
		0xff1b => "Escape",
		0xffff or 0xff9f => "Delete",
		0xff50 or 0xff95 => "Home",
		0xff57 or 0xff9c => "End",
		0xff55 or 0xff9a => "PageUp",
		0xff56 or 0xff9b => "PageDown",
		0xff51 or 0xff96 => "ArrowLeft",
		0xff53 or 0xff98 => "ArrowRight",
		0xff52 or 0xff97 => "ArrowUp",
		0xff54 or 0xff99 => "ArrowDown",
		0xff63 or 0xff9e => "Insert",
		>= 0xffbe and <= 0xffc9 => "F" + (keyval - 0xffbe + 1),
		0xffe1 or 0xffe2 => "Shift",
		0xffe3 or 0xffe4 => "Control",
		0xffe9 or 0xffea => "Alt",
		0xffeb or 0xffec or 0xffe7 or 0xffe8 => "Meta",
		_ => Printable(keyval),
	};

	static string Printable(uint keyval)
	{
		var code = Gdk.Functions.KeyvalToUnicode(keyval);
		return code >= 0x20 && code != 0x7F ? char.ConvertFromUtf32((int)code) : Gdk.Functions.KeyvalName(keyval) ?? "";
	}
}

/// <summary>The desktop clipboard (GdkClipboard): text only.</summary>
sealed class LinuxClipboard(Gdk.Clipboard clipboard) : IMgClipboard
{
	public async Task<string?> GetTextAsync()
	{
		try
		{
			return await clipboard.ReadTextAsync();
		}
		catch (Exception)
		{
			// Empty, or holding something that isn't text.
			return null;
		}
	}

	public Task SetTextAsync(string? text)
	{
		clipboard.SetText(text ?? string.Empty);
		return Task.CompletedTask;
	}
}
