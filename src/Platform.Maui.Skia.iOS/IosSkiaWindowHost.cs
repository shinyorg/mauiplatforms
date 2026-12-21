using CoreAnimation;
using CoreGraphics;
using Foundation;
using Metal;
using MetalKit;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using Microsoft.Maui.Platform.Skia.Apple.Media;
using Microsoft.Maui.Platform.Skia.Media;
using SkiaSharp;
using UIKit;

namespace Microsoft.Maui.Platform.Skia.iOS;

/// <summary>
/// One MAUI window on iOS: a UIWindow in a window scene whose root view is a Metal surface Skia draws into. The scene
/// covers the whole view above the on-screen keyboard; the safe area (status bar, notch, home indicator) is reported
/// as <see cref="SafeAreaInsets"/> and applied by pages and layouts as their SafeAreaEdges ask.
/// </summary>
public sealed class IosSkiaWindowHost : ISkiaWindowHost, ISkiaNativeViews, ISkiaFullScreenWindowHost
{
	readonly IosSkiaApplication _application;
	readonly UIWindow _window;
	readonly SkiaViewController _controller;
	readonly SkiaMetalUIView _view;
	readonly NSObject _keyboardObserver;
	SkiaRoot? _root;
	double _keyboardOverlap;
	bool _closed;

	internal IosSkiaWindowHost(IosSkiaApplication application, UIWindowScene scene, IWindow virtualWindow)
	{
		_application = application;
		_view = new SkiaMetalUIView(this);
		_controller = new SkiaViewController(this, _view);
		_window = new UIWindow(scene) { RootViewController = _controller };
		if (scene.Delegate is SkiaSceneDelegate sceneDelegate)
		{
			sceneDelegate.Window = _window;
			sceneDelegate.Host = this;
		}
		_keyboardObserver = UIKeyboard.Notifications.ObserveWillChangeFrame(OnKeyboardFrameChanged);
		ApplyUserTheme();
		SkiaTheme.Changed += OnSkiaThemeChanged;
		_window.MakeKeyAndVisible();
		_controller.BecomeFirstResponder();
		// Essentials (MAUI's own iOS build) presents its pickers and sheets from the current view controller.
		Microsoft.Maui.ApplicationModel.WindowStateManager.Default.Init(() => _window.RootViewController);
	}

	internal SkiaRoot? Root => _root;

	internal UIViewController ViewController => _controller;

	public void Attach(SkiaRoot root)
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

	public void SetCursor(SkiaCursor cursor)
	{
	}

	public void SetTitle(string? title) => _window.WindowScene?.Title = title ?? string.Empty;

	public void UpdateTextInput(SkiaTextInputState? state) => _view.SetTextInput(state);

	public ISkiaClipboard Clipboard { get; } = new IosClipboard();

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
				_overlay = new UIView(CGRect.Empty) { BackgroundColor = UIColor.Clear };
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

	public ISkiaWebView? CreateWebView() => new IosWebView(Overlay);

	public ISkiaHybridWebView? CreateHybridWebView() => IosHybridWebView.Create(Overlay);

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

	void OnSkiaThemeChanged(object? sender, EventArgs e) => ApplyUserTheme();

	/// <summary>
	/// Application.UserAppTheme as the window's interface style, as MAUI does on iOS, so the parts UIKit draws (the
	/// keyboard, context menus, system sheets) follow the app's theme; unspecified follows the system again.
	/// </summary>
	void ApplyUserTheme()
	{
		var style = SkiaTheme.UserTheme switch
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
		SkiaTheme.Changed -= OnSkiaThemeChanged;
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

sealed class IosClipboard : ISkiaClipboard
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
sealed class SkiaViewController : UIViewController
{
	readonly IosSkiaWindowHost _host;
	readonly SkiaMetalUIView _skiaView;

	public SkiaViewController(IosSkiaWindowHost host, SkiaMetalUIView view)
	{
		_host = host;
		_skiaView = view;
		SkiaTheme.Changed += OnSkiaThemeChanged;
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

	void OnSkiaThemeChanged(object? sender, EventArgs e) => SetNeedsStatusBarAppearanceUpdate();

	public override bool PrefersStatusBarHidden() => _host.IsFullScreen;

	public override bool PrefersHomeIndicatorAutoHidden => _host.IsFullScreen;

	public override UIStatusBarStyle PreferredStatusBarStyle()
		=> SkiaTheme.Current.Background.Red * 0.299 + SkiaTheme.Current.Background.Green * 0.587 + SkiaTheme.Current.Background.Blue * 0.114 < 128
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
			SkiaTheme.Changed -= OnSkiaThemeChanged;
		base.Dispose(disposing);
	}
}

/// <summary>Hardware keyboard presses (UIKey) as the scene's key names.</summary>
static class IosKeys
{
	public static SkiaKeyModifiers Modifiers(UIKeyModifierFlags flags)
	{
		var m = SkiaKeyModifiers.None;
		if (flags.HasFlag(UIKeyModifierFlags.Shift)) m |= SkiaKeyModifiers.Shift;
		if (flags.HasFlag(UIKeyModifierFlags.Control)) m |= SkiaKeyModifiers.Control;
		if (flags.HasFlag(UIKeyModifierFlags.Alternate)) m |= SkiaKeyModifiers.Alt;
		if (flags.HasFlag(UIKeyModifierFlags.Command)) m |= SkiaKeyModifiers.Meta;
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
	public static bool Down(SkiaRoot? root, NSSet<UIPress> presses)
	{
		if (root is null)
			return false;
		var handled = true;
		foreach (var key in presses.ToArray().Select(p => p.Key).OfType<UIKey>())
			handled &= root.OnKeyDown(Name(key), Modifiers(key.ModifierFlags));
		return handled && presses.Count > 0;
	}

	public static void Up(SkiaRoot? root, NSSet<UIPress> presses)
	{
		if (root is null)
			return;
		foreach (var key in presses.ToArray().Select(p => p.Key).OfType<UIKey>())
			root.OnKeyUp(Name(key), Modifiers(key.ModifierFlags));
	}
}

/// <summary>
/// The Metal-backed view a window's scene is drawn into (Skia's Ganesh Metal backend), and where touches enter the
/// scene (each touch its own pointer, so pinches and multi-finger gestures work). It draws on demand:
/// <see cref="IosSkiaWindowHost.RequestFrame"/> draws at the next display refresh (a paused CADisplayLink), and UIKit's
/// own redraws (resizes) come through setNeedsDisplay.
/// </summary>
sealed class SkiaMetalUIView : MTKView, IMTKViewDelegate
{
	readonly IosSkiaWindowHost _host;
	readonly IMTLCommandQueue _queue;
	GRContext _context;
	// Lets video and camera frames be wrapped as textures on this view's context while it draws.
	readonly AppleMetalFrame _gpuFrame;
	// The last frame, kept for partial repaints.
	readonly SkiaRetainedSurface _retained = new() { ColorType = SKColorType.Bgra8888 };
	readonly Dictionary<IntPtr, long> _touchIds = new();
	readonly SkiaKeyInputView _keyInput;
	long _nextTouchId = 1;
	CADisplayLink? _frameLink;
	SkiaView? _textInputTarget;

	public SkiaMetalUIView(IosSkiaWindowHost host) : base(CGRect.Empty, MTLDevice.SystemDefault)
	{
		_host = host;
		var device = Device ?? throw new PlatformNotSupportedException("This device has no Metal device.");
		_queue = device.CreateCommandQueue() ?? throw new PlatformNotSupportedException("Metal could not create a command queue.");
		_context = CreateContext(_queue)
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
		MultipleTouchEnabled = true;
		ContentScaleFactor = UIScreen.MainScreen.Scale;
		Delegate = this;

		_keyInput = new SkiaKeyInputView(host) { Frame = new CGRect(0, 0, 1, 1), Alpha = 0 };
		AddSubview(_keyInput);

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
	}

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
					: SkiaKeyModifiers.None;
				root.OnPointerMoved(HoverPointerId, _host.ToScene(recognizer.LocationInView(this)), SkiaPointerDevice.Mouse, SkiaPointerButtons.None, modifiers);
			}
			else
				root.OnPointerExitedWindow();
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("hover", ex);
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

	// iOS refuses GPU work from an app in the background (its command buffers fail), and Skia isn't told: the glyphs and
	// pictures a frame uploaded there count as being in its textures though they never arrived, and text using them
	// draws as garbage until the process ends. So nothing is drawn in the background, and the context starts over on
	// the way back, for a frame that was still on its way when the app left.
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
		ReplaceContext();
		_host.Root?.InvalidateVisual();
		ScheduleFrame();
	}

	/// <summary>A new Skia context on the same device and queue: everything the old one had uploaded is uploaded again as it's drawn.</summary>
	void ReplaceContext()
	{
		if (CreateContext(_queue) is not { } context)
			return;
		var old = _context;
		// The offscreen frame lives on the context going away.
		_retained.Dispose();
		_context = context;
		_gpuFrame.ReplaceContext(context);
		old.AbandonContext(true);
		old.Dispose();
	}

	static GRContext? CreateContext(IMTLCommandQueue queue) => GRContext.CreateMetal(new GRMtlBackendContext { Device = queue.Device, Queue = queue });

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
		var width = (int)size.Width;
		var height = (int)size.Height;

		// The scene repaints its damage into a texture that keeps the last frame (a drawable's contents are undefined),
		// then the whole texture is copied to the drawable. Nothing damaged: nothing is presented.
		var offscreen = _retained.Acquire(width, height, info => SKSurface.Create(_context, true, info, 0, GRSurfaceOrigin.TopLeft), out var preserved);
		var damage = default(SkiaFrameDamage);
		if (offscreen is not null)
			damage = DrawScene(root, offscreen.Canvas, size, preserved);
		offscreen?.Flush();

		var drawable = offscreen is null || !damage.IsEmpty ? CurrentDrawable : null;
		if (drawable is not null)
		{
			using var target = new GRBackendRenderTarget(width, height, new GRMtlTextureInfo(drawable.Texture));
			using var surface = SKSurface.Create(_context, target, GRSurfaceOrigin.TopLeft, SKColorType.Bgra8888);
			if (surface is not null && offscreen is not null)
				_retained.Present(surface.Canvas);
			else if (surface is not null)
				DrawScene(root, surface.Canvas, size, false);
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
		SkiaFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
	}

	SkiaFrameDamage DrawScene(SkiaRoot root, SKCanvas canvas, CGSize size, bool preserved)
	{
		try
		{
			// The scene starts at the view's corner (the safe area is the scene's to apply, see SkiaSafeArea).
			var insets = _host.ContentInsets;
			var scale = (float)ContentScaleFactor;
			var save = canvas.Save();
			canvas.Translate((float)insets.Left * scale, (float)insets.Top * scale);
			SkiaFrameDamage damage;
			using (SkiaGpuFrame.Enter(_gpuFrame))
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
			SkiaDiagnostics.ReportUnhandled("frame", ex);
			return default;
		}
	}

	/// <summary>Fullscreen: the strips outside the scene black, as around a video, instead of the theme's background.</summary>
	static void PaintStrips(SKCanvas canvas, UIEdgeInsets insets, float scale, CGSize size)
	{
		canvas.ResetMatrix();
		using var paint = new SKPaint { Color = SKColors.Black };
		var width = (float)size.Width;
		var height = (float)size.Height;
		var left = (float)insets.Left * scale;
		var top = (float)insets.Top * scale;
		var right = width - (float)insets.Right * scale;
		var bottom = height - (float)insets.Bottom * scale;
		canvas.DrawRect(SKRect.Create(0, 0, width, top), paint);
		canvas.DrawRect(SKRect.Create(0, bottom, width, height - bottom), paint);
		canvas.DrawRect(SKRect.Create(0, top, left, bottom - top), paint);
		canvas.DrawRect(SKRect.Create(right, top, width - right, bottom - top), paint);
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

	static SkiaPointerDevice PointerDevice(UITouch touch) => touch.Type == UITouchType.Stylus ? SkiaPointerDevice.Pen : SkiaPointerDevice.Touch;

	static SkiaKeyModifiers Modifiers(UIEvent? evt) => evt is null ? SkiaKeyModifiers.None : IosKeys.Modifiers(evt.ModifierFlags);

	static IEnumerable<UITouch> Touches(NSSet touches) => touches.ToArray<UITouch>();

	/// <summary>
	/// Hands one touch to the scene. An exception from app code (a gesture handler) is reported, not thrown back
	/// into UIKit, where it would end the app.
	/// </summary>
	void Safely(UITouch touch, Action<UITouch, SkiaRoot> deliver)
	{
		if (_host.Root is not { } root)
			return;
		try
		{
			deliver(touch, root);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("touch", ex);
		}
	}

	public override void TouchesBegan(NSSet touches, UIEvent? evt)
	{
		foreach (var touch in Touches(touches))
			Safely(touch, (t, root) => root.OnPointerPressed(TouchId(t), _host.ToScene(t.LocationInView(this)), PointerDevice(t), SkiaPointerButtons.Primary, Modifiers(evt)));
	}

	public override void TouchesMoved(NSSet touches, UIEvent? evt)
	{
		foreach (var touch in Touches(touches))
			Safely(touch, (t, root) => root.OnPointerMoved(TouchId(t), _host.ToScene(t.LocationInView(this)), PointerDevice(t), SkiaPointerButtons.Primary, Modifiers(evt)));
	}

	public override void TouchesEnded(NSSet touches, UIEvent? evt)
	{
		var all = Touches(touches).ToList();
		foreach (var touch in all)
			Safely(touch, (t, root) => root.OnPointerReleased(EndTouch(t), _host.ToScene(t.LocationInView(this)), PointerDevice(t), SkiaPointerButtons.Primary, Modifiers(evt)));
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

	/// <summary>True while the key input view (a focused text field) is the first responder.</summary>
	internal bool IsEditingText => _keyInput.IsFirstResponder;

	internal void SetTextInput(SkiaTextInputState? state)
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
			if (wasEditing && _keyInput.IsFirstResponder)
			{
				_keyInput.ResignFirstResponder();
				_host.ViewController.BecomeFirstResponder();
			}
			return;
		}
		var insets = _host.ContentInsets;
		_keyInput.Frame = new CGRect(state.CaretBounds.X + insets.Left, state.CaretBounds.Y + insets.Top, 1, Math.Max(1, state.CaretBounds.Height));
		if (!_keyInput.IsFirstResponder)
			_keyInput.BecomeFirstResponder();
		else if (_keyInput.TraitsChanged)
			_keyInput.ReloadInputViews();
	}
}

/// <summary>
/// The responder the on-screen keyboard types into while a drawn text field is focused (UIKeyInput and its traits):
/// typed text goes to the scene as text input, backspace and return as keys. Hardware keys are offered to the scene
/// first, as on the Mac, and typed by UIKit only when nothing handled them.
/// </summary>
/// <remarks>
/// The protocol and its members are declared explicitly ([Adopts], [Export]): implementing <see cref="IUIKeyInput"/>
/// alone registered them only with the simulator's dynamic registrar. On a device (static registrar) the class didn't
/// conform to UIKeyInput and had no insertText:, deleteBackward or hasText, so the keyboard came up for the traits but
/// the first key press found no responder method and the keyboard went away.
/// </remarks>
[Adopts("UIKeyInput")]
sealed class SkiaKeyInputView : UIView, IUIKeyInput
{
	readonly IosSkiaWindowHost _host;
	SkiaTextInputState? _state;
	(UIKeyboardType, bool, UIReturnKeyType, UITextAutocapitalizationType) _appliedTraits;

	public SkiaKeyInputView(IosSkiaWindowHost host) => _host = host;

	public SkiaTextInputState? State
	{
		get => _state;
		set => _state = value;
	}

	/// <summary>Whether the focused field wants another keyboard than the one showing (reloadInputViews applies it).</summary>
	public bool TraitsChanged => _appliedTraits != (KeyboardType, SecureTextEntry, ReturnKeyType, AutocapitalizationType);

	public override bool CanBecomeFirstResponder => _state is not null;

	public override bool BecomeFirstResponder()
	{
		_appliedTraits = (KeyboardType, SecureTextEntry, ReturnKeyType, AutocapitalizationType);
		return base.BecomeFirstResponder();
	}

	public override void ReloadInputViews()
	{
		_appliedTraits = (KeyboardType, SecureTextEntry, ReturnKeyType, AutocapitalizationType);
		base.ReloadInputViews();
	}

	UIToolbar? _doneBar;

	/// <summary>
	/// The number and phone pads have no return key: a Done bar above them ends editing, as MAUI's iOS Entry does
	/// (MauiDoneAccessoryView).
	/// </summary>
	public override UIView? InputAccessoryView
	{
		get
		{
			if (_state is { IsMultiline: true } || KeyboardType is not (UIKeyboardType.DecimalPad or UIKeyboardType.PhonePad or UIKeyboardType.NumberPad))
				return null;
			if (_doneBar is null)
			{
				_doneBar = new UIToolbar(new CGRect(0, 0, 320, 44));
				_doneBar.SetItems(
				[
					new UIBarButtonItem(UIBarButtonSystemItem.FlexibleSpace),
					new UIBarButtonItem(UIBarButtonSystemItem.Done, (_, _) => InsertText("\n")),
				], false);
				_doneBar.SizeToFit();
			}
			return _doneBar;
		}
	}

	[Export("hasText")]
	public bool HasText => _state is { Text.Length: > 0 };

	// UIResponderStandardEditActions: what the edit menu offers, run as the scene's own shortcuts (the field copies
	// and pastes through the host clipboard, UIPasteboard).

	public override bool CanPerform(Selector action, NSObject? withSender)
	{
		if (_state is not { } state)
			return false;
		return action.Name switch
		{
			"cut:" or "copy:" => state.SelectionLength > 0 && !state.IsPassword,
			"paste:" => UIPasteboard.General.HasStrings,
			"selectAll:" => state.Text.Length > 0 && state.SelectionLength < state.Text.Length,
			_ => false,
		};
	}

	public override void Cut(NSObject? sender) => Shortcut("x");

	public override void Copy(NSObject? sender) => Shortcut("c");

	public override void Paste(NSObject? sender) => Shortcut("v");

	public override void SelectAll(NSObject? sender) => Shortcut("a");

	void Shortcut(string key)
	{
		if (_host.Root is not { } root)
			return;
		root.OnKeyDown(key, SkiaKeyModifiers.Meta);
		root.OnKeyUp(key, SkiaKeyModifiers.Meta);
	}

	/// <summary>Runs before typed text or a backspace is applied (the window hides its edit menu).</summary>
	internal Action? BeforeEdit { get; set; }

	[Export("insertText:")]
	public void InsertText(string text)
	{
		BeforeEdit?.Invoke();
		if (_host.Root is not { } root)
			return;
		if (text == "\n")
		{
			var field = root.FocusedView;
			var multiline = _state is { IsMultiline: true };
			if (!root.OnKeyDown("Enter", SkiaKeyModifiers.None) && multiline)
				root.OnTextInput(text);
			root.OnKeyUp("Enter", SkiaKeyModifiers.None);
			// The Done key of a single-line field ends editing, as on a native iOS Entry: Completed has fired, and the
			// keyboard goes away unless the app moved focus elsewhere from Completed.
			if (!multiline && field is not null && root.FocusedView == field)
				root.Focus(null);
			return;
		}
		root.OnTextInput(text);
	}

	[Export("deleteBackward")]
	public void DeleteBackward()
	{
		BeforeEdit?.Invoke();
		if (_host.Root is not { } root)
			return;
		root.OnKeyDown("Backspace", SkiaKeyModifiers.None);
		root.OnKeyUp("Backspace", SkiaKeyModifiers.None);
	}

	// UITextInputTraits: what keyboard the focused field asks for.

	[Export("keyboardType")]
	public UIKeyboardType KeyboardType
	{
		get
		{
			var keyboard = _state?.Keyboard;
			if (keyboard == Keyboard.Numeric) return UIKeyboardType.DecimalPad;
			if (keyboard == Keyboard.Telephone) return UIKeyboardType.PhonePad;
			if (keyboard == Keyboard.Email) return UIKeyboardType.EmailAddress;
			if (keyboard == Keyboard.Url) return UIKeyboardType.Url;
			return UIKeyboardType.Default;
		}
	}

	[Export("returnKeyType")]
	public UIReturnKeyType ReturnKeyType => _state is { IsMultiline: true } ? UIReturnKeyType.Default : UIReturnKeyType.Done;

	[Export("secureTextEntry")]
	public bool SecureTextEntry => _state?.IsPassword == true;

	// Without UITextInput the keyboard can't see the text around the caret, so its corrections can't be applied:
	// keep them off rather than have them type over the field.
	[Export("autocorrectionType")]
	public UITextAutocorrectionType AutocorrectionType => UITextAutocorrectionType.No;

	[Export("spellCheckingType")]
	public UITextSpellCheckingType SpellCheckingType => UITextSpellCheckingType.No;

	[Export("smartQuotesType")]
	public UITextSmartQuotesType SmartQuotesType => UITextSmartQuotesType.No;

	[Export("smartDashesType")]
	public UITextSmartDashesType SmartDashesType => UITextSmartDashesType.No;

	// As MAUI's iOS Entry: sentences for the default, chat and text keyboards, none for the others.
	[Export("autocapitalizationType")]
	public UITextAutocapitalizationType AutocapitalizationType
		=> _state?.Keyboard is not { } keyboard || keyboard == Keyboard.Default || keyboard == Keyboard.Chat || keyboard == Keyboard.Text
			? UITextAutocapitalizationType.Sentences
			: UITextAutocapitalizationType.None;

	public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
	{
		if (!IosKeys.Down(_host.Root, presses))
			base.PressesBegan(presses, evt);
	}

	public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
	{
		IosKeys.Up(_host.Root, presses);
		base.PressesEnded(presses, evt);
	}
}
