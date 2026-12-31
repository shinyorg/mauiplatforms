using AppKit;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Platform.AppleHost;
using Metal;
using MetalKit;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using Microsoft.Maui.Platform.Skia.Apple;
using Microsoft.Maui.Platform.Skia.Apple.Media;
using Microsoft.Maui.Platform.Skia.Media;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.MacOS;

/// <summary>One MAUI window on macOS: an NSWindow whose content view is a Metal surface Skia draws into.</summary>
public sealed class MacSkiaWindowHost : ISkiaWindowHost, ISkiaPositionedWindowHost, ISkiaNativeViews, ISkiaNativeMenuBar, ISkiaFullScreenWindowHost
{
	readonly MacSkiaApplication _application;
	readonly NSWindow _window;
	readonly SkiaMetalView _view;
	readonly WindowDelegate _delegate;
	SkiaRoot? _root;

	public MacSkiaWindowHost(MacSkiaApplication application, IWindow virtualWindow)
	{
		_application = application;
		var width = virtualWindow.Width > 0 && double.IsFinite(virtualWindow.Width) ? virtualWindow.Width : 1024;
		var height = virtualWindow.Height > 0 && double.IsFinite(virtualWindow.Height) ? virtualWindow.Height : 720;
		_window = new NSWindow(new CGRect(0, 0, width, height),
			NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Miniaturizable | NSWindowStyle.Resizable,
			NSBackingStore.Buffered, false)
		{
			Title = virtualWindow is ITitledElement { Title: { } title } ? title : NSProcessInfo.ProcessInfo.ProcessName,
			MinSize = new CGSize(320, 240),
		};
		_window.ReleaseWhenClosed(false);
		_window.CollectionBehavior |= NSWindowCollectionBehavior.FullScreenPrimary;
		_view = new SkiaMetalView(this);
		_window.ContentView = _view;
		_delegate = new WindowDelegate(this);
		_window.Delegate = _delegate;
		_window.Center();
		_window.MakeKeyAndOrderFront(null);
		_window.MakeFirstResponder(_view);
	}

	internal SkiaRoot? Root => _root;

	public void Attach(SkiaRoot root)
	{
		_root = root;
		_view.Accessibility?.Dispose();
		_view.Accessibility = new MacAccessibility(_view, root);
	}

	MacFlippedView? _overlay;

	/// <summary>The layer native views (web views) sit in, over the Metal view and in the scene's coordinates.</summary>
	NSView Overlay
	{
		get
		{
			if (_overlay is null)
			{
				_overlay = new MacFlippedView(_view.Bounds) { AutoresizingMask = NSViewResizingMask.WidthSizable | NSViewResizingMask.HeightSizable };
				_view.AddSubview(_overlay);
			}
			return _overlay;
		}
	}

	IReadOnlyList<IMenuBarItem> _menuBar = [];

	/// <summary>This window's MenuBarItems, shown in the system menu bar while it is the key window.</summary>
	public void SetMenuBar(IReadOnlyList<IMenuBarItem> items)
	{
		_menuBar = items;
		if (_window.IsKeyWindow)
			ApplyMenuBar();
	}

	void ApplyMenuBar() => MacSkiaApplication.SetMainMenu(MacMenuBar.Items(_menuBar));

	public ISkiaWebView? CreateWebView() => new MacWebView(Overlay);

	public ISkiaHybridWebView? CreateHybridWebView() => MacHybridWebView.Create(Overlay);

	/// <summary>The content area in top-left-origin screen coordinates (AppKit's are bottom-left).</summary>
	public Rect WindowFrame
	{
		get
		{
			var content = _window.ContentRectFor(_window.Frame);
			var screenHeight = (_window.Screen ?? NSScreen.MainScreen)?.Frame.Height ?? content.Bottom;
			return new Rect(content.X, screenHeight - content.Bottom, content.Width, content.Height);
		}
	}

	public void SetWindowFrame(Rect frame)
	{
		var screenHeight = (_window.Screen ?? NSScreen.MainScreen)?.Frame.Height ?? 0;
		var content = new CGRect(frame.X, screenHeight - frame.Y - frame.Height, frame.Width, frame.Height);
		_window.SetFrame(_window.FrameRectFor(content), true);
	}

	public Size Size => new(_view.Bounds.Width, _view.Bounds.Height);

	public double Scale => _window.BackingScaleFactor;

	public void RequestFrame() => _view.NeedsDisplay = true;

	public void SetCursor(SkiaCursor cursor) => _view.SetPointerCursor(cursor);

	public void SetTitle(string? title) => _window.Title = string.IsNullOrEmpty(title) ? NSProcessInfo.ProcessInfo.ProcessName : title;

	public void UpdateTextInput(SkiaTextInputState? state) => _view.TextInput = state;

	public ISkiaClipboard Clipboard { get; } = new MacClipboard();

	// ── Fullscreen (the window's own space; the user can also leave it with the green button or Esc) ──

	public bool IsFullScreen => _window.StyleMask.HasFlag(NSWindowStyle.FullScreenWindow);

	public event EventHandler? FullScreenChanged;

	public void SetFullScreen(bool fullScreen)
	{
		// ToggleFullScreen while a transition runs would reverse it: the delegate's callbacks settle the state.
		if (fullScreen != IsFullScreen && !_fullScreenTransition)
			_window.ToggleFullScreen(null);
	}

	bool _fullScreenTransition;

	bool _closing;

	public void Close()
	{
		if (_closing)
			return;
		_closing = true;
		_window.Close();
	}

	void OnFullScreenChanged()
	{
		_fullScreenTransition = false;
		FullScreenChanged?.Invoke(this, EventArgs.Empty);
	}

	sealed class WindowDelegate(MacSkiaWindowHost host) : NSWindowDelegate
	{
		public override void DidResize(NSNotification notification) => host._root?.OnHostResized();

		public override void DidMove(NSNotification notification) => host._root?.OnHostResized();

		public override void DidChangeBackingProperties(NSNotification notification)
		{
			host._view.UpdateDrawableSize();
			host._root?.OnHostResized();
		}

		public override void DidBecomeKey(NSNotification notification)
		{
			host.ApplyMenuBar();
			if (host._root is { } root)
				host._application.OnWindowActivated(root);
		}

		public override void DidResignKey(NSNotification notification)
		{
			if (host._root is { } root)
				host._application.OnWindowDeactivated(root);
		}

		public override void WillEnterFullScreen(NSNotification notification) => host._fullScreenTransition = true;

		public override void WillExitFullScreen(NSNotification notification) => host._fullScreenTransition = true;

		public override void DidEnterFullScreen(NSNotification notification) => host.OnFullScreenChanged();

		public override void DidExitFullScreen(NSNotification notification) => host.OnFullScreenChanged();

		public override void DidFailToEnterFullScreen(NSWindow window) => host.OnFullScreenChanged();

		public override void DidFailToExitFullScreen(NSWindow window) => host.OnFullScreenChanged();

		public override void WillClose(NSNotification notification)
		{
			host._closing = true;
			host._view.Accessibility?.Dispose();
			host._view.Accessibility = null;
			if (host._root is { } root)
				host._application.OnWindowClosed(root);
		}
	}
}

sealed class MacClipboard : ISkiaClipboard
{
	static readonly string StringType = NSPasteboardType.String.GetConstant()!;

	public Task<string?> GetTextAsync() => Task.FromResult<string?>(NSPasteboard.GeneralPasteboard.GetStringForType(StringType));

	public Task SetTextAsync(string? text)
	{
		var pasteboard = NSPasteboard.GeneralPasteboard;
		pasteboard.ClearContents();
		if (text is not null)
			pasteboard.SetStringForType(text, StringType);
		return Task.CompletedTask;
	}
}

/// <summary>
/// The Metal-backed view a window's scene is drawn into (Skia's Ganesh Metal backend), and where AppKit's mouse,
/// keyboard and input method events enter the scene. It draws on demand: <see cref="MacSkiaWindowHost.RequestFrame"/>
/// marks it as needing display.
/// </summary>
sealed class SkiaMetalView : MTKView, IMTKViewDelegate, INSTextInputClient
{
	readonly MacSkiaWindowHost _host;
	readonly IMTLCommandQueue _queue;
	readonly GRContext _context;
	// Lets video and camera frames be wrapped as textures on this view's context while it draws.
	readonly AppleMetalFrame _gpuFrame;
	// The last frame, kept for partial repaints.
	readonly SkiaRetainedSurface _retained = new() { ColorType = SKColorType.Bgra8888 };
	// The offscreen texture holds a frame the screen hasn't shown (no drawable came in time): it goes out at the next
	// refresh even if nothing changes in between, or the last step of an animation would stay off screen until
	// something else repaints there.
	bool _unpresented;
	int _presentRetries;
	NSTrackingArea? _tracking;
	NSCursor _cursor = NSCursor.ArrowCursor;

	public SkiaMetalView(MacSkiaWindowHost host) : base(CGRect.Empty, MTLDevice.SystemDefault)
	{
		_host = host;
		var device = Device ?? throw new PlatformNotSupportedException("This Mac has no Metal device.");
		_queue = device.CreateCommandQueue() ?? throw new PlatformNotSupportedException("Metal could not create a command queue.");
		_context = GRContext.CreateMetal(new GRMtlBackendContext { Device = device, Queue = _queue })
			?? throw new PlatformNotSupportedException("Skia could not create a Metal context.");
		_gpuFrame = new AppleMetalFrame(_context, device, this);

		ColorPixelFormat = MTLPixelFormat.BGRA8Unorm;
		DepthStencilPixelFormat = MTLPixelFormat.Invalid;
		SampleCount = 1;
		FramebufferOnly = false;
		// Draw only when the scene asks (setNeedsDisplay), not every display refresh.
		Paused = true;
		EnableSetNeedsDisplay = true;
		AutoResizeDrawable = true;
		Delegate = this;
		// Drops from outside the app: files from Finder and other apps, file promises, text.
		_drop = new MacExternalDrop(this, new AppleExternalDropTarget(() => host.Root));
		_drop.Register();
	}

	public override bool IsFlipped => true;

	// ── Drops from outside the app (the shared NSDraggingDestination: src/Shared/Apple/MacExternalDrop.cs) ──

	readonly MacExternalDrop _drop;

	public override NSDragOperation DraggingEntered(INSDraggingInfo sender) => _drop.Entered(sender);

	public override NSDragOperation DraggingUpdated(INSDraggingInfo sender) => _drop.Updated(sender);

	public override void DraggingExited(INSDraggingInfo? sender) => _drop.Exited();

	public override bool PrepareForDragOperation(INSDraggingInfo sender) => true;

	public override bool PerformDragOperation(INSDraggingInfo sender) => _drop.Perform(sender);

	public override void ConcludeDragOperation(INSDraggingInfo? sender) => _drop.Concluded();

	public override bool AcceptsFirstResponder() => true;

	public override bool AcceptsFirstMouse(NSEvent? theEvent) => true;

	// ── Accessibility: the drawn scene's items as this view's children (see MacAccessibility) ──

	internal MacAccessibility? Accessibility { get; set; }

	public override NSObject[]? AccessibilityChildren
	{
		get
		{
			var native = base.AccessibilityChildren ?? [];
			return Accessibility is { } bridge ? [.. bridge.Children, .. native] : native;
		}
		set => base.AccessibilityChildren = value;
	}

	public override NSObject GetAccessibilityHitTest(CGPoint point)
	{
		var native = base.GetAccessibilityHitTest(point);
		// A native view placed over the canvas (a web view) wins where it is.
		if (native is not null && native != this)
			return native;
		return Accessibility?.HitTest(point) ?? this;
	}

	public override NSObject GetAccessibilityFocusedUIElement() => Accessibility?.Focused ?? base.GetAccessibilityFocusedUIElement();

	internal void UpdateDrawableSize()
	{
		var scale = Window?.BackingScaleFactor ?? 2;
		DrawableSize = new CGSize(Bounds.Width * scale, Bounds.Height * scale);
	}

	// ── Drawing ─────────────────────────────────────────────────────────────

	public void DrawableSizeWillChange(MTKView view, CGSize size) => _host.Root?.InvalidateVisual();

	public void Draw(MTKView view)
	{
		if (_host.Root is not { } root)
			return;
		var size = DrawableSize;
		if (size.Width <= 0 || size.Height <= 0)
			return;
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		var width = (int)size.Width;
		var height = (int)size.Height;

		// The scene repaints its damage into a texture that keeps the last frame (a drawable's contents are undefined),
		// then the whole texture is copied to the drawable. Nothing damaged: nothing is presented.
		var offscreen = _retained.Acquire(width, height, info => SKSurface.Create(_context, true, info, 0, GRSurfaceOrigin.TopLeft), out var preserved);
		var damage = default(SkiaFrameDamage);
		try
		{
			using (SkiaGpuFrame.Enter(_gpuFrame))
			{
				if (offscreen is not null)
					damage = root.RenderFrameRetained(offscreen.Canvas, preserved);
			}
		}
		catch (Exception ex)
		{
			_retained.Invalidate();
			SkiaDiagnostics.ReportUnhandled("frame", ex);
		}
		offscreen?.Flush();

		var present = offscreen is null || !damage.IsEmpty || _unpresented;
		var drawable = present ? CurrentDrawable : null;
		if (drawable is not null)
		{
			using var target = new GRBackendRenderTarget(width, height, new GRMtlTextureInfo(drawable.Texture));
			using var surface = SKSurface.Create(_context, target, GRSurfaceOrigin.TopLeft, SKColorType.Bgra8888);
			if (surface is not null && offscreen is not null)
				_retained.Present(surface.Canvas);
			else if (surface is not null)
				DrawDirect(root, surface.Canvas);
			surface?.Flush();
		}
		_context.Flush();

		var commands = _queue.CommandBuffer();
		// Frames sampled this frame are released once this buffer (committed after Skia's) completes.
		_gpuFrame.Commit(commands);
		if (commands is not null)
		{
			if (drawable is not null)
				commands.PresentDrawable(drawable);
			commands.Commit();
		}
		PresentedOrRetry(present && offscreen is not null && (drawable is null || commands is null));
		SkiaFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
	}

	/// <summary>Refreshes a frame the screen missed is offered again for, before waiting for the scene's next change.</summary>
	const int MaxPresentRetries = 30;

	/// <summary>
	/// After a frame: when the offscreen texture got damage the screen didn't (<paramref name="missed"/>), present it at the next
	/// refresh. The scene's damage is spent once drawn, so without this its last change would show only when something
	/// else repaints.
	/// </summary>
	void PresentedOrRetry(bool missed)
	{
		_unpresented = missed && _presentRetries < MaxPresentRetries;
		_presentRetries = _unpresented ? _presentRetries + 1 : 0;
		// Not from inside this draw: AppKit clears the flag once it returns.
		if (_unpresented)
			BeginInvokeOnMainThread(() => NeedsDisplay = true);
	}

	/// <summary>No offscreen texture could be made: the whole scene straight into the drawable.</summary>
	void DrawDirect(SkiaRoot root, SKCanvas canvas)
	{
		try
		{
			using (SkiaGpuFrame.Enter(_gpuFrame))
				root.RenderFrame(canvas);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("frame", ex);
		}
	}

	// ── Mouse ───────────────────────────────────────────────────────────────

	public override void UpdateTrackingAreas()
	{
		base.UpdateTrackingAreas();
		if (_tracking is not null)
			RemoveTrackingArea(_tracking);
		_tracking = new NSTrackingArea(Bounds,
			NSTrackingAreaOptions.MouseMoved | NSTrackingAreaOptions.MouseEnteredAndExited | NSTrackingAreaOptions.ActiveInKeyWindow | NSTrackingAreaOptions.InVisibleRect | NSTrackingAreaOptions.CursorUpdate,
			this, null);
		AddTrackingArea(_tracking);
	}

	Point Location(NSEvent e)
	{
		var p = ConvertPointFromView(e.LocationInWindow, null);
		return new Point(p.X, p.Y);
	}

	static SkiaKeyModifiers Modifiers(NSEvent e)
	{
		var flags = e.ModifierFlags;
		var m = SkiaKeyModifiers.None;
		if (flags.HasFlag(NSEventModifierMask.ShiftKeyMask)) m |= SkiaKeyModifiers.Shift;
		if (flags.HasFlag(NSEventModifierMask.ControlKeyMask)) m |= SkiaKeyModifiers.Control;
		if (flags.HasFlag(NSEventModifierMask.AlternateKeyMask)) m |= SkiaKeyModifiers.Alt;
		if (flags.HasFlag(NSEventModifierMask.CommandKeyMask)) m |= SkiaKeyModifiers.Meta;
		return m;
	}

	static SkiaPointerButtons Buttons(nuint pressed)
	{
		var b = SkiaPointerButtons.None;
		if ((pressed & 1) != 0) b |= SkiaPointerButtons.Primary;
		if ((pressed & 2) != 0) b |= SkiaPointerButtons.Secondary;
		if ((pressed & 4) != 0) b |= SkiaPointerButtons.Middle;
		return b;
	}

	static SkiaPointerDevice PointerDevice(NSEvent e) => e.Subtype == (short)NSEventSubtype.TabletPoint ? SkiaPointerDevice.Pen : SkiaPointerDevice.Mouse;

	// A control-click is a right click on the Mac.
	static SkiaPointerButtons PressedButton(NSEvent e, SkiaPointerButtons button)
		=> button == SkiaPointerButtons.Primary && e.ModifierFlags.HasFlag(NSEventModifierMask.ControlKeyMask) ? SkiaPointerButtons.Secondary : button;

	/// <summary>
	/// A press on the canvas gives it the keyboard back: after a native view over it (a web view) had the keys, a
	/// drawn field clicked into would otherwise never hear what's typed, the window still sending it to the native view.
	/// </summary>
	void TakeKeyboard()
	{
		if (Window is { } window && !ReferenceEquals(window.FirstResponder, this))
			window.MakeFirstResponder(this);
	}

	public override void MouseDown(NSEvent theEvent)
	{
		TakeKeyboard();
		_host.Root?.OnPointerPressed(1, Location(theEvent), PointerDevice(theEvent), PressedButton(theEvent, SkiaPointerButtons.Primary), Modifiers(theEvent));
	}
	public override void RightMouseDown(NSEvent theEvent)
	{
		TakeKeyboard();
		_host.Root?.OnPointerPressed(1, Location(theEvent), PointerDevice(theEvent), SkiaPointerButtons.Secondary, Modifiers(theEvent));
	}
	public override void OtherMouseDown(NSEvent theEvent)
	{
		TakeKeyboard();
		_host.Root?.OnPointerPressed(1, Location(theEvent), PointerDevice(theEvent), SkiaPointerButtons.Middle, Modifiers(theEvent));
	}
	public override void MouseUp(NSEvent theEvent) => _host.Root?.OnPointerReleased(1, Location(theEvent), PointerDevice(theEvent), PressedButton(theEvent, SkiaPointerButtons.Primary), Modifiers(theEvent));
	public override void RightMouseUp(NSEvent theEvent) => _host.Root?.OnPointerReleased(1, Location(theEvent), PointerDevice(theEvent), SkiaPointerButtons.Secondary, Modifiers(theEvent));
	public override void OtherMouseUp(NSEvent theEvent) => _host.Root?.OnPointerReleased(1, Location(theEvent), PointerDevice(theEvent), SkiaPointerButtons.Middle, Modifiers(theEvent));
	public override void MouseMoved(NSEvent theEvent) => Moved(theEvent);
	public override void MouseDragged(NSEvent theEvent) => Moved(theEvent);
	public override void RightMouseDragged(NSEvent theEvent) => Moved(theEvent);
	public override void OtherMouseDragged(NSEvent theEvent) => Moved(theEvent);

	void Moved(NSEvent e)
	{
		_host.Root?.OnPointerMoved(1, Location(e), PointerDevice(e), Buttons(NSEvent.CurrentPressedMouseButtons), Modifiers(e));
		_cursor.Set();
	}

	public override void MouseExited(NSEvent theEvent) => _host.Root?.OnPointerExitedWindow();

	public override void CursorUpdate(NSEvent theEvent) => _cursor.Set();

	public override void ScrollWheel(NSEvent theEvent)
	{
		// Trackpads report precise pixel deltas; mouse wheels report lines.
		var factor = theEvent.HasPreciseScrollingDeltas ? 1 : 16;
		var delta = new Vector2(-theEvent.ScrollingDeltaX * factor, -theEvent.ScrollingDeltaY * factor);
		_host.Root?.OnPointerWheel(Location(theEvent), delta, Modifiers(theEvent), theEvent.HasPreciseScrollingDeltas, WheelPhase(theEvent));
	}

	/// <summary>Where a trackpad scroll is: fingers on it, lifted, or the system's momentum after (for the overscroll's rubber band).</summary>
	static SkiaWheelPhase WheelPhase(NSEvent e)
	{
		const NSEventPhase over = NSEventPhase.Ended | NSEventPhase.Cancelled;
		if (e.MomentumPhase != NSEventPhase.None)
			return (e.MomentumPhase & over) != 0 ? SkiaWheelPhase.Ended : SkiaWheelPhase.Momentum;
		if (e.Phase != NSEventPhase.None)
			return (e.Phase & over) != 0 ? SkiaWheelPhase.Ended : SkiaWheelPhase.Changed;
		return SkiaWheelPhase.None;
	}

	internal void SetPointerCursor(SkiaCursor cursor)
	{
		_cursor = cursor switch
		{
			SkiaCursor.Hand => NSCursor.PointingHandCursor,
			SkiaCursor.IBeam => NSCursor.IBeamCursor,
			SkiaCursor.Move => NSCursor.OpenHandCursor,
			SkiaCursor.ResizeHorizontal => NSCursor.ResizeLeftRightCursor,
			SkiaCursor.ResizeVertical => NSCursor.ResizeUpDownCursor,
			SkiaCursor.NotAllowed => NSCursor.OperationNotAllowedCursor,
			_ => NSCursor.ArrowCursor,
		};
		_cursor.Set();
	}

	// ── Keyboard and the input method ───────────────────────────────────────

	/// <summary>The focused text field, or null: typing then only goes to key handlers.</summary>
	internal SkiaTextInputState? TextInput { get; set; }

	NSRange _markedRange = new(NSRange.NotFound, 0);

	static string KeyName(NSEvent e) => e.KeyCode switch
	{
		36 or 76 => "Enter",
		48 => "Tab",
		49 => " ",
		51 => "Backspace",
		53 => "Escape",
		117 => "Delete",
		115 => "Home",
		119 => "End",
		116 => "PageUp",
		121 => "PageDown",
		123 => "ArrowLeft",
		124 => "ArrowRight",
		125 => "ArrowDown",
		126 => "ArrowUp",
		122 => "F1",
		120 => "F2",
		99 => "F3",
		118 => "F4",
		96 => "F5",
		_ => e.CharactersIgnoringModifiers ?? "",
	};

	public override void KeyDown(NSEvent theEvent)
	{
		var root = _host.Root;
		if (root is null)
			return;
		// While the input method composes, it gets the keys first (Enter commits, Escape cancels).
		if (HasMarkedText)
		{
			InterpretKeyEvents([theEvent]);
			return;
		}
		if (root.OnKeyDown(KeyName(theEvent), Modifiers(theEvent), theEvent.IsARepeat))
			return;
		if (TextInput is not null && !theEvent.ModifierFlags.HasFlag(NSEventModifierMask.CommandKeyMask))
			InterpretKeyEvents([theEvent]);
	}

	public override void KeyUp(NSEvent theEvent) => _host.Root?.OnKeyUp(KeyName(theEvent), Modifiers(theEvent));

	// Keys the input method turns into commands (arrows, delete) were already offered to the scene in KeyDown.
	[Export("doCommandBySelector:")]
	public new void DoCommandBySelector(Selector selector)
	{
	}

	[Export("insertText:replacementRange:")]
	public void InsertText(NSObject text, NSRange replacementRange)
	{
		var value = text is NSAttributedString attributed ? attributed.Value : text.ToString();
		_markedRange = new NSRange(NSRange.NotFound, 0);
		_host.Root?.OnCompositionChanged("", 0);
		if (!string.IsNullOrEmpty(value))
			_host.Root?.OnTextInput(value);
	}

	[Export("setMarkedText:selectedRange:replacementRange:")]
	public void SetMarkedText(NSObject text, NSRange selectedRange, NSRange replacementRange)
	{
		var value = text is NSAttributedString attributed ? attributed.Value : text.ToString();
		_markedRange = string.IsNullOrEmpty(value) ? new NSRange(NSRange.NotFound, 0) : new NSRange(0, value.Length);
		_host.Root?.OnCompositionChanged(value ?? "", (int)selectedRange.Location);
	}

	[Export("unmarkText")]
	public void UnmarkText()
	{
		_markedRange = new NSRange(NSRange.NotFound, 0);
		_host.Root?.OnCompositionChanged("", 0);
	}

	[Export("selectedRange")]
	public NSRange SelectedRange => TextInput is { } t ? new NSRange(t.SelectionStart, t.SelectionLength) : new NSRange(NSRange.NotFound, 0);

	[Export("markedRange")]
	public NSRange MarkedRange => _markedRange;

	[Export("hasMarkedText")]
	public bool HasMarkedText => _markedRange.Location != NSRange.NotFound && _markedRange.Length > 0;

	[Export("attributedSubstringForProposedRange:actualRange:")]
	public NSAttributedString? GetAttributedSubstring(NSRange range, out NSRange actualRange)
	{
		actualRange = new NSRange(NSRange.NotFound, 0);
		if (TextInput is not { } t || range.Location < 0 || range.Location >= t.Text.Length)
			return null;
		var length = (int)Math.Min(range.Length, t.Text.Length - range.Location);
		actualRange = new NSRange(range.Location, length);
		return new NSAttributedString(t.Text.Substring((int)range.Location, length));
	}

	[Export("validAttributesForMarkedText")]
	public NSString[] ValidAttributesForMarkedText => [];

	/// <summary>Where the input method's candidate window goes: just below the caret, in screen coordinates.</summary>
	[Export("firstRectForCharacterRange:actualRange:")]
	public CGRect GetFirstRect(NSRange range, out NSRange actualRange)
	{
		actualRange = range;
		if (TextInput is not { } t || Window is not { } window)
			return CGRect.Empty;
		var caret = t.CaretBounds;
		var inWindow = ConvertRectToView(new CGRect(caret.X, caret.Y, Math.Max(1, caret.Width), caret.Height), null);
		return window.ConvertRectToScreen(inWindow);
	}

	[Export("characterIndexForPoint:")]
	public nuint GetCharacterIndex(CGPoint point) => (nuint)(TextInput?.SelectionStart ?? 0);
}
