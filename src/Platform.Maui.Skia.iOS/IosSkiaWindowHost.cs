using CoreAnimation;
using CoreGraphics;
using Foundation;
using Metal;
using MetalKit;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using Microsoft.Maui.Platform.Skia.Apple.Media;
using Microsoft.Maui.Platform.Skia.Media;
using SkiaSharp;
using UIKit;

namespace Microsoft.Maui.Platform.Skia.iOS;

/// <summary>
/// One MAUI window on iOS: a UIWindow in a window scene whose root view is a Metal surface Skia draws into. The scene
/// is laid out inside the safe area and above the on-screen keyboard; the strips outside it (status bar, home
/// indicator) show the theme's background.
/// </summary>
public sealed class IosSkiaWindowHost : ISkiaWindowHost, ISkiaNativeViews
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
		_window.MakeKeyAndVisible();
		_controller.BecomeFirstResponder();
		// Essentials (MAUI's own iOS build) presents its pickers and sheets from the current view controller.
		Microsoft.Maui.ApplicationModel.WindowStateManager.Default.Init(() => _window.RootViewController);
	}

	internal SkiaRoot? Root => _root;

	internal UIViewController ViewController => _controller;

	public void Attach(SkiaRoot root) => _root = root;

	/// <summary>The scene's area in the view: the safe area, less what the keyboard covers below it.</summary>
	internal UIEdgeInsets ContentInsets
	{
		get
		{
			var safe = _view.SafeAreaInsets;
			var bottom = (nfloat)Math.Max((double)safe.Bottom, _keyboardOverlap);
			return new UIEdgeInsets(safe.Top, safe.Left, bottom, safe.Right);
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
	}

	internal void OnThemeChanged(UITraitCollection traits) => _application.SetSystemTheme(IosTheme.Current(traits));

	internal void OnSceneActivated()
	{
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
		_keyboardObserver.Dispose();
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
			_host.OnThemeChanged(TraitCollection);
	}
#pragma warning restore CA1422

	void OnSkiaThemeChanged(object? sender, EventArgs e) => SetNeedsStatusBarAppearanceUpdate();

	public override UIStatusBarStyle PreferredStatusBarStyle()
		=> SkiaTheme.Current.Background.Red * 0.299 + SkiaTheme.Current.Background.Green * 0.587 + SkiaTheme.Current.Background.Blue * 0.114 < 128
			? UIStatusBarStyle.LightContent
			: UIStatusBarStyle.DarkContent;

	public override bool CanBecomeFirstResponder => true;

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
	readonly GRContext _context;
	// Lets video and camera frames be wrapped as textures on this view's context while it draws.
	readonly AppleMetalFrame _gpuFrame;
	readonly Dictionary<IntPtr, long> _touchIds = new();
	readonly SkiaKeyInputView _keyInput;
	long _nextTouchId = 1;
	CADisplayLink? _frameLink;

	public SkiaMetalUIView(IosSkiaWindowHost host) : base(CGRect.Empty, MTLDevice.SystemDefault)
	{
		_host = host;
		var device = Device ?? throw new PlatformNotSupportedException("This device has no Metal device.");
		_queue = device.CreateCommandQueue() ?? throw new PlatformNotSupportedException("Metal could not create a command queue.");
		_context = GRContext.CreateMetal(new GRMtlBackendContext { Device = device, Queue = _queue })
			?? throw new PlatformNotSupportedException("Skia could not create a Metal context.");
		_gpuFrame = new AppleMetalFrame(_context, device);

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
	}

	// ── Drawing ─────────────────────────────────────────────────────────────

	/// <summary>
	/// Draws at the next display refresh. Not setNeedsDisplay: a scene that asks for a frame while drawing (animations)
	/// would keep Core Animation's commit busy and starve the main queue (dispatched actions, timers).
	/// </summary>
	internal void ScheduleFrame()
	{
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
		if (_host.Root is not { } root)
			return;
		var size = DrawableSize;
		if (size.Width <= 0 || size.Height <= 0)
			return;
		var drawable = CurrentDrawable;
		if (drawable is null)
			return;

		using var target = new GRBackendRenderTarget((int)size.Width, (int)size.Height, new GRMtlTextureInfo(drawable.Texture));
		using var surface = SKSurface.Create(_context, target, GRSurfaceOrigin.TopLeft, SKColorType.Bgra8888);
		if (surface is null)
			return;
		try
		{
			// The scene starts at the safe area's corner; RenderFrame clears the whole surface first, so the strips
			// around it show the theme's background.
			var insets = _host.ContentInsets;
			var scale = (float)ContentScaleFactor;
			surface.Canvas.Translate((float)insets.Left * scale, (float)insets.Top * scale);
			using (SkiaGpuFrame.Enter(_gpuFrame))
				root.RenderFrame(surface.Canvas);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("frame", ex);
		}
		surface.Flush();
		_context.Flush();

		var commands = _queue.CommandBuffer();
		// Frames sampled this frame are released once this buffer (committed after Skia's) completes.
		_gpuFrame.Commit(commands);
		if (commands is not null)
		{
			commands.PresentDrawable(drawable);
			commands.Commit();
		}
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

	public override void TouchesBegan(NSSet touches, UIEvent? evt)
	{
		foreach (var touch in Touches(touches))
			_host.Root?.OnPointerPressed(TouchId(touch), _host.ToScene(touch.LocationInView(this)), PointerDevice(touch), SkiaPointerButtons.Primary, Modifiers(evt));
	}

	public override void TouchesMoved(NSSet touches, UIEvent? evt)
	{
		foreach (var touch in Touches(touches))
			_host.Root?.OnPointerMoved(TouchId(touch), _host.ToScene(touch.LocationInView(this)), PointerDevice(touch), SkiaPointerButtons.Primary, Modifiers(evt));
	}

	public override void TouchesEnded(NSSet touches, UIEvent? evt)
	{
		foreach (var touch in Touches(touches))
			_host.Root?.OnPointerReleased(EndTouch(touch), _host.ToScene(touch.LocationInView(this)), PointerDevice(touch), SkiaPointerButtons.Primary, Modifiers(evt));
	}

	public override void TouchesCancelled(NSSet touches, UIEvent? evt)
	{
		foreach (var touch in Touches(touches))
			_host.Root?.OnPointerCanceled(EndTouch(touch));
	}

	// ── Text input ──────────────────────────────────────────────────────────

	internal void SetTextInput(SkiaTextInputState? state)
	{
		var wasEditing = _keyInput.State is not null;
		_keyInput.State = state;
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
sealed class SkiaKeyInputView : UIView, IUIKeyInput
{
	readonly IosSkiaWindowHost _host;
	SkiaTextInputState? _state;
	(UIKeyboardType, bool, UIReturnKeyType) _appliedTraits;

	public SkiaKeyInputView(IosSkiaWindowHost host) => _host = host;

	public SkiaTextInputState? State
	{
		get => _state;
		set => _state = value;
	}

	/// <summary>Whether the focused field wants another keyboard than the one showing (reloadInputViews applies it).</summary>
	public bool TraitsChanged => _appliedTraits != (KeyboardType, SecureTextEntry, ReturnKeyType);

	public override bool CanBecomeFirstResponder => _state is not null;

	public override bool BecomeFirstResponder()
	{
		_appliedTraits = (KeyboardType, SecureTextEntry, ReturnKeyType);
		return base.BecomeFirstResponder();
	}

	public override void ReloadInputViews()
	{
		_appliedTraits = (KeyboardType, SecureTextEntry, ReturnKeyType);
		base.ReloadInputViews();
	}

	public bool HasText => _state is { Text.Length: > 0 };

	public void InsertText(string text)
	{
		if (_host.Root is not { } root)
			return;
		if (text == "\n")
		{
			if (!root.OnKeyDown("Enter", SkiaKeyModifiers.None) && _state is { IsMultiline: true })
				root.OnTextInput(text);
			root.OnKeyUp("Enter", SkiaKeyModifiers.None);
			return;
		}
		root.OnTextInput(text);
	}

	public void DeleteBackward()
	{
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

	[Export("autocapitalizationType")]
	public UITextAutocapitalizationType AutocapitalizationType
		=> _state?.Keyboard == Keyboard.Chat || _state?.Keyboard == Keyboard.Text ? UITextAutocapitalizationType.Sentences : UITextAutocapitalizationType.None;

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
