using Android.Content;
using Android.Graphics;
using Android.Opengl;
using Android.OS;
using Android.Runtime;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Java.Lang;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn.Android;
using Microsoft.Maui.Platform.Skia.Media;
using SkiaSharp;
using Exception = System.Exception;
using Math = System.Math;
using Point = Microsoft.Maui.Graphics.Point;
using Rect = Microsoft.Maui.Graphics.Rect;
using Size = Microsoft.Maui.Graphics.Size;
using View = Android.Views.View;
using ClipboardManager = Android.Content.ClipboardManager;

namespace Microsoft.Maui.Platform.Skia.Android;

/// <summary>
/// One MAUI window on Android: the activity's content is a SurfaceView Skia draws into with OpenGL ES (Ganesh GL), on
/// the UI thread, a frame at a time when the scene asks. The app draws edge to edge: the scene covers the surface above
/// the on-screen keyboard, and the system bars and display cutout are <see cref="SafeAreaInsets"/>, kept clear by pages
/// and layouts as their SafeAreaEdges ask.
/// </summary>
public sealed class AndroidSkiaWindowHost : ISkiaWindowHost, ISkiaNativeViews
{
	readonly AndroidSkiaApplication _application;
	SkiaActivity _activity;
	FrameLayout _container = null!;
	SkiaSurfaceView _view = null!;
	FrameLayout _overlay = null!;
	SkiaRoot? _root;
	(int Left, int Top, int Right, int Bottom) _insets;

	internal AndroidSkiaWindowHost(AndroidSkiaApplication application, SkiaActivity activity)
	{
		_application = application;
		_activity = activity;
		BuildViews(activity);
		Clipboard = new AndroidClipboard(activity);
		// The app can force a theme (Application.UserAppTheme) after the window is up: the bar icons follow it.
		SkiaTheme.Changed += OnSkiaThemeChanged;
	}

	void OnSkiaThemeChanged(object? sender, EventArgs e) => OnThemeApplied();

	void BuildViews(SkiaActivity activity)
	{
		activity.Host = this;
		_view = new SkiaSurfaceView(activity, this);
		_overlay = new FrameLayout(activity);
		_container = new FrameLayout(activity);
		_container.AddView(_view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
		_container.AddView(_overlay, new FrameLayout.LayoutParams(0, 0));
		_container.SetOnApplyWindowInsetsListener(new InsetsListener(this));
		activity.SetContentView(_container);
		// Edge to edge (Android 15 enforces it, earlier versions opt in): the host places the scene inside the insets itself.
		if (OperatingSystem.IsAndroidVersionAtLeast(30) && !OperatingSystem.IsAndroidVersionAtLeast(35))
		{
#pragma warning disable CA1422 // Obsolete from Android 15, where edge to edge is the only mode.
			activity.Window?.SetDecorFitsSystemWindows(false);
			// The bars show the scene under them, as from Android 15 on (a vendor theme can give them a solid color).
			activity.Window?.SetStatusBarColor(global::Android.Graphics.Color.Transparent);
			activity.Window?.SetNavigationBarColor(global::Android.Graphics.Color.Transparent);
#pragma warning restore CA1422
			if (activity.Window is { } window)
				window.NavigationBarContrastEnforced = false;
		}
		_statusBarColor = MauiStatusBarColor(activity);
		if (_root is { } root)
			root.StatusBarColor = _statusBarColor;
		UpdateSystemBarAppearance();
		// A theme's windowLightStatusBar is applied again when the decor view attaches: set the appearance once more after.
		_container.Post(UpdateSystemBarAppearance);
	}

	/// <summary>Names the window, so its activity can find it again when Android recreates the activity.</summary>
	internal string WindowId { get; } = Guid.NewGuid().ToString("N");

	/// <summary>Android destroyed the window's activity without finishing it: the next activity takes the window.</summary>
	internal bool IsDetached { get; private set; }

	/// <summary>Android recreated the activity: the window's views move into it.</summary>
	internal void MoveTo(SkiaActivity activity)
	{
		_activity = activity;
		IsDetached = false;
		BuildViews(activity);
		_root?.OnHostResized();
	}

	internal SkiaRoot? Root => _root;

	Action? _frameSwapped;

	/// <summary>Runs <paramref name="action"/> once, after the next frame reaches the window surface.</summary>
	internal void AfterNextFrame(Action action) => _frameSwapped += action;

	internal void OnFrameSwapped()
	{
		var actions = _frameSwapped;
		_frameSwapped = null;
		actions?.Invoke();
	}

	internal SkiaActivity Activity => _activity;

	public void Attach(SkiaRoot root)
	{
		_root = root;
		root.StatusBarColor = _statusBarColor;
	}

	double Density => _activity.Resources?.DisplayMetrics?.Density ?? 1;

	public Size Size
	{
		get
		{
			var density = Density;
			var width = _view.Width - _insets.Left - _insets.Right;
			var height = _view.Height - _insets.Top - _insets.Bottom;
			return new Size(Math.Max(0, width) / density, Math.Max(0, height) / density);
		}
	}

	public double Scale => Density;

	/// <summary>Where the scene starts in the surface, in pixels.</summary>
	internal (int Left, int Top) Origin => (_insets.Left, _insets.Top);

	public void RequestFrame() => _view.RequestRender();

	public void SetCursor(SkiaCursor cursor)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(24))
		{
			var type = cursor switch
			{
				SkiaCursor.Hand => PointerIconType.Hand,
				SkiaCursor.IBeam => PointerIconType.Text,
				SkiaCursor.Move => PointerIconType.Grab,
				SkiaCursor.ResizeHorizontal => PointerIconType.HorizontalDoubleArrow,
				SkiaCursor.ResizeVertical => PointerIconType.VerticalDoubleArrow,
				SkiaCursor.NotAllowed => PointerIconType.NoDrop,
				_ => PointerIconType.Arrow,
			};
			_view.PointerIcon = PointerIcon.GetSystemIcon(_activity, type);
		}
	}

	/// <summary>The activity's title, and its task's label in recents (each window is a task of its own).</summary>
	public void SetTitle(string? title)
	{
		_activity.Title = title;
		if (OperatingSystem.IsAndroidVersionAtLeast(33) && !string.IsNullOrEmpty(title))
			_activity.SetTaskDescription(new global::Android.App.ActivityManager.TaskDescription.Builder().SetLabel(title).Build());
	}

	public void UpdateTextInput(SkiaTextInputState? state) => _view.SetTextInput(state);

	public ISkiaClipboard Clipboard { get; }

	public void Close() => _activity.Finish();

	public ISkiaWebView? CreateWebView() => new AndroidWebView(_overlay, this);

	public ISkiaHybridWebView? CreateHybridWebView() => new AndroidHybridWebView(_overlay, this);

	/// <summary>Scene units to pixels.</summary>
	internal int ToPixels(double units) => (int)Math.Round(units * Density);

	/// <summary>Where a point on the surface (pixels) is in the scene (units).</summary>
	internal Point ToScene(float x, float y)
	{
		var density = Density;
		return new Point((x - _insets.Left) / density, (y - _insets.Top) / density);
	}

	/// <summary>
	/// The system bars and display cutout in the scene, in units: pages and layouts keep clear of them as their
	/// SafeAreaEdges ask (the bottom one is gone while the keyboard covers it).
	/// </summary>
	public Thickness SafeAreaInsets
	{
		get
		{
			var density = Density;
			return new Thickness(_safeArea.Left / density, _safeArea.Top / density, _safeArea.Right / density, _safeArea.Bottom / density);
		}
	}

	// The system bars and cutout, in pixels (SafeAreaInsets); _insets is only what the keyboard takes off the scene.
	(int Left, int Top, int Right, int Bottom) _safeArea;

	void OnInsetsChanged(WindowInsets insets)
	{
		(int, int, int, int) bars;
		var ime = 0;
		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			var system = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
			bars = (system.Left, system.Top, system.Right, system.Bottom);
			ime = insets.GetInsets(WindowInsets.Type.Ime()).Bottom;
		}
		else
		{
#pragma warning disable CA1422, CS0618
			bars = (insets.SystemWindowInsetLeft, insets.SystemWindowInsetTop, insets.SystemWindowInsetRight, insets.SystemWindowInsetBottom);
#pragma warning restore CA1422, CS0618
		}
		// The scene covers the whole surface above the keyboard; the bars are the scene's to keep clear of (SkiaSafeArea).
		var keyboard = ime > bars.Item4 ? ime : 0;
		(int, int, int, int) value = (0, 0, 0, keyboard);
		(int, int, int, int) safeArea = (bars.Item1, bars.Item2, bars.Item3, Math.Max(0, bars.Item4 - keyboard));
		if (value == _insets && safeArea == _safeArea)
			return;
		var keyboardGrew = value.Item4 > _insets.Bottom;
		_insets = value;
		_safeArea = safeArea;
		OnLayoutChanged();
		// The window got smaller (the keyboard came up): keep the field being edited above it.
		if (keyboardGrew)
			_root?.RevealTextInput();
	}

	internal void OnLayoutChanged()
	{
		var size = Size;
		_overlay.LayoutParameters = new FrameLayout.LayoutParams(ToPixels(size.Width), ToPixels(size.Height)) { LeftMargin = _insets.Left, TopMargin = _insets.Top };
		_root?.OnHostResized();
		_root?.InvalidateVisual();
	}

	internal void OnConfigurationChanged()
	{
		UpdateSystemBarAppearance();
		OnLayoutChanged();
	}

	/// <summary>Dark status and navigation bar icons over a light theme, light ones over a dark theme.</summary>
	void UpdateSystemBarAppearance()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(30) || _activity.Window?.InsetsController is not { } controller)
			return;
		var background = SkiaTheme.Current.Background;
		var status = IsLight(_statusBarColor ?? background) ? (int)WindowInsetsControllerAppearance.LightStatusBars : 0;
		var navigation = IsLight(background) ? (int)WindowInsetsControllerAppearance.LightNavigationBars : 0;
		const int lightBars = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
		controller.SetSystemBarsAppearance(status | navigation, lightBars);
	}

	static bool IsLight(SKColor color) => color.Red * 0.299 + color.Green * 0.587 + color.Blue * 0.114 >= 128;

	SKColor? _statusBarColor;

	/// <summary>
	/// A native MAUI app (edge to edge) draws its theme's colorPrimary under the status bar: the AppBarLayout above a page
	/// with a navigation bar has <c>?attr/colorPrimary</c> as its background (MauiAppBarLayout) and is padded by the status
	/// bar's height (MauiWindowInsetListener). Maui.MainTheme and Maui.SplashTheme set it, and an app's
	/// Platforms/Android/Resources/values/colors.xml overrides it. An activity on a MAUI theme gets the same strip, drawn
	/// by the navigation bar (<see cref="SkiaRoot.StatusBarColor"/>), so a flyout's scrim covers it as in the native app;
	/// any other theme leaves the bar showing the scene under it.
	/// </summary>
	static SKColor? MauiStatusBarColor(SkiaActivity activity)
	{
		using var value = new global::Android.Util.TypedValue();
		var theme = activity.Theme;
		// MAUI's attribute is in the app's resources (maui.aar), not the portable MAUI this host compiles against: by name.
		var optOut = activity.Resources?.GetIdentifier("maui_edgetoedge_optout", "attr", activity.PackageName) ?? 0;
		if (theme is null || optOut == 0 || !theme.ResolveAttribute(optOut, value, true))
			return null;
		using var color = new global::Android.Util.TypedValue();
		var resolved = theme.ResolveAttribute(Resource.Attribute.colorPrimary, color, true);
		var isColor = color.Type >= global::Android.Util.DataType.FirstColorInt && color.Type <= global::Android.Util.DataType.LastColorInt;
		return resolved && isColor ? new SKColor((uint)color.Data) : null;
	}

	internal void OnThemeApplied()
	{
		UpdateSystemBarAppearance();
		if (_themeWindowBackground)
			UseThemeWindowBackground();
	}

	bool _themeWindowBackground;

	/// <summary>
	/// The window's background follows the app theme from now on (after a splash screen, whose drawable is the splash
	/// theme's window background).
	/// </summary>
	internal void UseThemeWindowBackground()
	{
		_themeWindowBackground = true;
		var background = SkiaTheme.Current.Background;
		var color = global::Android.Graphics.Color.Argb(background.Alpha, background.Red, background.Green, background.Blue);
		_activity.Window?.SetBackgroundDrawable(new global::Android.Graphics.Drawables.ColorDrawable(color));
	}

	internal void OnActivityResumed()
	{
		if (_root is { } root)
			_application.OnWindowActivated(root);
		RequestFrame();
	}

	internal void OnActivityPaused()
	{
		if (_root is { } root)
			_application.OnWindowDeactivated(root);
	}

	internal void OnActivityStarted()
	{
		if (_root is { } root)
			_application.OnWindowResumed(root);
	}

	internal void OnActivityStopped()
	{
		if (_root is { } root)
			_application.OnWindowStopped(root);
	}

	internal void OnActivityDestroyed(SkiaActivity activity, bool finishing)
	{
		if (activity != _activity)
			return;
		_view.ReleaseGl();
		IsDetached = !finishing;
		if (finishing && _root is { } root)
		{
			SkiaTheme.Changed -= OnSkiaThemeChanged;
			_application.OnWindowClosed(root);
		}
	}

	/// <summary>The back button or gesture: MAUI's window gets it first (pops a page, closes a flyout).</summary>
	internal bool OnBackPressed()
	{
		if (_root is null)
			return false;
		if (_root.OnKeyDown("Escape", SkiaKeyModifiers.None))
		{
			_root.OnKeyUp("Escape", SkiaKeyModifiers.None);
			return true;
		}
		return _root.VirtualWindow?.BackButtonClicked() == true;
	}

	sealed class InsetsListener(AndroidSkiaWindowHost host) : Java.Lang.Object, View.IOnApplyWindowInsetsListener
	{
		public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
		{
			host.OnInsetsChanged(insets);
			return insets;
		}
	}
}

sealed class AndroidClipboard(Context context) : ISkiaClipboard
{
	ClipboardManager? Manager => context.GetSystemService(Context.ClipboardService) as ClipboardManager;

	public Task<string?> GetTextAsync()
	{
		var clip = Manager?.PrimaryClip;
		var text = clip is { ItemCount: > 0 } ? clip.GetItemAt(0)?.CoerceToText(context) : null;
		return Task.FromResult(text);
	}

	public Task SetTextAsync(string? text)
	{
		Manager?.PrimaryClip = ClipData.NewPlainText("text", text ?? string.Empty);
		return Task.CompletedTask;
	}
}

/// <summary>
/// The surface a window's scene is drawn into: an EGL window surface Skia's Ganesh GL backend renders to, on the UI
/// thread (where MAUI and the scene live), one frame per vsync while the scene asks for frames. Touches enter the scene
/// here (each pointer its own id, so pinches work), and so does the on-screen keyboard, through an InputConnection.
/// </summary>
sealed class SkiaSurfaceView : SurfaceView, ISurfaceHolderCallback, Choreographer.IFrameCallback, ISkiaGpuFrame
{
	const int GlRgba8 = 0x8058;
	const int GlTexture2D = 0x0DE1;
	const int GlTextureExternalOes = 0x8D65;
	readonly AndroidSkiaWindowHost _host;
	EGLDisplay? _display;
	EGLConfig? _config;
	EGLContext? _context;
	EGLSurface? _surface;
	GRContext? _gr;
	// The last frame, kept for partial repaints (an EGL window surface's back buffer has undefined contents).
	readonly SkiaRetainedSurface _retained = new();
	bool _frameScheduled;
	int _stencilBits;

	public SkiaSurfaceView(Context context, AndroidSkiaWindowHost host) : base(context)
	{
		_host = host;
		Holder?.AddCallback(this);
		Focusable = true;
		FocusableInTouchMode = true;
		ImportantForAccessibility = ImportantForAccessibility.Yes;
		_accessibility = new SkiaAccessibilityProvider(this, host);
	}

	// ── Accessibility (TalkBack) ────────────────────────────────────────────

	readonly SkiaAccessibilityProvider _accessibility;

	public override global::Android.Views.Accessibility.AccessibilityNodeProvider? AccessibilityNodeProvider => _accessibility;

	/// <summary>The host node: the view's own description, which the provider fills with the scene's nodes.</summary>
	internal void InitializeHostNodeInfo(global::Android.Views.Accessibility.AccessibilityNodeInfo info) => base.OnInitializeAccessibilityNodeInfo(info);

	internal bool PerformHostAction(global::Android.Views.Accessibility.Action action, Bundle? arguments) => base.PerformAccessibilityAction(action, arguments);

	// Touch exploration arrives as hover events: TalkBack moves to the node under the finger.
	protected override bool DispatchHoverEvent(MotionEvent? e)
		=> e is not null && _accessibility.OnHover(e) || base.DispatchHoverEvent(e);

	// ── EGL and drawing ─────────────────────────────────────────────────────

	void EnsureContext()
	{
		if (_context is not null)
			return;
		_display = EGL14.EglGetDisplay(EGL14.EglDefaultDisplay);
		var version = new int[2];
		if (_display is null || !EGL14.EglInitialize(_display, version, 0, version, 1))
			throw new PlatformNotSupportedException("EGL could not be initialized.");

		const int EglOpenGlEs3Bit = 0x40;
		int[] attributes =
		[
			EGL14.EglRenderableType, EglOpenGlEs3Bit | EGL14.EglOpenglEs2Bit,
			EGL14.EglRedSize, 8, EGL14.EglGreenSize, 8, EGL14.EglBlueSize, 8, EGL14.EglAlphaSize, 8,
			EGL14.EglStencilSize, 8,
			EGL14.EglSurfaceType, EGL14.EglWindowBit,
			EGL14.EglNone,
		];
		var configs = new EGLConfig[1];
		var count = new int[1];
		if (!EGL14.EglChooseConfig(_display, attributes, 0, configs, 0, 1, count, 0) || count[0] == 0)
			throw new PlatformNotSupportedException("No EGL configuration for an RGBA8888 window surface.");
		_config = configs[0];
		var stencil = new int[1];
		EGL14.EglGetConfigAttrib(_display, _config, EGL14.EglStencilSize, stencil, 0);
		_stencilBits = stencil[0];

		_context = EGL14.EglCreateContext(_display, _config, EGL14.EglNoContext, [EGL14.EglContextClientVersion, 3, EGL14.EglNone], 0);
		if (_context is null || _context == EGL14.EglNoContext)
			_context = EGL14.EglCreateContext(_display, _config, EGL14.EglNoContext, [EGL14.EglContextClientVersion, 2, EGL14.EglNone], 0);
		if (_context is null || _context == EGL14.EglNoContext)
			throw new PlatformNotSupportedException("OpenGL ES could not create a context.");
	}

	public void SurfaceCreated(ISurfaceHolder holder)
	{
		try
		{
			EnsureContext();
			_surface = EGL14.EglCreateWindowSurface(_display, _config, holder.Surface, [EGL14.EglNone], 0);
			RequestRender();
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("creating the GL surface", ex);
		}
	}

	public void SurfaceChanged(ISurfaceHolder holder, [GeneratedEnum] Format format, int width, int height)
	{
		_host.OnLayoutChanged();
		// Draw now: the system shows the surface once this returns, and an undrawn frame would flash.
		DrawFrame();
	}

	public void SurfaceDestroyed(ISurfaceHolder holder)
	{
		if (_surface is not null && _display is not null)
		{
			EGL14.EglMakeCurrent(_display, EGL14.EglNoSurface, EGL14.EglNoSurface, EGL14.EglNoContext);
			EGL14.EglDestroySurface(_display, _surface);
		}
		_surface = null;
		// A new window surface starts undrawn: the next frame is whole.
		_retained.Invalidate();
	}

	// ── Video frames (ISkiaGpuFrame) ────────────────────────────────────────

	/// <summary>Changes whenever the GL context is replaced: textures made on the old one are gone.</summary>
	internal int ContextGeneration { get; private set; }

	public SkiaExternalTextureKind TextureKind => SkiaExternalTextureKind.Gl;

	/// <summary>Wraps a GL_TEXTURE_2D or (decoders, cameras) GL_TEXTURE_EXTERNAL_OES texture of this context.</summary>
	public SKImage? Wrap(in SkiaExternalTexture texture)
	{
		if (_gr is null || texture.Handle == 0 || texture.Width <= 0 || texture.Height <= 0)
			return null;
		var target = texture.Kind switch
		{
			SkiaExternalTextureKind.Gl => GlTexture2D,
			SkiaExternalTextureKind.GlExternal => GlTextureExternalOes,
			_ => 0,
		};
		if (target == 0)
			return null;
		using var backendTexture = new GRBackendTexture(texture.Width, texture.Height, false, new GRGlTextureInfo((uint)target, (uint)texture.Handle, GlRgba8));
		return SKImage.FromTexture(_gr, backendTexture, texture.Origin, texture.ColorType, SKAlphaType.Premul);
	}

	readonly List<(int Texture, int Generation)> _texturesToDelete = new();

	/// <summary>Deletes a texture of this view's context at its next draw (when the context is current), unless the context is gone by then.</summary>
	internal void DeleteTextureLater(int texture, int generation)
	{
		_texturesToDelete.Add((texture, generation));
		RequestRender();
	}

	void DeletePendingTextures()
	{
		if (_texturesToDelete.Count == 0)
			return;
		var names = _texturesToDelete.Where(t => t.Generation == ContextGeneration).Select(t => t.Texture).ToArray();
		_texturesToDelete.Clear();
		if (names.Length == 0)
			return;
		GLES20.GlDeleteTextures(names.Length, names, 0);
		_gr?.ResetContext();
	}

	/// <summary>GL commands ran outside Skia (a SurfaceTexture latched a frame): Skia must not trust its cached GL state.</summary>
	internal void ResetSkiaGlState() => _gr?.ResetContext();

	// GL submits in order: what this frame sampled can be released once its commands are queued.
	public void OnCompleted(Action release) => release();

	internal void ReleaseGl()
	{
		ContextGeneration++;
		// The offscreen frame lives on the context going away.
		_retained.Dispose();
		_gr?.AbandonContext(true);
		_gr?.Dispose();
		_gr = null;
		if (_display is null)
			return;
		EGL14.EglMakeCurrent(_display, EGL14.EglNoSurface, EGL14.EglNoSurface, EGL14.EglNoContext);
		if (_surface is not null)
			EGL14.EglDestroySurface(_display, _surface);
		if (_context is not null)
			EGL14.EglDestroyContext(_display, _context);
		_surface = null;
		_context = null;
	}

	internal void RequestRender()
	{
		if (_frameScheduled)
			return;
		_frameScheduled = true;
		Choreographer.Instance?.PostFrameCallback(this);
	}

	public void DoFrame(long frameTimeNanos)
	{
		_frameScheduled = false;
		DrawFrame();
	}

	void DrawFrame()
	{
		if (_host.Root is not { } root || _surface is null || _display is null || Width <= 0 || Height <= 0)
			return;
		if (!EGL14.EglMakeCurrent(_display, _surface, _surface, _context))
			return;
		_gr ??= GRContext.CreateGl(GRGlInterface.Create());
		if (_gr is null)
			return;
		DeletePendingTextures();

		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		var gr = _gr;
		// The scene repaints its damage into a texture that keeps the last frame, then the whole texture is drawn into
		// the window surface. Nothing damaged: no swap.
		var offscreen = _retained.Acquire(Width, Height, info => SKSurface.Create(gr, true, info, 0, GRSurfaceOrigin.BottomLeft), out var preserved);
		var damage = default(SkiaFrameDamage);
		if (offscreen is not null)
			damage = DrawScene(root, offscreen.Canvas, preserved);
		if (offscreen is not null && damage.IsEmpty)
		{
			offscreen.Flush();
			_gr.Flush();
			_accessibility.OnFrame();
			return;
		}

		using var target = new GRBackendRenderTarget(Width, Height, 0, _stencilBits, new GRGlFramebufferInfo(0, GlRgba8));
		using var surface = SKSurface.Create(_gr, target, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888);
		if (surface is null)
			return;
		if (offscreen is not null)
			_retained.Present(surface.Canvas);
		else
			DrawScene(root, surface.Canvas, false);
		surface.Flush();
		_gr.Flush();
		var presenting = System.Diagnostics.Stopwatch.GetTimestamp();
		EGL14.EglSwapBuffers(_display, _surface);
		SkiaFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
			System.Diagnostics.Stopwatch.GetElapsedTime(presenting).TotalMilliseconds);
		_accessibility.OnFrame();
		_host.OnFrameSwapped();
	}

	SkiaFrameDamage DrawScene(SkiaRoot root, SKCanvas canvas, bool preserved)
	{
		try
		{
			// The scene starts at the surface's corner (the system bars are the scene's to keep clear of, see SkiaSafeArea).
			var (left, top) = _host.Origin;
			var save = canvas.Save();
			canvas.Translate(left, top);
			// Video and camera nodes wrap their textures on this frame (ISkiaGpuFrame).
			SkiaFrameDamage damage;
			using (SkiaGpuFrame.Enter(this))
				damage = root.RenderFrameRetained(canvas, preserved);
			canvas.RestoreToCount(save);
			return damage;
		}
		catch (Exception ex)
		{
			_retained.Invalidate();
			SkiaDiagnostics.ReportUnhandled("frame", ex);
			return default;
		}
	}

	// ── Touch and mouse ─────────────────────────────────────────────────────

	static SkiaPointerDevice Device(MotionEvent e, int index) => e.GetToolType(index) switch
	{
		MotionEventToolType.Mouse => SkiaPointerDevice.Mouse,
		MotionEventToolType.Stylus or MotionEventToolType.Eraser => SkiaPointerDevice.Pen,
		_ => SkiaPointerDevice.Touch,
	};

	static SkiaKeyModifiers Modifiers(MetaKeyStates meta)
	{
		var m = SkiaKeyModifiers.None;
		if (meta.HasFlag(MetaKeyStates.ShiftOn)) m |= SkiaKeyModifiers.Shift;
		if (meta.HasFlag(MetaKeyStates.CtrlOn)) m |= SkiaKeyModifiers.Control;
		if (meta.HasFlag(MetaKeyStates.AltOn)) m |= SkiaKeyModifiers.Alt;
		if (meta.HasFlag(MetaKeyStates.MetaOn)) m |= SkiaKeyModifiers.Meta;
		return m;
	}

	static SkiaPointerButtons Button(MotionEvent e) => e.ActionButton switch
	{
		MotionEventButtonState.Secondary => SkiaPointerButtons.Secondary,
		MotionEventButtonState.Tertiary => SkiaPointerButtons.Middle,
		_ => SkiaPointerButtons.Primary,
	};

	// Android reuses pointer ids from 0 in every gesture; the scene's ids start at 1 (0 is the hover/wheel pointer).
	static long PointerId(MotionEvent e, int index) => e.GetPointerId(index) + 1;

	// ── Drags from other apps ───────────────────────────────────────────────
	// Files and text dragged in from another app (split screen, freeform windows on desktop mode, ChromeOS, Samsung DeX):
	// DragOver / DragLeave / Drop go to the DropGestureRecognizer of the view under the drag (SkiaExternalDrag). A drag
	// inside the app never comes here: the scene runs it from touch input.

	SkiaExternalDrag? _externalDrag;

	public override bool OnDragEvent(DragEvent? e)
	{
		if (e is null || _host.Root is not { } root)
			return false;
		// An exception from app code (a drop handler) is reported, not thrown back into Android, where it ends the app.
		try
		{
			return OnExternalDrag(e, root);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("drag and drop", ex);
			return false;
		}
	}

	bool OnExternalDrag(DragEvent e, SkiaRoot root)
	{
		switch (e.Action)
		{
			case DragAction.Started:
				_externalDrag = null;
				return AndroidExternalDrop.Carries(e.ClipDescription);
			case DragAction.Entered:
			case DragAction.Location:
				_externalDrag ??= new SkiaExternalDrag(root);
				_externalDrag.Over(_host.ToScene(e.GetX(), e.GetY()));
				return true;
			case DragAction.Drop:
				var drag = _externalDrag ?? new SkiaExternalDrag(root);
				_externalDrag = null;
				var point = _host.ToScene(e.GetX(), e.GetY());
				// Whether the view there takes it is the drop's answer to the system (and the source app), so it's asked
				// now; only then is the permission to read the files asked for.
				if (drag.Over(point) == Microsoft.Maui.Controls.DataPackageOperation.None)
				{
					drag.Leave();
					return false;
				}
				var (text, files) = AndroidExternalDrop.Read(_host.Activity, e, static (name, type, size, open) => new SkiaDroppedFile(name, type, size, null, open));
				Drop(drag, point, text, files);
				return true;
			case DragAction.Exited:
			case DragAction.Ended:
				_externalDrag?.Leave();
				_externalDrag = null;
				return true;
			default:
				return false;
		}
	}

	static async void Drop(SkiaExternalDrag drag, Point point, string? text, List<SkiaDroppedFile> files)
	{
		try
		{
			await drag.Drop(point, text, files);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("drop", ex);
		}
	}

	public override bool OnTouchEvent(MotionEvent? e)
	{
		if (e is null || _host.Root is not { } root)
			return false;
		// An exception from app code (a gesture handler) is reported, not thrown back into Android, where it ends the app.
		try
		{
			DeliverTouch(e, root);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("touch", ex);
		}
		return true;
	}

	void DeliverTouch(MotionEvent e, SkiaRoot root)
	{
		var modifiers = Modifiers(e.MetaState);
		switch (e.ActionMasked)
		{
			case MotionEventActions.Down:
			case MotionEventActions.PointerDown:
			{
				var index = e.ActionIndex;
				if (!HasFocus)
					RequestFocus();
				root.OnPointerPressed(PointerId(e, index), _host.ToScene(e.GetX(index), e.GetY(index)), Device(e, index), Button(e), modifiers);
				break;
			}
			case MotionEventActions.Move:
				for (var i = 0; i < e.PointerCount; i++)
					root.OnPointerMoved(PointerId(e, i), _host.ToScene(e.GetX(i), e.GetY(i)), Device(e, i), SkiaPointerButtons.Primary, modifiers);
				break;
			case MotionEventActions.Up:
			case MotionEventActions.PointerUp:
			{
				var index = e.ActionIndex;
				root.OnPointerReleased(PointerId(e, index), _host.ToScene(e.GetX(index), e.GetY(index)), Device(e, index), Button(e), modifiers);
				break;
			}
			case MotionEventActions.Cancel:
				for (var i = 0; i < e.PointerCount; i++)
					root.OnPointerCanceled(PointerId(e, i));
				break;
		}
	}

	public override bool OnGenericMotionEvent(MotionEvent? e)
	{
		if (e is null || _host.Root is not { } root)
			return base.OnGenericMotionEvent(e);
		switch (e.ActionMasked)
		{
			// A mouse (or a hovering stylus) over the view: hover enters with its first position.
			case MotionEventActions.HoverEnter:
			case MotionEventActions.HoverMove:
				root.OnPointerMoved(0, _host.ToScene(e.GetX(), e.GetY()), SkiaPointerDevice.Mouse, SkiaPointerButtons.None, Modifiers(e.MetaState));
				return true;
			case MotionEventActions.HoverExit:
				root.OnPointerExitedWindow();
				return true;
			case MotionEventActions.Scroll:
				// Axis values are in "lines": one is a mouse wheel notch.
				var delta = new Vector2(-e.GetAxisValue(Axis.Hscroll) * 48, -e.GetAxisValue(Axis.Vscroll) * 48);
				root.OnPointerWheel(_host.ToScene(e.GetX(), e.GetY()), delta, Modifiers(e.MetaState));
				return true;
		}
		return base.OnGenericMotionEvent(e);
	}

	// ── Keys ────────────────────────────────────────────────────────────────

	internal static string KeyName(Keycode code, KeyEvent e) => code switch
	{
		Keycode.Enter or Keycode.NumpadEnter => "Enter",
		Keycode.Tab => "Tab",
		Keycode.Space => " ",
		Keycode.Del => "Backspace",
		Keycode.ForwardDel => "Delete",
		Keycode.Escape => "Escape",
		Keycode.MoveHome => "Home",
		Keycode.MoveEnd => "End",
		Keycode.PageUp => "PageUp",
		Keycode.PageDown => "PageDown",
		Keycode.DpadLeft => "ArrowLeft",
		Keycode.DpadRight => "ArrowRight",
		Keycode.DpadUp => "ArrowUp",
		Keycode.DpadDown => "ArrowDown",
		Keycode.F1 => "F1",
		Keycode.F2 => "F2",
		Keycode.F3 => "F3",
		Keycode.F4 => "F4",
		Keycode.F5 => "F5",
		_ => e.GetUnicodeChar(e.MetaState & ~(MetaKeyStates.CtrlMask | MetaKeyStates.MetaMask | MetaKeyStates.AltMask)) is var c and > 0 ? char.ConvertFromUtf32(c) : "",
	};

	internal bool DispatchKeyDown(Keycode keyCode, KeyEvent e)
	{
		if (_host.Root is not { } root)
			return false;
		var name = KeyName(keyCode, e);
		if (name.Length == 0)
			return false;
		var modifiers = Modifiers(e.MetaState);
		if (root.OnKeyDown(name, modifiers, e.RepeatCount > 0))
			return true;
		// Not a shortcut: a printable key types into the focused field.
		var typed = e.GetUnicodeChar(e.MetaState);
		if (typed > 0 && !modifiers.HasFlag(SkiaKeyModifiers.Control) && !modifiers.HasFlag(SkiaKeyModifiers.Meta) && root.IsTextInputFocused)
		{
			root.OnTextInput(char.ConvertFromUtf32(typed));
			return true;
		}
		return false;
	}

	internal bool DispatchKeyUp(Keycode keyCode, KeyEvent e)
	{
		if (_host.Root is not { } root)
			return false;
		var name = KeyName(keyCode, e);
		return name.Length > 0 && root.OnKeyUp(name, Modifiers(e.MetaState));
	}

	public override bool OnKeyDown([GeneratedEnum] Keycode keyCode, KeyEvent? e)
		=> keyCode != Keycode.Back && e is not null && DispatchKeyDown(keyCode, e) || base.OnKeyDown(keyCode, e);

	public override bool OnKeyUp([GeneratedEnum] Keycode keyCode, KeyEvent? e)
		=> keyCode != Keycode.Back && e is not null && DispatchKeyUp(keyCode, e) || base.OnKeyUp(keyCode, e);

	// ── The on-screen keyboard ──────────────────────────────────────────────

	SkiaTextInputState? _textInput;
	(Keyboard?, bool, bool) _inputKind;

	internal SkiaTextInputState? TextInput => _textInput;

	InputMethodManager? Ime => Context?.GetSystemService(Context.InputMethodService) as InputMethodManager;

	internal void SetTextInput(SkiaTextInputState? state)
	{
		var previous = _textInput;
		_textInput = state;
		if (state is null)
		{
			if (previous is not null)
				Ime?.HideSoftInputFromWindow(WindowToken, HideSoftInputFlags.None);
			return;
		}
		var kind = (state.Keyboard, state.IsMultiline, state.IsPassword);
		if (previous is null || kind != _inputKind)
		{
			_inputKind = kind;
			if (!HasFocus)
				RequestFocus();
			Ime?.RestartInput(this);
			Ime?.ShowSoftInput(this, ShowFlags.Implicit);
		}
	}

	public override bool OnCheckIsTextEditor() => _textInput is not null;

	public override IInputConnection? OnCreateInputConnection(EditorInfo? outAttrs)
	{
		if (outAttrs is null)
			return null;
		var state = _textInput;
		var keyboard = state?.Keyboard;
		InputTypes type;
		if (keyboard == Keyboard.Numeric)
			type = InputTypes.ClassNumber | InputTypes.NumberFlagDecimal | InputTypes.NumberFlagSigned;
		else if (keyboard == Keyboard.Telephone)
			type = InputTypes.ClassPhone;
		else if (keyboard == Keyboard.Email)
			type = InputTypes.ClassText | InputTypes.TextVariationEmailAddress;
		else if (keyboard == Keyboard.Url)
			type = InputTypes.ClassText | InputTypes.TextVariationUri;
		else
			type = InputTypes.ClassText;
		if (state is not null && (type & InputTypes.MaskClass) == InputTypes.ClassText)
		{
			// Capitalization and suggestions as the field's Keyboard and IsTextPredictionEnabled ask (a custom keyboard's flags too).
			type |= SkiaTextInputTraits.Capitalization(state) switch
			{
				SkiaTextCapitalization.Characters => InputTypes.TextFlagCapCharacters,
				SkiaTextCapitalization.Words => InputTypes.TextFlagCapWords,
				SkiaTextCapitalization.Sentences => InputTypes.TextFlagCapSentences,
				_ => 0,
			};
			if (!SkiaTextInputTraits.Suggests(state))
				type |= InputTypes.TextFlagNoSuggestions;
		}
		if (state is { IsPassword: true })
			type = InputTypes.ClassText | InputTypes.TextVariationPassword;
		else if (state is { IsMultiline: true } && (type & InputTypes.MaskClass) == InputTypes.ClassText)
			type |= InputTypes.TextFlagMultiLine;
		outAttrs.InputType = type;
		outAttrs.ImeOptions = ImeFlags.NoExtractUi | ImeFlags.NoFullscreen | (ImeFlags)ImeActionOf(state);
		outAttrs.InitialSelStart = state?.SelectionStart ?? 0;
		outAttrs.InitialSelEnd = (state?.SelectionStart ?? 0) + (state?.SelectionLength ?? 0);
		return new SkiaInputConnection(this, _host);
	}

	/// <summary>The keyboard's action key: the field's ReturnType (Done by default); none for a multi-line field, where Enter types a new line.</summary>
	static ImeAction ImeActionOf(SkiaTextInputState? state) => state switch
	{
		{ IsMultiline: true } => ImeAction.None,
		{ ReturnType: ReturnType.Go } => ImeAction.Go,
		{ ReturnType: ReturnType.Next } => ImeAction.Next,
		{ ReturnType: ReturnType.Search } => ImeAction.Search,
		{ ReturnType: ReturnType.Send } => ImeAction.Send,
		_ => ImeAction.Done,
	};
}

/// <summary>
/// What the on-screen keyboard types into: committed text and composing (preedit) text go to the scene's focused field,
/// deletions and the action key become Backspace, Delete and Enter key presses.
/// </summary>
sealed class SkiaInputConnection(SkiaSurfaceView view, AndroidSkiaWindowHost host) : BaseInputConnection(view, false)
{
	string _composing = string.Empty;

	SkiaRoot? Root => host.Root;

	public override bool CommitText(Java.Lang.ICharSequence? text, int newCursorPosition)
	{
		var value = text?.ToString() ?? string.Empty;
		EndComposition();
		if (Root is not { } root)
			return true;
		if (value == "\n")
		{
			PressKey("Enter");
			return true;
		}
		if (value.Length > 0)
			root.OnTextInput(value);
		return true;
	}

	public override bool SetComposingText(Java.Lang.ICharSequence? text, int newCursorPosition)
	{
		_composing = text?.ToString() ?? string.Empty;
		Root?.OnCompositionChanged(_composing, _composing.Length);
		return true;
	}

	public override bool FinishComposingText()
	{
		var text = _composing;
		EndComposition();
		if (text.Length > 0)
			Root?.OnTextInput(text);
		return true;
	}

	void EndComposition()
	{
		if (_composing.Length == 0)
			return;
		_composing = string.Empty;
		Root?.OnCompositionChanged(string.Empty, 0);
	}

	public override bool DeleteSurroundingText(int beforeLength, int afterLength)
	{
		for (var i = 0; i < beforeLength; i++)
			PressKey("Backspace");
		for (var i = 0; i < afterLength; i++)
			PressKey("Delete");
		return true;
	}

	public override bool SendKeyEvent(KeyEvent? e)
	{
		if (e is null)
			return false;
		if (e.Action == KeyEventActions.Down)
			view.DispatchKeyDown(e.KeyCode, e);
		else if (e.Action == KeyEventActions.Up)
			view.DispatchKeyUp(e.KeyCode, e);
		return true;
	}

	public override bool PerformEditorAction([GeneratedEnum] ImeAction editorAction)
	{
		PressKey("Enter");
		return true;
	}

	public override Java.Lang.ICharSequence? GetTextBeforeCursorFormatted(int length, [GeneratedEnum] GetTextFlags flags)
	{
		if (view.TextInput is not { } state)
			return new Java.Lang.String(string.Empty);
		var start = Math.Max(0, state.SelectionStart - length);
		return new Java.Lang.String(state.Text.Substring(start, Math.Min(state.SelectionStart, state.Text.Length) - start));
	}

	public override Java.Lang.ICharSequence? GetTextAfterCursorFormatted(int length, [GeneratedEnum] GetTextFlags flags)
	{
		if (view.TextInput is not { } state)
			return new Java.Lang.String(string.Empty);
		var start = Math.Min(state.Text.Length, state.SelectionStart + state.SelectionLength);
		return new Java.Lang.String(state.Text.Substring(start, Math.Min(length, state.Text.Length - start)));
	}

	void PressKey(string key)
	{
		if (Root is not { } root)
			return;
		var handled = root.OnKeyDown(key, SkiaKeyModifiers.None);
		root.OnKeyUp(key, SkiaKeyModifiers.None);
		if (!handled && key == "Enter" && view.TextInput is { IsMultiline: true })
			root.OnTextInput("\n");
	}
}
