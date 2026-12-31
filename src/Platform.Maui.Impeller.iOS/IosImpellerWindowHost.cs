using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Platform.AppleHost;
using Metal;
using MetalKit;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using Microsoft.Maui.Platform.Impeller.Apple;
using Microsoft.Maui.Platform.Impeller.Apple.Media;
using Microsoft.Maui.Platform.Impeller.Media;
using UIKit;

namespace Microsoft.Maui.Platform.Impeller.iOS;

/// <summary>
/// One MAUI window on iOS: a UIWindow in a window scene whose root view is a Metal surface Impeller draws into. The scene
/// covers the whole view above the on-screen keyboard; the safe area (status bar, notch, home indicator) is reported
/// as <see cref="SafeAreaInsets"/> and applied by pages and layouts as their SafeAreaEdges ask.
/// </summary>
public sealed class IosImpellerWindowHost : IImpellerWindowHost, IImpellerNativeViews, IImpellerFullScreenWindowHost
{
	readonly IosImpellerApplication _application;
	readonly UIWindow _window;
	readonly ImpellerViewController _controller;
	readonly ImpellerMetalUIView _view;
	readonly NSObject _keyboardObserver;
	ImpellerRoot? _root;
	double _keyboardOverlap;
	bool _closed;

	internal IosImpellerWindowHost(IosImpellerApplication application, UIWindowScene scene, IWindow virtualWindow)
	{
		_application = application;
		_view = new ImpellerMetalUIView(this);
		_controller = new ImpellerViewController(this, _view);
		_window = new UIWindow(scene) { RootViewController = _controller };
		if (scene.Delegate is ImpellerSceneDelegate sceneDelegate)
		{
			sceneDelegate.Window = _window;
			sceneDelegate.Host = this;
		}
		_keyboardObserver = UIKeyboard.Notifications.ObserveWillChangeFrame(OnKeyboardFrameChanged);
		ApplyUserTheme();
		ImpellerTheme.Changed += OnImpellerThemeChangedForWindow;
		_window.MakeKeyAndVisible();
		_controller.BecomeFirstResponder();
		// Essentials (MAUI's own iOS build) presents its pickers and sheets from the current view controller.
		Microsoft.Maui.ApplicationModel.WindowStateManager.Default.Init(() => _window.RootViewController);
	}

	internal ImpellerRoot? Root => _root;

	internal UIViewController ViewController => _controller;

	public void Attach(ImpellerRoot root)
	{
		_root = root;
		_view.Accessibility?.Dispose();
		_view.Accessibility = new IosAccessibility(_view, this, root);
	}

	/// <summary>
	/// The scene's area in the view: all of it but what the docked keyboard covers. The status bar, notch and home
	/// indicator are inside it (<see cref="SafeAreaInsets"/>): pages and layouts keep clear of them as their
	/// SafeAreaEdges ask.
	/// </summary>
	internal UIEdgeInsets ContentInsets => new(0, 0, (nfloat)_keyboardOverlap, 0);

	/// <summary>The safe area's insets in the scene; the home indicator's is gone while the keyboard covers it.</summary>
	public Thickness SafeAreaInsets
	{
		get
		{
			var safe = _view.SafeAreaInsets;
			return new Thickness(safe.Left, safe.Top, safe.Right, Math.Max(0, (double)safe.Bottom - _keyboardOverlap));
		}
	}

	public Size Size
	{
		get
		{
			var bounds = _view.Bounds;
			var insets = ContentInsets;
			return new Size(Math.Max(0, bounds.Width - insets.Left - insets.Right), Math.Max(0, bounds.Height - insets.Top - insets.Bottom));
		}
	}

	public double Scale => _view.ContentScaleFactor;

	public void RequestFrame() => _view.ScheduleFrame();

	public void SetCursor(ImpellerCursor cursor)
	{
	}

	public void SetTitle(string? title) => _window.WindowScene?.Title = title ?? string.Empty;

	public void UpdateTextInput(ImpellerTextInputState? state) => _view.SetTextInput(state);

	public IImpellerClipboard Clipboard { get; } = new IosClipboard();

	public void Close()
	{
		if (_closed)
			return;
		_closed = true;
		if (_window.WindowScene?.Session is { } session)
			UIApplication.SharedApplication.RequestSceneSessionDestruction(session, null, null);
	}

	// ── Fullscreen: the status bar and home indicator hidden, the strips around the safe area black ──

	bool _fullScreen;

	public bool IsFullScreen => _fullScreen;

	public event EventHandler? FullScreenChanged;

	public void SetFullScreen(bool fullScreen)
	{
		if (fullScreen == _fullScreen)
			return;
		_fullScreen = fullScreen;
		_controller.SetNeedsStatusBarAppearanceUpdate();
		_controller.SetNeedsUpdateOfHomeIndicatorAutoHidden();
		_root?.InvalidateVisual();
		FullScreenChanged?.Invoke(this, EventArgs.Empty);
	}

	UIView? _overlay;

	/// <summary>The layer native views (web views) sit in: over the Metal view, in the scene's coordinates.</summary>
	UIView Overlay
	{
		get
		{
			if (_overlay is null)
			{
				_overlay = new IosPassThroughView(CGRect.Empty) { BackgroundColor = UIColor.Clear };
				_view.AddSubview(_overlay);
				LayoutOverlay();
			}
			return _overlay;
		}
	}

	void LayoutOverlay()
	{
		if (_overlay is null)
			return;
		var insets = ContentInsets;
		var size = Size;
		_overlay.Frame = new CGRect(insets.Left, insets.Top, size.Width, size.Height);
	}

	public IImpellerWebView? CreateWebView() => new IosWebView(Overlay);

	public IImpellerHybridWebView? CreateHybridWebView() => IosHybridWebView.Create(Overlay);

	public IImpellerNativeView? CreatePlatformView(object platformView)
		=> platformView is UIView view ? new IosPlatformViewSlot(Overlay, view) : null;

	/// <summary>The view's size, safe area or keyboard changed.</summary>
	internal void OnLayoutChanged()
	{
		LayoutOverlay();
		_root?.OnHostResized();
		_root?.InvalidateVisual();
	}

	void OnKeyboardFrameChanged(object? sender, UIKeyboardEventArgs e)
	{
		var end = _view.ConvertRectFromCoordinateSpace(e.FrameEnd, UIScreen.MainScreen.CoordinateSpace);
		var overlap = Math.Max(0, _view.Bounds.Bottom - end.Top);
		// A floating or undocked keyboard (iPad) doesn't reach the bottom edge: nothing to make room for.
		if (end.Bottom < _view.Bounds.Bottom - 1)
			overlap = 0;
		if (Math.Abs(overlap - _keyboardOverlap) < 0.5)
			return;
		_keyboardOverlap = overlap;
		OnLayoutChanged();
		// The window got smaller: keep the field being edited above the keyboard.
		if (overlap > 0)
			_root?.RevealTextInput();
	}

	/// <summary>A text field gained focus while the keyboard was already up (its frame won't change): reveal it.</summary>
	internal void OnTextInputTargetChanged()
	{
		if (_keyboardOverlap > 0)
			CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => _root?.RevealTextInput());
	}

	/// <summary>
	/// The system's light/dark setting may have changed. It is read from the window scene, which the window's
	/// override (<see cref="ApplyUserTheme"/>) doesn't reach, so a forced app theme isn't taken for the system's.
	/// </summary>
	internal void OnThemeChanged() => _application.SetSystemTheme(IosTheme.Current(SystemTraits));

	UITraitCollection SystemTraits => _window.WindowScene?.TraitCollection ?? UIScreen.MainScreen.TraitCollection;

	void OnImpellerThemeChangedForWindow(object? sender, EventArgs e) => ApplyUserTheme();

	/// <summary>
	/// Application.UserAppTheme as the window's interface style, as MAUI does on iOS, so the parts UIKit draws (the
	/// keyboard, context menus, system sheets) follow the app's theme; unspecified follows the system again.
	/// </summary>
	void ApplyUserTheme()
	{
		var style = ImpellerTheme.UserTheme switch
		{
			AppTheme.Light => UIUserInterfaceStyle.Light,
			AppTheme.Dark => UIUserInterfaceStyle.Dark,
			_ => UIUserInterfaceStyle.Unspecified,
		};
		if (_window.OverrideUserInterfaceStyle != style)
			_window.OverrideUserInterfaceStyle = style;
	}

	internal void OnSceneEnteredBackground() => _view.StopDrawing();

	internal void OnSceneEnteringForeground() => _view.ResumeDrawing();

	internal void OnSceneActivated()
	{
		_view.ResumeDrawing();
		if (_root is { } root)
			_application.OnWindowActivated(root);
	}

	internal void OnSceneDeactivated()
	{
		if (_root is { } root)
			_application.OnWindowDeactivated(root);
	}

	internal void OnSceneDisconnected()
	{
		_closed = true;
		ImpellerTheme.Changed -= OnImpellerThemeChangedForWindow;
		_keyboardObserver.Dispose();
		_view.Accessibility?.Dispose();
		_view.Accessibility = null;
		if (_root is { } root)
			_application.OnWindowClosed(root);
	}

	/// <summary>Where a point in the view is in the scene (which starts at the safe area's top-left corner).</summary>
	internal Point ToScene(CGPoint p)
	{
		var insets = ContentInsets;
		return new Point(p.X - insets.Left, p.Y - insets.Top);
	}
}

sealed class IosClipboard : IImpellerClipboard
{
	public Task<string?> GetTextAsync() => Task.FromResult(UIPasteboard.General.String);

	public Task SetTextAsync(string? text)
	{
		UIPasteboard.General.String = text ?? string.Empty;
		return Task.CompletedTask;
	}
}

/// <summary>
/// The window's root view controller: hosts the Metal view, reports safe area, size and theme changes, follows the
/// theme with the status bar, and takes hardware keyboard presses while no text field is being edited.
/// </summary>
sealed class ImpellerViewController : UIViewController
{
	readonly IosImpellerWindowHost _host;
	readonly ImpellerMetalUIView _skiaView;

	public ImpellerViewController(IosImpellerWindowHost host, ImpellerMetalUIView view)
	{
		_host = host;
		_skiaView = view;
		ImpellerTheme.Changed += OnImpellerThemeChanged;
	}

	public override void LoadView() => View = _skiaView;

	public override void ViewDidLayoutSubviews()
	{
		base.ViewDidLayoutSubviews();
		_host.OnLayoutChanged();
	}

	public override void ViewSafeAreaInsetsDidChange()
	{
		base.ViewSafeAreaInsetsDidChange();
		_host.OnLayoutChanged();
	}

#pragma warning disable CA1422 // TraitCollectionDidChange: deprecated in iOS 17 for registerForTraitChanges, which takes trait types.
	public override void TraitCollectionDidChange(UITraitCollection? previousTraitCollection)
	{
		base.TraitCollectionDidChange(previousTraitCollection);
		if (previousTraitCollection is null || previousTraitCollection.UserInterfaceStyle != TraitCollection.UserInterfaceStyle)
			_host.OnThemeChanged();
	}
#pragma warning restore CA1422

	void OnImpellerThemeChanged(object? sender, EventArgs e) => SetNeedsStatusBarAppearanceUpdate();

	public override bool PrefersStatusBarHidden() => _host.IsFullScreen;

	public override bool PrefersHomeIndicatorAutoHidden => _host.IsFullScreen;

	public override UIStatusBarStyle PreferredStatusBarStyle()
		=> ImpellerTheme.Current.Background.Red * 0.299 + ImpellerTheme.Current.Background.Green * 0.587 + ImpellerTheme.Current.Background.Blue * 0.114 < 128
			? UIStatusBarStyle.LightContent
			: UIStatusBarStyle.DarkContent;

	public override bool CanBecomeFirstResponder => true;

	public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
	{
		// While a field is edited the key input view offered these presses already; they reach this controller
		// only because the scene didn't handle them, so they aren't offered twice.
		if (_skiaView.IsEditingText || !IosKeys.Down(_host.Root, presses))
			base.PressesBegan(presses, evt);
	}

	public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
	{
		if (!_skiaView.IsEditingText)
			IosKeys.Up(_host.Root, presses);
		base.PressesEnded(presses, evt);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
			ImpellerTheme.Changed -= OnImpellerThemeChanged;
		base.Dispose(disposing);
	}
}

/// <summary>Hardware keyboard presses (UIKey) as the scene's key names.</summary>
static class IosKeys
{
	public static ImpellerKeyModifiers Modifiers(UIKeyModifierFlags flags)
	{
		var m = ImpellerKeyModifiers.None;
		if (flags.HasFlag(UIKeyModifierFlags.Shift)) m |= ImpellerKeyModifiers.Shift;
		if (flags.HasFlag(UIKeyModifierFlags.Control)) m |= ImpellerKeyModifiers.Control;
		if (flags.HasFlag(UIKeyModifierFlags.Alternate)) m |= ImpellerKeyModifiers.Alt;
		if (flags.HasFlag(UIKeyModifierFlags.Command)) m |= ImpellerKeyModifiers.Meta;
		return m;
	}

	public static string Name(UIKey key) => key.KeyCode switch
	{
		UIKeyboardHidUsage.KeyboardReturnOrEnter or UIKeyboardHidUsage.KeypadEnter => "Enter",
		UIKeyboardHidUsage.KeyboardTab => "Tab",
		UIKeyboardHidUsage.KeyboardSpacebar => " ",
		UIKeyboardHidUsage.KeyboardDeleteOrBackspace => "Backspace",
		UIKeyboardHidUsage.KeyboardDeleteForward => "Delete",
		UIKeyboardHidUsage.KeyboardEscape => "Escape",
		UIKeyboardHidUsage.KeyboardHome => "Home",
		UIKeyboardHidUsage.KeyboardEnd => "End",
		UIKeyboardHidUsage.KeyboardPageUp => "PageUp",
		UIKeyboardHidUsage.KeyboardPageDown => "PageDown",
		UIKeyboardHidUsage.KeyboardLeftArrow => "ArrowLeft",
		UIKeyboardHidUsage.KeyboardRightArrow => "ArrowRight",
		UIKeyboardHidUsage.KeyboardUpArrow => "ArrowUp",
		UIKeyboardHidUsage.KeyboardDownArrow => "ArrowDown",
		UIKeyboardHidUsage.KeyboardF1 => "F1",
		UIKeyboardHidUsage.KeyboardF2 => "F2",
		UIKeyboardHidUsage.KeyboardF3 => "F3",
		UIKeyboardHidUsage.KeyboardF4 => "F4",
		UIKeyboardHidUsage.KeyboardF5 => "F5",
		_ => key.CharactersIgnoringModifiers ?? "",
	};

	/// <summary>Offers each pressed key to the scene; true when it handled them all (UIKit then doesn't type them).</summary>
	public static bool Down(ImpellerRoot? root, NSSet<UIPress> presses)
	{
		if (root is null)
			return false;
		var handled = true;
		foreach (var key in presses.ToArray().Select(p => p.Key).OfType<UIKey>())
			handled &= root.OnKeyDown(Name(key), Modifiers(key.ModifierFlags));
		return handled && presses.Count > 0;
	}

	public static void Up(ImpellerRoot? root, NSSet<UIPress> presses)
	{
		if (root is null)
			return;
		foreach (var key in presses.ToArray().Select(p => p.Key).OfType<UIKey>())
			root.OnKeyUp(Name(key), Modifiers(key.ModifierFlags));
	}
}

/// <summary>
/// The Metal-backed view a window's scene is drawn into (Impeller on Metal), and where touches enter the
/// scene (each touch its own pointer, so pinches and multi-finger gestures work). It draws on demand:
/// <see cref="IosImpellerWindowHost.RequestFrame"/> draws at the next display refresh (a paused CADisplayLink), and UIKit's
/// own redraws (resizes) come through setNeedsDisplay.
/// </summary>
sealed class ImpellerMetalUIView : MTKView, IMTKViewDelegate
{
	readonly IosImpellerWindowHost _host;
	readonly ImpellerContext _context;
	// Tells video sources which view draws them (frame pacing, picture-in-picture).
	readonly AppleMetalFrame _gpuFrame;
	// The last frame, kept for partial repaints (a drawable's contents are undefined).
	readonly ImpellerRetainedSurface _retained = new();
	// The retained surface holds a frame the screen hasn't shown (no drawable came in time): it goes out at the next
	// refresh even if nothing changes in between, or the last step of an animation would stay off screen until
	// something else repaints there.
	bool _unpresented;
	int _presentRetries;
	readonly Dictionary<IntPtr, long> _touchIds = new();
	readonly ImpellerKeyInputView _keyInput;
	long _nextTouchId = 1;
	CADisplayLink? _frameLink;
	ImpellerView? _textInputTarget;
	readonly IosLoginFields _loginFields;

	public ImpellerMetalUIView(IosImpellerWindowHost host) : base(CGRect.Empty, MTLDevice.SystemDefault)
	{
		_host = host;
		_ = Device ?? throw new PlatformNotSupportedException("This device has no Metal device.");
		// Impeller's Metal context draws on the system default device, the one this view's layer uses.
		_context = Apple.AppleImpellerGraphics.Context;
		_gpuFrame = new AppleMetalFrame(this);

		ColorPixelFormat = MTLPixelFormat.BGRA8Unorm;
		DepthStencilPixelFormat = MTLPixelFormat.Invalid;
		SampleCount = 1;
		FramebufferOnly = false;
		// Draw only when the scene asks (setNeedsDisplay), not every display refresh.
		Paused = true;
		EnableSetNeedsDisplay = true;
		AutoResizeDrawable = true;
		MultipleTouchEnabled = true;
		ContentScaleFactor = UIScreen.MainScreen.Scale;
		Delegate = this;

		_keyInput = new ImpellerKeyInputView(host) { Frame = new CGRect(0, 0, 1, 1), Alpha = 0 };
		AddSubview(_keyInput);
		_loginFields = new IosLoginFields(host, this);

		// The text edit menu (cut, copy, paste, select all) for the focused drawn field: on a long press in it, and
		// when a touch in it leaves text selected (a double tap, a drag). The recognizer only watches: the touches
		// still reach the scene.
		if (OperatingSystem.IsIOSVersionAtLeast(16))
		{
			// On the key input view: the menu's standard actions come from the responder chain of the interaction's
			// view, and that view is the first responder implementing them.
			_editMenu = new UIEditMenuInteraction((IUIEditMenuInteractionDelegate?)null);
			_keyInput.AddInteraction(_editMenu);
			_keyInput.BeforeEdit = DismissEditMenu;
			var longPress = new UILongPressGestureRecognizer(OnLongPress)
			{
				CancelsTouchesInView = false,
				DelaysTouchesBegan = false,
				DelaysTouchesEnded = false,
				MinimumPressDuration = 0.5,
			};
			AddGestureRecognizer(longPress);
		}

		// The iPad pointer (a trackpad or mouse) and a hovering Apple Pencil: hover highlights, the PointerOver visual
		// state and PointerGestureRecognizer's entered / moved / exited. Touches don't hover.
		var hover = new UIHoverGestureRecognizer(OnHover);
		AddGestureRecognizer(hover);

		// Drops from outside the app: files from the Files app and other apps, text, links (src/Shared/Apple). The
		// interaction holds its delegate weakly: the view keeps it.
		_drop = IosExternalDrop.Attach(this, new AppleExternalDropTarget(() => host.Root), host.ToScene);
	}

	readonly IosExternalDrop _drop;

	// Hover isn't a touch: it has an id of its own (touch ids start at 1).
	const long HoverPointerId = 0;

	void OnHover(UIHoverGestureRecognizer recognizer)
	{
		if (_host.Root is not { } root)
			return;
		try
		{
			if (recognizer.State is UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed)
			{
				var modifiers = OperatingSystem.IsIOSVersionAtLeast(13, 4) || OperatingSystem.IsMacCatalyst()
					? IosKeys.Modifiers(recognizer.ModifierFlags)
					: ImpellerKeyModifiers.None;
				root.OnPointerMoved(HoverPointerId, _host.ToScene(recognizer.LocationInView(this)), ImpellerPointerDevice.Mouse, ImpellerPointerButtons.None, modifiers);
			}
			else
				root.OnPointerExitedWindow();
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("hover", ex);
		}
	}

	// ── Accessibility: the drawn scene's items as this container's elements (see IosAccessibility) ──

	internal IosAccessibility? Accessibility { get; set; }

	public override bool IsAccessibilityElement { get => false; set { } }

	/// <summary>The scene's items, then the native views placed over it (web views).</summary>
	[Export("accessibilityElements")]
	public NSObject[]? SceneAccessibilityElements
	{
		get => Accessibility?.Elements(Subviews.Where(v => v != _keyInput && !v.Hidden && v.Subviews.Length > 0));
	}

	/// <summary>The container side of scroll-to-visible (see <see cref="IosAccessibilityElement.AccessibilityScrollToVisible"/>).</summary>
	[Export("accessibilityScrollToVisibleWithChild:")]
	public bool AccessibilityScrollToVisible(NSObject child) => child is IosAccessibilityElement element && element.AccessibilityScrollToVisible();

	// ── Drawing ─────────────────────────────────────────────────────────────

	// iOS refuses GPU work from an app in the background (its command buffers fail), and Impeller isn't told: glyphs a
	// frame uploaded there count as being in its atlas though they never arrived, and text using them draws as garbage
	// until the process ends. So nothing is drawn in the background.
	bool _inBackground = UIApplication.SharedApplication.ApplicationState == UIApplicationState.Background;

	internal void StopDrawing()
	{
		_inBackground = true;
		_frameLink?.Paused = true;
	}

	internal void ResumeDrawing()
	{
		if (!_inBackground)
			return;
		_inBackground = false;
		_retained.Invalidate();
		_host.Root?.InvalidateVisual();
		ScheduleFrame();
	}

	/// <summary>
	/// Draws at the next display refresh. Not setNeedsDisplay: a scene that asks for a frame while drawing (animations)
	/// would keep Core Animation's commit busy and starve the main queue (dispatched actions, timers).
	/// </summary>
	internal void ScheduleFrame()
	{
		// ResumeDrawing asks for the frame when the app is back.
		if (_inBackground)
			return;
		if (_frameLink is null)
		{
			_frameLink = CADisplayLink.Create(OnFrameLink);
			_frameLink.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
		}
		_frameLink.Paused = false;
	}

	void OnFrameLink()
	{
		_frameLink?.Paused = true;
		Draw();
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_frameLink?.Invalidate();
			_frameLink = null;
		}
		base.Dispose(disposing);
	}

	public void DrawableSizeWillChange(MTKView view, CGSize size) => _host.Root?.InvalidateVisual();

	public void Draw(MTKView view)
	{
		// UIKit asks too (a resize for the app switcher's snapshots), not only ScheduleFrame.
		if (_inBackground || _host.Root is not { } root)
			return;
		var size = DrawableSize;
		if (size.Width <= 0 || size.Height <= 0)
			return;
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		var bounds = RenderRect.Create((float)size.Width, (float)size.Height);

		// The scene repaints its damage into a surface that keeps the last frame, then the whole surface is copied to
		// the drawable. Nothing damaged: nothing is presented.
		var retained = _retained.Acquire((int)size.Width, (int)size.Height, out var preserved);
		if (retained)
		{
			ImpellerFrameDamage damage;
			using (var canvas = new ImpellerCanvas(bounds))
			{
				damage = DrawScene(root, canvas, size, preserved);
				_retained.Draw(canvas);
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
				DrawScene(root, canvas, size, false);
				displayList = canvas.TakeDisplayList();
				ImpellerSurfaceDrawDisplayList(surface, displayList);
			}
			ImpellerSurfacePresent(surface);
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
	/// After a frame: when the retained surface got damage the screen didn't (<paramref name="missed"/>), present it at
	/// the next refresh. The scene's damage is spent once drawn, so without this its last change would show only when
	/// something else repaints.
	/// </summary>
	void PresentedOrRetry(bool missed)
	{
		_unpresented = missed && _presentRetries < MaxPresentRetries;
		_presentRetries = _unpresented ? _presentRetries + 1 : 0;
		if (_unpresented)
			ScheduleFrame();
	}

	ImpellerFrameDamage DrawScene(ImpellerRoot root, ImpellerCanvas canvas, CGSize size, bool preserved)
	{
		try
		{
			// The scene starts at the view's corner (the safe area is the scene's to apply, see ImpellerSafeArea).
			var insets = _host.ContentInsets;
			var scale = (float)ContentScaleFactor;
			var save = canvas.Save();
			canvas.Translate((float)insets.Left * scale, (float)insets.Top * scale);
			ImpellerFrameDamage damage;
			using (ImpellerGpuFrame.Enter(_gpuFrame))
				damage = root.RenderFrameRetained(canvas, preserved);
			canvas.RestoreToCount(save);
			if (_host.IsFullScreen && damage.IsFull)
			{
				var safe = _host.SafeAreaInsets;
				PaintStrips(canvas, new UIEdgeInsets((nfloat)safe.Top, (nfloat)safe.Left, (nfloat)Math.Max(safe.Bottom, (double)insets.Bottom), (nfloat)safe.Right), scale, size);
			}
			return damage;
		}
		catch (Exception ex)
		{
			_retained.Invalidate();
			ImpellerDiagnostics.ReportUnhandled("frame", ex);
			return default;
		}
	}

	/// <summary>Fullscreen: the strips outside the scene black, as around a video, instead of the theme's background.</summary>
	static void PaintStrips(ImpellerCanvas canvas, UIEdgeInsets insets, float scale, CGSize size)
	{
		canvas.ResetMatrix();
		var paint = new RenderPaint { Color = RenderColors.Black };
		var width = (float)size.Width;
		var height = (float)size.Height;
		var left = (float)insets.Left * scale;
		var top = (float)insets.Top * scale;
		var right = width - (float)insets.Right * scale;
		var bottom = height - (float)insets.Bottom * scale;
		canvas.DrawRect(RenderRect.Create(0, 0, width, top), paint);
		canvas.DrawRect(RenderRect.Create(0, bottom, width, height - bottom), paint);
		canvas.DrawRect(RenderRect.Create(0, top, left, bottom - top), paint);
		canvas.DrawRect(RenderRect.Create(right, top, width - right, bottom - top), paint);
	}

	// ── Touch ───────────────────────────────────────────────────────────────

	long TouchId(UITouch touch)
	{
		if (!_touchIds.TryGetValue(touch.Handle, out var id))
		{
			id = _nextTouchId++;
			_touchIds[touch.Handle] = id;
		}
		return id;
	}

	long EndTouch(UITouch touch)
	{
		var id = TouchId(touch);
		_touchIds.Remove(touch.Handle);
		return id;
	}

	static ImpellerPointerDevice PointerDevice(UITouch touch) => touch.Type == UITouchType.Stylus ? ImpellerPointerDevice.Pen : ImpellerPointerDevice.Touch;

	static ImpellerKeyModifiers Modifiers(UIEvent? evt) => evt is null ? ImpellerKeyModifiers.None : IosKeys.Modifiers(evt.ModifierFlags);

	static IEnumerable<UITouch> Touches(NSSet touches) => touches.ToArray<UITouch>();

	/// <summary>
	/// Hands one touch to the scene. An exception from app code (a gesture handler) is reported, not thrown back
	/// into UIKit, where it would end the app.
	/// </summary>
	void Safely(UITouch touch, Action<UITouch, ImpellerRoot> deliver)
	{
		if (_host.Root is not { } root)
			return;
		try
		{
			deliver(touch, root);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("touch", ex);
		}
	}

	public override void TouchesBegan(NSSet touches, UIEvent? evt)
	{
		// A touch ends a composition: it becomes text where it is, as in a native text view.
		_keyInput.CommitMarkedText();
		foreach (var touch in Touches(touches))
			Safely(touch, (t, root) => root.OnPointerPressed(TouchId(t), _host.ToScene(t.LocationInView(this)), PointerDevice(t), ImpellerPointerButtons.Primary, Modifiers(evt)));
	}

	public override void TouchesMoved(NSSet touches, UIEvent? evt)
	{
		foreach (var touch in Touches(touches))
			Safely(touch, (t, root) => root.OnPointerMoved(TouchId(t), _host.ToScene(t.LocationInView(this)), PointerDevice(t), ImpellerPointerButtons.Primary, Modifiers(evt)));
	}

	public override void TouchesEnded(NSSet touches, UIEvent? evt)
	{
		var all = Touches(touches).ToList();
		foreach (var touch in all)
			Safely(touch, (t, root) => root.OnPointerReleased(EndTouch(t), _host.ToScene(t.LocationInView(this)), PointerDevice(t), ImpellerPointerButtons.Primary, Modifiers(evt)));
		if (all.Count == 1 && _touchIds.Count == 0 && all[0].Type != UITouchType.Stylus)
			OfferEditMenu(all[0].LocationInView(this), afterLongPress: false);
	}

	// ── Text edit menu ──────────────────────────────────────────────────────

	readonly UIEditMenuInteraction? _editMenu;
	bool _longPressInField;

	void OnLongPress(UILongPressGestureRecognizer recognizer)
	{
		if (recognizer.State == UIGestureRecognizerState.Began)
			_longPressInField = InFocusedField(recognizer.LocationInView(this));
		else if (recognizer.State is UIGestureRecognizerState.Ended && _longPressInField)
			OfferEditMenu(recognizer.LocationInView(this), afterLongPress: true);
		if (recognizer.State is UIGestureRecognizerState.Ended or UIGestureRecognizerState.Cancelled or UIGestureRecognizerState.Failed)
			_longPressInField = false;
	}

	bool InFocusedField(CGPoint point)
		=> _host.Root is { IsTextInputFocused: true, FocusedView: { } field } && field.BoundsInRoot().Contains(_host.ToScene(point));

	/// <summary>Shows the edit menu over a touch in the focused field after a long press, or when it left a selection.</summary>
	void OfferEditMenu(CGPoint point, bool afterLongPress)
	{
		if (_editMenu is null || !OperatingSystem.IsIOSVersionAtLeast(16) || !InFocusedField(point))
			return;
		var state = _keyInput.State;
		if (state is null || (!afterLongPress && state.SelectionLength == 0))
			return;
		_editMenu.PresentEditMenu(UIEditMenuConfiguration.Create(null, _keyInput.ConvertPointFromView(point, this)));
	}

	/// <summary>Hides the edit menu (typing, focus moving away).</summary>
	internal void DismissEditMenu()
	{
		if (_editMenu is not null && OperatingSystem.IsIOSVersionAtLeast(16))
			_editMenu.DismissMenu();
	}

	public override void TouchesCancelled(NSSet touches, UIEvent? evt)
	{
		foreach (var touch in Touches(touches))
			Safely(touch, (t, root) => root.OnPointerCanceled(EndTouch(t)));
	}

	// ── Text input ──────────────────────────────────────────────────────────

	/// <summary>True while a focused text field has the keyboard (the key input view, or a login form's hidden field).</summary>
	internal bool IsEditingText => _keyInput.IsFirstResponder || _loginFields.IsEditing;

	internal void SetTextInput(ImpellerTextInputState? state)
	{
		var wasEditing = _keyInput.State is not null;
		_keyInput.State = state;
		var target = state is null ? null : _host.Root?.FocusedView;
		if (target != _textInputTarget)
		{
			_textInputTarget = target;
			if (target is not null)
				_host.OnTextInputTargetChanged();
		}
		if (state is null)
		{
			if (wasEditing && IsEditingText)
			{
				_keyInput.ResignFirstResponder();
				_loginFields.Hide();
				_host.ViewController.BecomeFirstResponder();
			}
			return;
		}
		var insets = _host.ContentInsets;
		var caret = new CGRect(state.CaretBounds.X + insets.Left, state.CaretBounds.Y + insets.Top, 1, Math.Max(1, state.CaretBounds.Height));
		// A login form's field types into a real (hidden) UITextField: UIKit offers Password AutoFill only to those.
		if (_loginFields.Show(state, caret))
			return;
		_keyInput.Frame = caret;
		if (!_keyInput.IsFirstResponder)
			_keyInput.BecomeFirstResponder();
		else if (_keyInput.TraitsChanged)
			_keyInput.ReloadInputViews();
	}
}
