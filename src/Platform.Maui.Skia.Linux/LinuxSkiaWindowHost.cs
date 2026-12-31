using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.LinuxHost;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Linux;

/// <summary>
/// One MAUI window on Linux: a GTK 4 window whose content is a GtkGLArea Skia draws into with Ganesh GL (or, when GL
/// is unavailable or SKIA_LINUX_RENDERER=software, a GtkPicture showing frames drawn on the CPU).
/// </summary>
/// <remarks>
/// The page's MenuBarItems are drawn by the backend along the top of the window (the web host does the same), with
/// their keyboard accelerators: GTK 4 has no global menu bar, and a GtkPopoverMenuBar would sit outside the scene.
/// </remarks>
public sealed class LinuxSkiaWindowHost : ISkiaWindowHost, ISkiaPositionedWindowHost, ISkiaFullScreenWindowHost, ISkiaNativeViews, ILinuxDropSink
{
	readonly LinuxSkiaApplication _application;
	readonly Gtk.ApplicationWindow _window;
	readonly Gtk.Widget _surface;
	readonly Gtk.Overlay _overlay;
	// Web views over the canvas (created with the first one).
	readonly LinuxHost.LinuxNativeLayer _nativeLayer;
	readonly LinuxHost.LinuxTouchTracker _touches = new();
	readonly Gtk.GLArea? _glArea;
	readonly Gtk.Picture? _picture;
	readonly Gtk.IMMulticontext _im;
	readonly Gdk.Clipboard _clipboard;
	readonly Dictionary<SkiaCursor, Gdk.Cursor?> _cursors = new();
	SkiaRoot? _root;
	Accessibility.LinuxAccessibility? _accessibility;
	GRContext? _gr;
	bool _glFailed;
	int _pixelWidth;
	int _pixelHeight;
	bool _closing;

	public LinuxSkiaWindowHost(LinuxSkiaApplication application, IWindow virtualWindow)
	{
		_application = application;
		var width = virtualWindow.Width > 0 && double.IsFinite(virtualWindow.Width) ? virtualWindow.Width : 1024;
		var height = virtualWindow.Height > 0 && double.IsFinite(virtualWindow.Height) ? virtualWindow.Height : 720;
		_window = Gtk.ApplicationWindow.New(application.GtkApplication);
		_window.SetTitle(virtualWindow is ITitledElement { Title: { Length: > 0 } title } ? title : DefaultTitle);
		_window.SetDefaultSize((int)width, (int)height);
		_window.SetSizeRequest(320, 240);

		var software = string.Equals(Environment.GetEnvironmentVariable("SKIA_LINUX_RENDERER"), "software", StringComparison.OrdinalIgnoreCase);
		if (software)
		{
			_picture = Gtk.Picture.New();
			_picture.SetCanShrink(true);
			_picture.SetContentFit(Gtk.ContentFit.Fill);
			_surface = _picture;
		}
		else
		{
			_glArea = Gtk.GLArea.New();
			_glArea.SetHasStencilBuffer(true);
			_glArea.SetHasDepthBuffer(false);
			// Draw when the scene asks (QueueRender), not on every widget redraw: the last frame stays in the GLArea.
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
		}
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

	internal SkiaRoot? Root => _root;

	/// <summary>The GTK window (for platform code: dialogs' transient parent, window icons).</summary>
	public Gtk.Window Window => _window;

	/// <summary>The widget the scene is drawn into and input enters through.</summary>
	public Gtk.Widget Surface => _surface;

	/// <summary>Whether the window is on screen (its frame clock runs).</summary>
	internal bool IsMapped => !_closing && _surface.GetMapped();

	internal uint AddTickCallback(Func<bool> callback) => _surface.AddTickCallback((_, _) => callback());

	internal void RemoveTickCallback(uint id) => _surface.RemoveTickCallback(id);

	public void Attach(SkiaRoot root)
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

	bool _framePending;

	public void RequestFrame()
	{
		if (_closing)
			return;
		if (_glArea is not null && !_glFailed)
		{
			// GTK drops a render queued from inside the render signal (it clears its flag once the signal returns):
			// ask again on the next frame instead.
			if (_inRender)
				_renderAgain = true;
			else
				_glArea.QueueRender();
			return;
		}
		if (_framePending)
			return;
		_framePending = true;
		// The next display refresh when the window is on screen, else as soon as the main loop is idle.
		if (_surface.GetMapped())
		{
			_surface.AddTickCallback((_, _) =>
			{
				RenderSoftware();
				return false;
			});
		}
		else
		{
			GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
			{
				RenderSoftware();
				return false;
			});
		}
	}

	public void SetCursor(SkiaCursor cursor)
	{
		if (!_cursors.TryGetValue(cursor, out var gdkCursor))
		{
			var name = cursor switch
			{
				SkiaCursor.Hand => "pointer",
				SkiaCursor.IBeam => "text",
				SkiaCursor.Move => "move",
				SkiaCursor.ResizeHorizontal => "ew-resize",
				SkiaCursor.ResizeVertical => "ns-resize",
				SkiaCursor.NotAllowed => "not-allowed",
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

	public ISkiaClipboard Clipboard { get; }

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

	void RenderGlFrame()
	{
		if (_root is not { } root || _glArea is null)
			return;
		if (_glArea.GetError() is { } error)
		{
			FallBackToSoftware($"GtkGLArea has no OpenGL context ({error.Message})");
			return;
		}
		try
		{
			if (_gr is null)
			{
				var gl = GRGlInterface.Create(LinuxGl.GetProcAddress);
				_gr = gl is null ? null : GRContext.CreateGl(gl);
				if (_gr is null)
				{
					FallBackToSoftware("Skia could not create a GL context on GTK's");
					return;
				}
				if (!_loggedRenderer)
				{
					_loggedRenderer = true;
					Console.WriteLine($"[maui-skia] Drawing with Ganesh GL: {LinuxGl.Describe()}");
				}
			}
			// GTK changes GL state between frames (it binds the GLArea's framebuffer): Skia must not trust its cache.
			_gr.ResetContext();
			var scale = Scale;
			var width = _pixelWidth > 0 ? _pixelWidth : (int)Math.Ceiling(_surface.GetWidth() * scale);
			var height = _pixelHeight > 0 ? _pixelHeight : (int)Math.Ceiling(_surface.GetHeight() * scale);
			if (width <= 0 || height <= 0)
				return;
			// Read before anything else binds a framebuffer: drawing into the offscreen texture rebinds it.
			var framebuffer = LinuxGl.CurrentFramebuffer();
			var started = System.Diagnostics.Stopwatch.GetTimestamp();
			var gr = _gr;
			// The scene repaints its damage into a texture that keeps the last frame, then the whole texture is copied
			// into the GLArea's framebuffer. The copy happens every render, even with no damage: GTK 4 hands the GLArea a
			// texture from a pool, so its framebuffer's contents can't be trusted between renders.
			var offscreen = _retained.Acquire(width, height, info => SKSurface.Create(gr, true, info, 0, GRSurfaceOrigin.BottomLeft), out var preserved);
			if (offscreen is not null)
			{
				DrawScene(root, offscreen.Canvas, preserved);
				offscreen.Flush();
			}
			// GL_RGBA8: the GLArea's color attachment.
			using var target = new GRBackendRenderTarget(width, height, 0, 8, new GRGlFramebufferInfo((uint)framebuffer, 0x8058));
			using var surface = SKSurface.Create(_gr, target, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888);
			if (surface is null)
			{
				FallBackToSoftware("Skia could not wrap the GLArea's framebuffer");
				return;
			}
			if (offscreen is not null)
				_retained.Present(surface.Canvas);
			else
				DrawScene(root, surface.Canvas, false);
			surface.Flush();
			_gr.Flush();
			SkiaFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
		}
		catch (Exception ex)
		{
			_retained.Invalidate();
			SkiaDiagnostics.ReportUnhandled("frame", ex);
		}
	}

	/// <summary>The window's last frame, on the GL context (see <see cref="SkiaRetainedSurface"/>).</summary>
	readonly SkiaRetainedSurface _retained = new();

	SkiaFrameDamage DrawScene(SkiaRoot root, SKCanvas canvas, bool preserved)
	{
		try
		{
			return root.RenderFrameRetained(canvas, preserved);
		}
		catch (Exception ex)
		{
			_retained.Invalidate();
			SkiaDiagnostics.ReportUnhandled("frame", ex);
			return default;
		}
	}

	static bool _loggedRenderer;

	void ReleaseGl()
	{
		if (_gr is null || _glArea is null)
			return;
		_glArea.MakeCurrent();
		// The offscreen frame lives on the context going away.
		_retained.Dispose();
		_gr.AbandonContext(true);
		_gr.Dispose();
		_gr = null;
	}

	/// <summary>
	/// No usable GL context: keep the GLArea out of the way and show CPU-drawn frames in a GtkPicture instead.
	/// </summary>
	void FallBackToSoftware(string reason)
	{
		if (_glFailed)
			return;
		_glFailed = true;
		Console.Error.WriteLine($"[maui-skia] {reason}; drawing on the CPU.");
		GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT, () =>
		{
			_fallbackPicture = Gtk.Picture.New();
			_fallbackPicture.SetCanShrink(true);
			_fallbackPicture.SetContentFit(Gtk.ContentFit.Fill);
			_fallbackPicture.SetCanTarget(false);
			_overlay.AddOverlay(_fallbackPicture);
			_surface.GrabFocus();
			RequestFrame();
			return false;
		});
	}

	Gtk.Picture? _fallbackPicture;
	// The CPU frame: a raster surface that keeps the last frame, so only the damage is drawn into it.
	readonly SkiaRetainedSurface _cpuRetained = new() { ColorType = SKColorType.Bgra8888 };

	void RenderSoftware()
	{
		_framePending = false;
		var picture = _picture ?? _fallbackPicture;
		if (_root is not { } root || picture is null || _closing)
			return;
		try
		{
			var scale = Scale;
			var size = Size;
			var width = Math.Max(1, (int)Math.Ceiling(size.Width * scale));
			var height = Math.Max(1, (int)Math.Ceiling(size.Height * scale));
			var started = System.Diagnostics.Stopwatch.GetTimestamp();
			var cpuSurface = _cpuRetained.Acquire(width, height, SKSurface.Create, out var preserved);
			if (cpuSurface is null)
				return;
			SkiaFrameDamage damage;
			try
			{
				damage = root.RenderFrameRetained(cpuSurface.Canvas, preserved);
			}
			catch
			{
				_cpuRetained.Invalidate();
				throw;
			}
			// Nothing changed: the picture already shows this frame.
			if (damage.IsEmpty && picture.GetPaintable() is not null)
				return;
			cpuSurface.Flush();
			using var pixmap = cpuSurface.PeekPixels();
			var span = pixmap.GetPixelSpan();
			var copy = span.ToArray();
			using var bytes = GLib.Bytes.New(copy);
			var texture = Gdk.MemoryTexture.New(width, height, Gdk.MemoryFormat.B8g8r8a8Premultiplied, bytes, (nuint)pixmap.RowBytes);
			picture.SetPaintable(texture);
			SkiaFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("frame", ex);
		}
	}

	// ── Input ───────────────────────────────────────────────────────────────

	Point _pointer;
	SkiaPointerButtons _dragButton;
	SkiaPointerDevice _dragDevice;
	bool _dragging;
	Point _dragStart;

	// ── Drags from outside the app (ILinuxDropSink): surface points, as pointer input ──

	SkiaExternalDrag? _externalDrag;

	void ILinuxDropSink.DragEnter()
	{
		_externalDrag?.Leave();
		_externalDrag = _root is { } root ? new SkiaExternalDrag(root) : null;
	}

	DataPackageOperation ILinuxDropSink.DragOver(double x, double y)
	{
		if (_externalDrag is null && _root is { } root)
			_externalDrag = new SkiaExternalDrag(root);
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
		var drag = _externalDrag ?? (_root is { } root ? new SkiaExternalDrag(root) : null);
		_externalDrag = null;
		if (drag is null)
			return false;
		var point = new Point(x, y);
		if (drag.Over(point) == DataPackageOperation.None)
		{
			drag.Leave();
			return false;
		}
		var files = paths.Select(path => SkiaDroppedFile.FromPath(path)).ToList();
		drag.Drop(point, text, files).ContinueWith(
			t => SkiaDiagnostics.ReportUnhandled("drop", t.Exception!), CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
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
				_root?.OnPointerMoved(1, _pointer, SkiaPointerDevice.Mouse, SkiaPointerButtons.None, Modifiers(controller.GetCurrentEventState()));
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
		=> _root?.OnPointerWheel(new Point(x, y), new Vector2(0, (float)wheelDeltaY), Modifiers(state) | SkiaKeyModifiers.Control, precise: true);

	void OnTouch(LinuxHost.LinuxTouchTracker.Phase phase, long id, double x, double y, Gdk.ModifierType state)
	{
		var point = new Point(x, y);
		switch (phase)
		{
			case LinuxHost.LinuxTouchTracker.Phase.Began:
				_surface.GrabFocus();
				_root?.OnPointerPressed(id, point, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, Modifiers(state));
				break;
			case LinuxHost.LinuxTouchTracker.Phase.Moved:
				_root?.OnPointerMoved(id, point, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, Modifiers(state));
				break;
			case LinuxHost.LinuxTouchTracker.Phase.Ended:
				_root?.OnPointerReleased(id, point, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, Modifiers(state));
				break;
			default:
				_root?.OnPointerCanceled(id);
				break;
		}
	}

	// ── Web views ───────────────────────────────────────────────────────────

	public ISkiaWebView? CreateWebView() => CreateNativeView(static layer => new LinuxHost.LinuxWebView(layer));

	public ISkiaHybridWebView? CreateHybridWebView() => CreateNativeView(static layer => LinuxHost.LinuxHybridWebView.Create(layer));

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
			SkiaDiagnostics.ReportUnhandled("Creating a web view", ex);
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
		if (modifiers.HasFlag(SkiaKeyModifiers.Control) || modifiers.HasFlag(SkiaKeyModifiers.Alt) || modifiers.HasFlag(SkiaKeyModifiers.Meta))
			return false;
		var code = Gdk.Functions.KeyvalToUnicode(keyval);
		if (code < 0x20 || code == 0x7F)
			return false;
		root.OnTextInput(char.ConvertFromUtf32((int)code));
		return true;
	}

	// ── Keyboard and the input method ───────────────────────────────────────

	/// <summary>The focused text field, or null: typing then only goes to key handlers.</summary>
	internal SkiaTextInputState? TextInput { get; private set; }

	public void UpdateTextInput(SkiaTextInputState? state)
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

	static long PointerId(SkiaPointerDevice device) => device == SkiaPointerDevice.Touch ? 2 : 1;

	static SkiaPointerDevice Device(Gtk.Gesture gesture)
	{
		var source = gesture.GetCurrentEventDevice()?.GetSource();
		return source switch
		{
			Gdk.InputSource.Touchscreen => SkiaPointerDevice.Touch,
			Gdk.InputSource.Pen => SkiaPointerDevice.Pen,
			_ => SkiaPointerDevice.Mouse,
		};
	}

	static SkiaPointerButtons Button(uint button) => button switch
	{
		2 => SkiaPointerButtons.Middle,
		3 => SkiaPointerButtons.Secondary,
		_ => SkiaPointerButtons.Primary,
	};

	static SkiaKeyModifiers Modifiers(Gdk.ModifierType state)
	{
		var m = SkiaKeyModifiers.None;
		if (state.HasFlag(Gdk.ModifierType.ShiftMask)) m |= SkiaKeyModifiers.Shift;
		if (state.HasFlag(Gdk.ModifierType.ControlMask)) m |= SkiaKeyModifiers.Control;
		if (state.HasFlag(Gdk.ModifierType.AltMask)) m |= SkiaKeyModifiers.Alt;
		if (state.HasFlag(Gdk.ModifierType.SuperMask) || state.HasFlag(Gdk.ModifierType.MetaMask)) m |= SkiaKeyModifiers.Meta;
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
sealed class LinuxClipboard(Gdk.Clipboard clipboard) : ISkiaClipboard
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
