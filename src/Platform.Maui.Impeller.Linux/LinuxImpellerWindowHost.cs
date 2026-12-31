using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.LinuxHost;
using Microsoft.Maui.Platform.Impeller.Interop;

namespace Microsoft.Maui.Platform.Impeller.Linux;

/// <summary>
/// One MAUI window on Linux: a GTK 4 window whose content is a GtkGLArea (an OpenGL ES context) Impeller draws into with
/// its OpenGL ES backend. Impeller has no CPU renderer: without OpenGL ES the window shows nothing and says why.
/// </summary>
/// <remarks>
/// The page's MenuBarItems are drawn by the backend along the top of the window (the web host does the same), with
/// their keyboard accelerators: GTK 4 has no global menu bar, and a GtkPopoverMenuBar would sit outside the scene.
/// </remarks>
public sealed class LinuxImpellerWindowHost : IImpellerWindowHost, IImpellerPositionedWindowHost, IImpellerFullScreenWindowHost, IImpellerNativeViews, ILinuxDropSink
{
	readonly LinuxImpellerApplication _application;
	readonly Gtk.ApplicationWindow _window;
	readonly Gtk.Widget _surface;
	readonly Gtk.Overlay _overlay;
	// Web views over the canvas (created with the first one).
	readonly LinuxHost.LinuxNativeLayer _nativeLayer;
	readonly LinuxHost.LinuxTouchTracker _touches = new();
	readonly Gtk.GLArea _glArea;
	// The last frame, kept for partial repaints (the GLArea's buffers don't keep their contents between renders).
	readonly ImpellerRetainedSurface _retained = new();
	readonly Gtk.IMMulticontext _im;
	readonly Gdk.Clipboard _clipboard;
	readonly Dictionary<ImpellerCursor, Gdk.Cursor?> _cursors = new();
	ImpellerRoot? _root;
	Accessibility.LinuxAccessibility? _accessibility;
	bool _glFailed;
	int _pixelWidth;
	int _pixelHeight;
	bool _closing;

	public LinuxImpellerWindowHost(LinuxImpellerApplication application, IWindow virtualWindow)
	{
		_application = application;
		var width = virtualWindow.Width > 0 && double.IsFinite(virtualWindow.Width) ? virtualWindow.Width : 1024;
		var height = virtualWindow.Height > 0 && double.IsFinite(virtualWindow.Height) ? virtualWindow.Height : 720;
		_window = Gtk.ApplicationWindow.New(application.GtkApplication);
		_window.SetTitle(virtualWindow is ITitledElement { Title: { Length: > 0 } title } ? title : DefaultTitle);
		_window.SetDefaultSize((int)width, (int)height);
		_window.SetSizeRequest(320, 240);

		_glArea = Gtk.GLArea.New();
		// Impeller draws with OpenGL ES (GTK gives desktop GL by default).
		_glArea.SetAllowedApis(Gdk.GLAPI.Gles);
		_glArea.SetHasStencilBuffer(true);
		_glArea.SetHasDepthBuffer(false);
		// Draw when the scene asks (QueueRender), not on every widget redraw.
		_glArea.SetAutoRender(false);
		_glArea.OnRender += (_, _) => RenderGl();
		_glArea.OnResize += (_, args) =>
		{
			_pixelWidth = args.Width;
			_pixelHeight = args.Height;
			_root?.OnHostResized();
		};
		_glArea.OnUnrealize += (_, _) => ReleaseGl();
		_surface = _glArea;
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
		_nativeLayer = new LinuxHost.LinuxNativeLayer(_overlay.Handle.DangerousGetHandle());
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

	internal ImpellerRoot? Root => _root;

	/// <summary>The GTK window (for platform code: dialogs' transient parent, window icons).</summary>
	public Gtk.Window Window => _window;

	/// <summary>The widget the scene is drawn into and input enters through.</summary>
	public Gtk.Widget Surface => _surface;

	/// <summary>Whether the window is on screen (its frame clock runs).</summary>
	internal bool IsMapped => !_closing && _surface.GetMapped();

	internal uint AddTickCallback(Func<bool> callback) => _surface.AddTickCallback((_, _) => callback());

	internal void RemoveTickCallback(uint id) => _surface.RemoveTickCallback(id);

	public void Attach(ImpellerRoot root)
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

	/// <summary>
	/// Device pixels per unit: the GLArea's framebuffer over its size in units once it has rendered (the scene must
	/// fill the buffer GTK gives it, and whether that buffer follows a fractional scale, wp_fractional_scale_v1 on
	/// Wayland, or the next integer one depends on the GTK version and backend), else the surface's (possibly
	/// fractional) scale, else GTK's integer scale factor.
	/// </summary>
	public double Scale
	{
		get
		{
			var width = _surface.GetWidth();
			if (_pixelWidth > 0 && width > 0)
				return _pixelWidth / (double)width;
			var surface = _window.GetSurface();
			var scale = surface?.GetScale() ?? 0;
			return scale > 0 ? scale : Math.Max(1, _surface.GetScaleFactor());
		}
	}

	/// <summary>
	/// "Wayland wayland-0" or "X11 :99": the display GDK opened (GDK_BACKEND, else WAYLAND_DISPLAY, else DISPLAY). X11
	/// display names start with a colon or a host name and colon; Wayland's are socket names.
	/// </summary>
	internal string DisplayServer
	{
		get
		{
			var name = _window.GetDisplay().GetName();
			return name.Contains(':') ? "X11 " + name : "Wayland " + name;
		}
	}

	public void RequestFrame()
	{
		if (_closing || _glFailed)
			return;
		// GTK drops a render queued from inside the render signal (it clears its flag once the signal returns): ask
		// again on the next frame instead.
		if (_inRender)
			_renderAgain = true;
		else
			_glArea.QueueRender();
	}

	public void SetCursor(ImpellerCursor cursor)
	{
		if (!_cursors.TryGetValue(cursor, out var gdkCursor))
		{
			var name = cursor switch
			{
				ImpellerCursor.Hand => "pointer",
				ImpellerCursor.IBeam => "text",
				ImpellerCursor.Move => "move",
				ImpellerCursor.ResizeHorizontal => "ew-resize",
				ImpellerCursor.ResizeVertical => "ns-resize",
				ImpellerCursor.NotAllowed => "not-allowed",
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

	public IImpellerClipboard Clipboard { get; }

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
		_nativeLayer.Dispose();
		_application.OnHostClosed(this);
		_window.Destroy();
	}

	void OnClosed()
	{
		if (_closing)
			return;
		_closing = true;
		DisposeAccessibility();
		_nativeLayer.Dispose();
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

	bool RenderGl()
	{
		_inRender = true;
		_renderAgain = false;
		try
		{
			RenderGlFrame();
		}
		finally
		{
			_inRender = false;
		}
		if (_renderAgain && _glArea is not null && !_glFailed)
		{
			_renderAgain = false;
			_surface.AddTickCallback((_, _) =>
			{
				if (!_closing)
					_glArea.QueueRender();
				return false;
			});
		}
		return true;
	}

	unsafe void RenderGlFrame()
	{
		if (_root is not { } root)
			return;
		if (_glArea.GetError() is { } error)
		{
			Fail($"GtkGLArea has no OpenGL ES context ({error.Message})");
			return;
		}
		try
		{
			if (!LinuxImpellerGraphics.EnsureContext())
			{
				Fail("Impeller could not create an OpenGL ES context on GTK's");
				return;
			}
			LinuxImpellerGraphics.CurrentArea = _glArea;
			var scale = Scale;
			var width = _pixelWidth > 0 ? _pixelWidth : (int)Math.Ceiling(_surface.GetWidth() * scale);
			var height = _pixelHeight > 0 ? _pixelHeight : (int)Math.Ceiling(_surface.GetHeight() * scale);
			if (width <= 0 || height <= 0)
				return;

			// GTK's framebuffer for this render, read before Impeller draws offscreen (which binds its own).
			var framebuffer = LinuxGl.CurrentFramebuffer();

			// The scene repaints its damage into an offscreen surface that keeps the last frame, then the whole surface
			// is drawn into the GLArea's framebuffer (each render gets a buffer whose contents are undefined).
			var retained = _retained.Acquire(width, height, out var preserved);
			var displayList = default(ImpellerDisplayList);
			using (var canvas = new ImpellerCanvas(RenderRect.Create(width, height)))
			{
				root.RenderFrameRetained(canvas, retained && preserved);
				if (retained)
					_retained.Draw(canvas);
				else
					displayList = canvas.TakeDisplayList();
			}
			var size = new ImpellerISize { width = width, height = height };
			var surface = ImpellerApi.ImpellerSurfaceCreateWrappedFBONew(ImpellerGraphics.Context, (ulong)framebuffer, ImpellerPixelFormat.RGBA8888, &size);
			if (surface.IsNull)
			{
				if (!displayList.IsNull)
					ImpellerApi.ImpellerDisplayListRelease(displayList);
				Fail("Impeller could not wrap the GLArea's framebuffer");
				return;
			}
			try
			{
				if (retained)
					_retained.Present(surface);
				else
					ImpellerApi.ImpellerSurfaceDrawDisplayList(surface, displayList);
			}
			finally
			{
				if (!displayList.IsNull)
					ImpellerApi.ImpellerDisplayListRelease(displayList);
				ImpellerApi.ImpellerSurfaceRelease(surface);
			}
			if (!_loggedRenderer)
			{
				_loggedRenderer = true;
				Console.WriteLine($"[maui-impeller] Drawing with Impeller OpenGL ES: {LinuxGl.Describe()} on {DisplayServer}, scale {Scale:0.###} ({width}x{height} px)");
			}
		}
		catch (Exception ex)
		{
			_retained.Invalidate();
			ImpellerDiagnostics.ReportUnhandled("frame", ex);
		}
	}

	static bool _loggedRenderer;

	void ReleaseGl()
	{
		_glArea.MakeCurrent();
		_retained.Dispose();
		if (LinuxImpellerGraphics.CurrentArea == _glArea)
			LinuxImpellerGraphics.CurrentArea = null;
	}

	/// <summary>No usable OpenGL ES context: Impeller can't draw this window (it has no CPU renderer).</summary>
	void Fail(string reason)
	{
		if (_glFailed)
			return;
		_glFailed = true;
		Console.Error.WriteLine($"[maui-impeller] {reason}: this window can't be drawn. Impeller needs OpenGL ES 3 (Mesa's llvmpipe works without a GPU).");
	}

	// ── Input ───────────────────────────────────────────────────────────────

	Point _pointer;
	ImpellerPointerButtons _dragButton;
	ImpellerPointerDevice _dragDevice;
	bool _dragging;
	Point _dragStart;

	// ── Drags from outside the app (ILinuxDropSink): surface points, as pointer input ──

	ImpellerExternalDrag? _externalDrag;

	void ILinuxDropSink.DragEnter()
	{
		_externalDrag?.Leave();
		_externalDrag = _root is { } root ? new ImpellerExternalDrag(root) : null;
	}

	DataPackageOperation ILinuxDropSink.DragOver(double x, double y)
	{
		if (_externalDrag is null && _root is { } root)
			_externalDrag = new ImpellerExternalDrag(root);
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
		var drag = _externalDrag ?? (_root is { } root ? new ImpellerExternalDrag(root) : null);
		_externalDrag = null;
		if (drag is null)
			return false;
		var point = new Point(x, y);
		if (drag.Over(point) == DataPackageOperation.None)
		{
			drag.Leave();
			return false;
		}
		var files = paths.Select(path => ImpellerDroppedFile.FromPath(path)).ToList();
		drag.Drop(point, text, files).ContinueWith(
			t => ImpellerDiagnostics.ReportUnhandled("drop", t.Exception!), CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
		return true;
	}

	void AttachInput()
	{
		// Touchscreens: every finger its own pointer (two make a pinch). In the capture phase, so the drag gesture
		// below only ever sees the mouse and the pen.
		var touch = Gtk.EventControllerLegacy.New();
		touch.SetPropagationPhase(Gtk.PropagationPhase.Capture);
		// The event comes from the controller: GirCore 0.8 can't read the signal's GdkEvent argument.
		touch.OnEvent += (controller, _) => controller.GetCurrentEvent() is { } e && _touches.Handle(e, _window, _surface, OnTouch, OnTouchpadPinch);
		_surface.AddController(touch);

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
				_root?.OnPointerMoved(1, _pointer, ImpellerPointerDevice.Mouse, ImpellerPointerButtons.None, Modifiers(controller.GetCurrentEventState()));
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
			if (_nativeLayer.HasFocus(_window.Handle.DangerousGetHandle()))
				return;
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

	// A touchpad pinch, as the Ctrl+wheel steps the scene's pinch recognizers take for a desktop zoom gesture.
	void OnTouchpadPinch(double x, double y, double wheelDeltaY, Gdk.ModifierType state)
		=> _root?.OnPointerWheel(new Point(x, y), new Vector2(0, (float)wheelDeltaY), Modifiers(state) | ImpellerKeyModifiers.Control, precise: true);

	void OnTouch(LinuxHost.LinuxTouchTracker.Phase phase, long id, double x, double y, Gdk.ModifierType state)
	{
		var point = new Point(x, y);
		switch (phase)
		{
			case LinuxHost.LinuxTouchTracker.Phase.Began:
				_surface.GrabFocus();
				_root?.OnPointerPressed(id, point, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, Modifiers(state));
				break;
			case LinuxHost.LinuxTouchTracker.Phase.Moved:
				_root?.OnPointerMoved(id, point, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, Modifiers(state));
				break;
			case LinuxHost.LinuxTouchTracker.Phase.Ended:
				_root?.OnPointerReleased(id, point, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, Modifiers(state));
				break;
			default:
				_root?.OnPointerCanceled(id);
				break;
		}
	}

	// ── Web views ───────────────────────────────────────────────────────────

	public IImpellerWebView? CreateWebView() => CreateNativeView(static layer => new LinuxHost.LinuxWebView(layer));

	public IImpellerHybridWebView? CreateHybridWebView() => CreateNativeView(static layer => LinuxHost.LinuxHybridWebView.Create(layer));

	/// <summary>A GTK widget (<see cref="Gtk.Widget"/>) shown over the canvas, following the node it's given to.</summary>
	public IImpellerNativeView? CreatePlatformView(object platformView)
	{
		if (_closing || platformView is not Gtk.Widget widget || !LinuxHost.LinuxNativeLayer.IsSupported)
			return null;
		return new LinuxHost.LinuxPlatformViewSlot(_nativeLayer, widget);
	}

	/// <summary>A WebKitGTK view, or null (the node draws a placeholder) when WebKitGTK 6 isn't installed.</summary>
	T? CreateNativeView<T>(Func<LinuxHost.LinuxNativeLayer, T> create) where T : class
	{
		if (_closing)
			return null;
		if (!LinuxHost.WebKitNative.IsAvailable)
		{
			WarnNoWebKit();
			return null;
		}
		if (!LinuxHost.LinuxNativeLayer.IsSupported)
			return null;
		try
		{
			return create(_nativeLayer);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("Creating a web view", ex);
			return null;
		}
	}

	static bool _warnedNoWebKit;

	static void WarnNoWebKit()
	{
		if (_warnedNoWebKit)
			return;
		_warnedNoWebKit = true;
		Console.Error.WriteLine("[maui-linux] WebView and HybridWebView need WebKitGTK 6 (libwebkitgtk-6.0-4 on Debian/Ubuntu, webkitgtk6.0 on Fedora): showing placeholders.");
	}

	bool OnKeyPressed(Gtk.EventControllerKey controller, uint keyval, Gdk.ModifierType state)
	{
		var root = _root;
		// A web view has the keyboard: its keys bubble up here, but they're the page's.
		if (root is null || _nativeLayer.HasFocus(_window.Handle.DangerousGetHandle()))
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
		if (modifiers.HasFlag(ImpellerKeyModifiers.Control) || modifiers.HasFlag(ImpellerKeyModifiers.Alt) || modifiers.HasFlag(ImpellerKeyModifiers.Meta))
			return false;
		var code = Gdk.Functions.KeyvalToUnicode(keyval);
		if (code < 0x20 || code == 0x7F)
			return false;
		root.OnTextInput(char.ConvertFromUtf32((int)code));
		return true;
	}

	// ── Keyboard and the input method ───────────────────────────────────────

	/// <summary>The focused text field, or null: typing then only goes to key handlers.</summary>
	internal ImpellerTextInputState? TextInput { get; private set; }

	public void UpdateTextInput(ImpellerTextInputState? state)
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

	static long PointerId(ImpellerPointerDevice device) => device == ImpellerPointerDevice.Touch ? 2 : 1;

	static ImpellerPointerDevice Device(Gtk.Gesture gesture)
	{
		var source = gesture.GetCurrentEventDevice()?.GetSource();
		return source switch
		{
			Gdk.InputSource.Touchscreen => ImpellerPointerDevice.Touch,
			Gdk.InputSource.Pen => ImpellerPointerDevice.Pen,
			_ => ImpellerPointerDevice.Mouse,
		};
	}

	static ImpellerPointerButtons Button(uint button) => button switch
	{
		2 => ImpellerPointerButtons.Middle,
		3 => ImpellerPointerButtons.Secondary,
		_ => ImpellerPointerButtons.Primary,
	};

	static ImpellerKeyModifiers Modifiers(Gdk.ModifierType state)
	{
		var m = ImpellerKeyModifiers.None;
		if (state.HasFlag(Gdk.ModifierType.ShiftMask)) m |= ImpellerKeyModifiers.Shift;
		if (state.HasFlag(Gdk.ModifierType.ControlMask)) m |= ImpellerKeyModifiers.Control;
		if (state.HasFlag(Gdk.ModifierType.AltMask)) m |= ImpellerKeyModifiers.Alt;
		if (state.HasFlag(Gdk.ModifierType.SuperMask) || state.HasFlag(Gdk.ModifierType.MetaMask)) m |= ImpellerKeyModifiers.Meta;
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
sealed class LinuxClipboard(Gdk.Clipboard clipboard) : IImpellerClipboard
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
