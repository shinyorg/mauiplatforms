using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;
using AppKit;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Platform.AppleHost;
using Metal;
using MetalKit;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using Microsoft.Maui.Platform.Impeller.Apple;
using Microsoft.Maui.Platform.Impeller.Apple.Media;
using Microsoft.Maui.Platform.Impeller.Media;

namespace Microsoft.Maui.Platform.Impeller.MacOS;

/// <summary>One MAUI window on macOS: an NSWindow whose content view is a Metal surface Impeller draws into.</summary>
public sealed class MacImpellerWindowHost : IImpellerWindowHost, IImpellerPositionedWindowHost, IImpellerNativeViews, IImpellerNativeMenuBar, IImpellerFullScreenWindowHost
{
	readonly MacImpellerApplication _application;
	readonly NSWindow _window;
	readonly ImpellerMetalView _view;
	readonly WindowDelegate _delegate;
	ImpellerRoot? _root;

	public MacImpellerWindowHost(MacImpellerApplication application, IWindow virtualWindow)
	{
		_application = application;
		var width = virtualWindow.Width > 0 && double.IsFinite(virtualWindow.Width) ? virtualWindow.Width : 1024;
		var height = virtualWindow.Height > 0 && double.IsFinite(virtualWindow.Height) ? virtualWindow.Height : 720;
		_window = new NSWindow(new CGRect(0, 0, width, height),
			NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Miniaturizable | NSWindowStyle.Resizable,
			NSBackingStore.Buffered, false)
		{
			ReleasedWhenClosed = false,
			Title = virtualWindow is ITitledElement { Title: { } title } ? title : NSProcessInfo.ProcessInfo.ProcessName,
			MinSize = new CGSize(320, 240),
		};
		_window.CollectionBehavior |= NSWindowCollectionBehavior.FullScreenPrimary;
		_view = new ImpellerMetalView(this);
		_window.ContentView = _view;
		_delegate = new WindowDelegate(this);
		_window.Delegate = _delegate;
		_window.Center();
		_window.MakeKeyAndOrderFront(null);
		_window.MakeFirstResponder(_view);
	}

	internal ImpellerRoot? Root => _root;

	public void Attach(ImpellerRoot root)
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

	void ApplyMenuBar() => MacImpellerApplication.SetMainMenu(MacMenuBar.Items(_menuBar));

	public IImpellerWebView? CreateWebView() => new MacWebView(Overlay);

	public IImpellerHybridWebView? CreateHybridWebView() => MacHybridWebView.Create(Overlay);

	public IImpellerNativeView? CreatePlatformView(object platformView)
		=> platformView is NSView view ? new MacPlatformViewSlot(Overlay, view) : null;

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

	public void SetCursor(ImpellerCursor cursor) => _view.SetPointerCursor(cursor);

	public void SetTitle(string? title) => _window.Title = string.IsNullOrEmpty(title) ? NSProcessInfo.ProcessInfo.ProcessName : title;

	public void UpdateTextInput(ImpellerTextInputState? state) => _view.TextInput = state;

	public IImpellerClipboard Clipboard { get; } = new MacClipboard();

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

	sealed class WindowDelegate(MacImpellerWindowHost host) : NSWindowDelegate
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

sealed class MacClipboard : IImpellerClipboard
{
	public Task<string?> GetTextAsync() => Task.FromResult<string?>(NSPasteboard.GeneralPasteboard.GetStringForType(NSPasteboard.NSPasteboardTypeString));

	public Task SetTextAsync(string? text)
	{
		var pasteboard = NSPasteboard.GeneralPasteboard;
		pasteboard.ClearContents();
		if (text is not null)
			pasteboard.SetStringForType(text, NSPasteboard.NSPasteboardTypeString);
		return Task.CompletedTask;
	}
}

/// <summary>
/// The Metal-backed view a window's scene is drawn into (Impeller on Metal), and where AppKit's mouse,
/// keyboard and input method events enter the scene. It draws on demand: <see cref="MacImpellerWindowHost.RequestFrame"/>
/// marks it as needing display.
/// </summary>
sealed class ImpellerMetalView : MTKView, IMTKViewDelegate, INSTextInputClient
{
	readonly MacImpellerWindowHost _host;
	readonly ImpellerContext _context;
	// Tells video sources which view draws them (frame pacing, picture-in-picture).
	readonly Apple.Media.AppleMetalFrame _gpuFrame;
	// The last frame, kept for partial repaints (a drawable's contents are undefined).
	readonly ImpellerRetainedSurface _retained = new();
	// The retained surface holds a frame the screen hasn't shown (no drawable came in time): it goes out at the next
	// refresh even if nothing changes in between, or the last step of an animation would stay off screen until
	// something else repaints there.
	bool _unpresented;
	int _presentRetries;
	NSTrackingArea? _tracking;
	NSCursor _cursor = NSCursor.ArrowCursor;

	public ImpellerMetalView(MacImpellerWindowHost host) : base(CGRect.Empty, MTLDevice.SystemDefault)
	{
		_host = host;
		_ = Device ?? throw new PlatformNotSupportedException("This Mac has no Metal device.");
		// Impeller's Metal context draws on the system default device, the one this view's layer uses.
		_context = Apple.AppleImpellerGraphics.Context;
		_gpuFrame = new Apple.Media.AppleMetalFrame(this);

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
		var bounds = RenderRect.Create(width, height);

		// The scene repaints its damage into a surface that keeps the last frame, then the whole surface is copied to
		// the drawable. Nothing damaged: nothing is presented.
		var retained = _retained.Acquire(width, height, out var preserved);
		var damage = default(ImpellerFrameDamage);
		if (retained)
		{
			try
			{
				using var canvas = new ImpellerCanvas(bounds);
				using (ImpellerGpuFrame.Enter(_gpuFrame))
					damage = root.RenderFrameRetained(canvas, preserved);
				_retained.Draw(canvas);
			}
			catch (Exception ex)
			{
				_retained.Invalidate();
				ImpellerDiagnostics.ReportUnhandled("frame", ex);
			}
			if (damage.IsEmpty && !_unpresented)
			{
				ImpellerFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
				return;
			}
		}

		var drawable = CurrentDrawable;
		if (drawable is null)
		{
			PresentedOrRetry(retained);
			return;
		}
		var surface = ImpellerSurfaceCreateWrappedMetalDrawableNew(_context, drawable.Handle);
		if (surface.IsNull)
		{
			PresentedOrRetry(retained);
			return;
		}
		var displayList = default(ImpellerDisplayList);
		try
		{
			if (retained)
			{
				_retained.Present(surface);
			}
			else
			{
				// No offscreen surface: the whole scene straight into the drawable.
				using var canvas = new ImpellerCanvas(bounds);
				using (ImpellerGpuFrame.Enter(_gpuFrame))
					root.RenderFrame(canvas);
				displayList = canvas.TakeDisplayList();
				ImpellerSurfaceDrawDisplayList(surface, displayList);
			}
			ImpellerSurfacePresent(surface);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("frame", ex);
		}
		finally
		{
			if (!displayList.IsNull)
				ImpellerDisplayListRelease(displayList);
			ImpellerSurfaceRelease(surface);
		}
		PresentedOrRetry(false);
		ImpellerFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
	}

	/// <summary>Refreshes a frame the screen missed is offered again for, before waiting for the scene's next change.</summary>
	const int MaxPresentRetries = 30;

	/// <summary>
	/// After a frame: when the retained surface got damage the screen didn't (<paramref name="missed"/>), present it at the next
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

	static ImpellerKeyModifiers Modifiers(NSEvent e)
	{
		var flags = e.ModifierFlags;
		var m = ImpellerKeyModifiers.None;
		if (flags.HasFlag(NSEventModifierMask.ShiftKeyMask)) m |= ImpellerKeyModifiers.Shift;
		if (flags.HasFlag(NSEventModifierMask.ControlKeyMask)) m |= ImpellerKeyModifiers.Control;
		if (flags.HasFlag(NSEventModifierMask.AlternateKeyMask)) m |= ImpellerKeyModifiers.Alt;
		if (flags.HasFlag(NSEventModifierMask.CommandKeyMask)) m |= ImpellerKeyModifiers.Meta;
		return m;
	}

	static ImpellerPointerButtons Buttons(nuint pressed)
	{
		var b = ImpellerPointerButtons.None;
		if ((pressed & 1) != 0) b |= ImpellerPointerButtons.Primary;
		if ((pressed & 2) != 0) b |= ImpellerPointerButtons.Secondary;
		if ((pressed & 4) != 0) b |= ImpellerPointerButtons.Middle;
		return b;
	}

	static ImpellerPointerDevice PointerDevice(NSEvent e) => e.Subtype == (short)NSEventSubtype.TabletPoint ? ImpellerPointerDevice.Pen : ImpellerPointerDevice.Mouse;

	// A control-click is a right click on the Mac.
	static ImpellerPointerButtons PressedButton(NSEvent e, ImpellerPointerButtons button)
		=> button == ImpellerPointerButtons.Primary && e.ModifierFlags.HasFlag(NSEventModifierMask.ControlKeyMask) ? ImpellerPointerButtons.Secondary : button;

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
		_host.Root?.OnPointerPressed(1, Location(theEvent), PointerDevice(theEvent), PressedButton(theEvent, ImpellerPointerButtons.Primary), Modifiers(theEvent));
	}
	public override void RightMouseDown(NSEvent theEvent)
	{
		TakeKeyboard();
		_host.Root?.OnPointerPressed(1, Location(theEvent), PointerDevice(theEvent), ImpellerPointerButtons.Secondary, Modifiers(theEvent));
	}
	public override void OtherMouseDown(NSEvent theEvent)
	{
		TakeKeyboard();
		_host.Root?.OnPointerPressed(1, Location(theEvent), PointerDevice(theEvent), ImpellerPointerButtons.Middle, Modifiers(theEvent));
	}
	public override void MouseUp(NSEvent theEvent) => _host.Root?.OnPointerReleased(1, Location(theEvent), PointerDevice(theEvent), PressedButton(theEvent, ImpellerPointerButtons.Primary), Modifiers(theEvent));
	public override void RightMouseUp(NSEvent theEvent) => _host.Root?.OnPointerReleased(1, Location(theEvent), PointerDevice(theEvent), ImpellerPointerButtons.Secondary, Modifiers(theEvent));
	public override void OtherMouseUp(NSEvent theEvent) => _host.Root?.OnPointerReleased(1, Location(theEvent), PointerDevice(theEvent), ImpellerPointerButtons.Middle, Modifiers(theEvent));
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
	static ImpellerWheelPhase WheelPhase(NSEvent e)
	{
		const NSEventPhase over = NSEventPhase.Ended | NSEventPhase.Cancelled;
		if (e.MomentumPhase != NSEventPhase.None)
			return (e.MomentumPhase & over) != 0 ? ImpellerWheelPhase.Ended : ImpellerWheelPhase.Momentum;
		if (e.Phase != NSEventPhase.None)
			return (e.Phase & over) != 0 ? ImpellerWheelPhase.Ended : ImpellerWheelPhase.Changed;
		return ImpellerWheelPhase.None;
	}

	internal void SetPointerCursor(ImpellerCursor cursor)
	{
		_cursor = cursor switch
		{
			ImpellerCursor.Hand => NSCursor.PointingHandCursor,
			ImpellerCursor.IBeam => NSCursor.IBeamCursor,
			ImpellerCursor.Move => NSCursor.OpenHandCursor,
			ImpellerCursor.ResizeHorizontal => NSCursor.ResizeLeftRightCursor,
			ImpellerCursor.ResizeVertical => NSCursor.ResizeUpDownCursor,
			ImpellerCursor.NotAllowed => NSCursor.OperationNotAllowedCursor,
			_ => NSCursor.ArrowCursor,
		};
		_cursor.Set();
	}

	// ── Keyboard and the input method ───────────────────────────────────────

	/// <summary>The focused text field, or null: typing then only goes to key handlers.</summary>
	internal ImpellerTextInputState? TextInput { get; set; }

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
