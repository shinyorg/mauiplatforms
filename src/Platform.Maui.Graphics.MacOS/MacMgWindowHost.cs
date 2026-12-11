using AppKit;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using ObjCRuntime;
using Microsoft.Maui.Platform.MauiGraphics.Apple.Media;
using Microsoft.Maui.Platform.MauiGraphics.Media;

namespace Microsoft.Maui.Platform.MauiGraphics.MacOS;

/// <summary>One MAUI window on macOS: an NSWindow whose content view Microsoft.Maui.Graphics draws into with CoreGraphics.</summary>
public sealed class MacMgWindowHost : IMgWindowHost, IMgPositionedWindowHost, IMgNativeViews, IMgNativeMenuBar, IMgFullScreenWindowHost
{
	readonly MacMgApplication _application;
	readonly NSWindow _window;
	readonly MgCanvasView _view;
	readonly WindowDelegate _delegate;
	MgRoot? _root;

	public MacMgWindowHost(MacMgApplication application, IWindow virtualWindow)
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
		_view = new MgCanvasView(this);
		_window.ContentView = _view;
		_delegate = new WindowDelegate(this);
		_window.Delegate = _delegate;
		_window.Center();
		_window.MakeKeyAndOrderFront(null);
		_window.MakeFirstResponder(_view);
	}

	internal MgRoot? Root => _root;

	public void Attach(MgRoot root)
	{
		_root = root;
		_view.Accessibility?.Dispose();
		_view.Accessibility = new MacAccessibility(_view, root);
	}

	MacFlippedView? _overlay;

	/// <summary>The layer native views (web views) sit in, over the canvas view and in the scene's coordinates.</summary>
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

	void ApplyMenuBar() => MacMgApplication.SetMainMenu(MacMenuBar.Items(_menuBar));

	public IMgWebView? CreateWebView() => new MacWebView(Overlay);

	public IMgHybridWebView? CreateHybridWebView() => MacHybridWebView.Create(Overlay);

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

	public void RequestFrame() => _view.RequestDisplay();

	public void SetCursor(MgCursor cursor) => _view.SetPointerCursor(cursor);

	public void SetTitle(string? title) => _window.Title = string.IsNullOrEmpty(title) ? NSProcessInfo.ProcessInfo.ProcessName : title;

	public void UpdateTextInput(MgTextInputState? state) => _view.TextInput = state;

	public IMgClipboard Clipboard { get; } = new MacClipboard();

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

	sealed class WindowDelegate(MacMgWindowHost host) : NSWindowDelegate
	{
		public override void DidResize(NSNotification notification) => host._root?.OnHostResized();

		public override void DidMove(NSNotification notification) => host._root?.OnHostResized();

		public override void DidChangeBackingProperties(NSNotification notification)
		{
			host._view.NeedsDisplay = true;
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

sealed class MacClipboard : IMgClipboard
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
/// The view a window's scene is drawn into (Microsoft.Maui.Graphics' CoreGraphics canvas, in drawRect), and where
/// AppKit's mouse, keyboard and input method events enter the scene. It draws on demand:
/// <see cref="MacMgWindowHost.RequestFrame"/> marks it as needing display.
/// </summary>
sealed class MgCanvasView : NSView, INSTextInputClient
{
	readonly MacMgWindowHost _host;
	// Tells video sources which view draws them (frame pacing, picture-in-picture).
	readonly Apple.Media.AppleMetalFrame _gpuFrame;
	readonly PlatformCanvas _canvas;
	NSTrackingArea? _tracking;
	NSCursor _cursor = NSCursor.ArrowCursor;

	public MgCanvasView(MacMgWindowHost host) : base(CGRect.Empty)
	{
		_host = host;
		_gpuFrame = new Apple.Media.AppleMetalFrame(this);
		var colorSpace = CGColorSpace.CreateSrgb();
		_canvas = new PlatformCanvas(() => colorSpace);
		WantsLayer = true;
		LayerContentsRedrawPolicy = NSViewLayerContentsRedrawPolicy.OnSetNeedsDisplay;
	}

	public override bool IsFlipped => true;

	public override bool IsOpaque => true;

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

	// ── Drawing ─────────────────────────────────────────────────────────────

	public override void SetFrameSize(CGSize newSize)
	{
		base.SetFrameSize(newSize);
		_host.Root?.InvalidateVisual();
	}

	bool _drawing;

	/// <summary>
	/// Marks the view for display. A request made while drawing (the scene asking for its next animation frame) is
	/// posted for after the draw: AppKit clears needsDisplay when drawRect returns.
	/// </summary>
	internal void RequestDisplay()
	{
		if (!_drawing)
		{
			NeedsDisplay = true;
			return;
		}
		CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => NeedsDisplay = true);
	}

	public override void DrawRect(CGRect dirtyRect)
	{
		_drawing = true;
		try
		{
			Draw();
		}
		finally
		{
			_drawing = false;
		}
	}

	void Draw()
	{
		if (_host.Root is not { } root || NSGraphicsContext.CurrentContext?.CGContext is not { } context)
			return;
		var scale = (float)(Window?.BackingScaleFactor ?? 2);
		var width = (float)Bounds.Width * scale;
		var height = (float)Bounds.Height * scale;
		if (width <= 0 || height <= 0)
			return;
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		try
		{
			// The scene records the whole window in pixels, then Maui.Graphics' canvas draws it into the view's
			// context (which is in points: scaled back down).
			using var canvas = new MgCanvas(RenderRect.Create(width, height));
			using (MgGpuFrame.Enter(_gpuFrame))
				root.RenderFrame(canvas);
			var picture = canvas.EndRecording();
			context.SaveState();
			context.ScaleCTM(1 / scale, 1 / scale);
			_canvas.Context = context;
			_canvas.DisplayScale = scale;
			new MgCanvasPlayer(_canvas, MgGraphics.Platform).Play(picture);
			context.RestoreState();
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled("frame", ex);
		}
		finally
		{
			_canvas.Context = null;
		}
		MgFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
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

	static MgKeyModifiers Modifiers(NSEvent e)
	{
		var flags = e.ModifierFlags;
		var m = MgKeyModifiers.None;
		if (flags.HasFlag(NSEventModifierMask.ShiftKeyMask)) m |= MgKeyModifiers.Shift;
		if (flags.HasFlag(NSEventModifierMask.ControlKeyMask)) m |= MgKeyModifiers.Control;
		if (flags.HasFlag(NSEventModifierMask.AlternateKeyMask)) m |= MgKeyModifiers.Alt;
		if (flags.HasFlag(NSEventModifierMask.CommandKeyMask)) m |= MgKeyModifiers.Meta;
		return m;
	}

	static MgPointerButtons Buttons(nuint pressed)
	{
		var b = MgPointerButtons.None;
		if ((pressed & 1) != 0) b |= MgPointerButtons.Primary;
		if ((pressed & 2) != 0) b |= MgPointerButtons.Secondary;
		if ((pressed & 4) != 0) b |= MgPointerButtons.Middle;
		return b;
	}

	static MgPointerDevice PointerDevice(NSEvent e) => e.Subtype == (short)NSEventSubtype.TabletPoint ? MgPointerDevice.Pen : MgPointerDevice.Mouse;

	// A control-click is a right click on the Mac.
	static MgPointerButtons PressedButton(NSEvent e, MgPointerButtons button)
		=> button == MgPointerButtons.Primary && e.ModifierFlags.HasFlag(NSEventModifierMask.ControlKeyMask) ? MgPointerButtons.Secondary : button;

	public override void MouseDown(NSEvent theEvent) => _host.Root?.OnPointerPressed(1, Location(theEvent), PointerDevice(theEvent), PressedButton(theEvent, MgPointerButtons.Primary), Modifiers(theEvent));
	public override void RightMouseDown(NSEvent theEvent) => _host.Root?.OnPointerPressed(1, Location(theEvent), PointerDevice(theEvent), MgPointerButtons.Secondary, Modifiers(theEvent));
	public override void OtherMouseDown(NSEvent theEvent) => _host.Root?.OnPointerPressed(1, Location(theEvent), PointerDevice(theEvent), MgPointerButtons.Middle, Modifiers(theEvent));
	public override void MouseUp(NSEvent theEvent) => _host.Root?.OnPointerReleased(1, Location(theEvent), PointerDevice(theEvent), PressedButton(theEvent, MgPointerButtons.Primary), Modifiers(theEvent));
	public override void RightMouseUp(NSEvent theEvent) => _host.Root?.OnPointerReleased(1, Location(theEvent), PointerDevice(theEvent), MgPointerButtons.Secondary, Modifiers(theEvent));
	public override void OtherMouseUp(NSEvent theEvent) => _host.Root?.OnPointerReleased(1, Location(theEvent), PointerDevice(theEvent), MgPointerButtons.Middle, Modifiers(theEvent));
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
	static MgWheelPhase WheelPhase(NSEvent e)
	{
		const NSEventPhase over = NSEventPhase.Ended | NSEventPhase.Cancelled;
		if (e.MomentumPhase != NSEventPhase.None)
			return (e.MomentumPhase & over) != 0 ? MgWheelPhase.Ended : MgWheelPhase.Momentum;
		if (e.Phase != NSEventPhase.None)
			return (e.Phase & over) != 0 ? MgWheelPhase.Ended : MgWheelPhase.Changed;
		return MgWheelPhase.None;
	}

	internal void SetPointerCursor(MgCursor cursor)
	{
		_cursor = cursor switch
		{
			MgCursor.Hand => NSCursor.PointingHandCursor,
			MgCursor.IBeam => NSCursor.IBeamCursor,
			MgCursor.Move => NSCursor.OpenHandCursor,
			MgCursor.ResizeHorizontal => NSCursor.ResizeLeftRightCursor,
			MgCursor.ResizeVertical => NSCursor.ResizeUpDownCursor,
			MgCursor.NotAllowed => NSCursor.OperationNotAllowedCursor,
			_ => NSCursor.ArrowCursor,
		};
		_cursor.Set();
	}

	// ── Keyboard and the input method ───────────────────────────────────────

	/// <summary>The focused text field, or null: typing then only goes to key handlers.</summary>
	internal MgTextInputState? TextInput { get; set; }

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
