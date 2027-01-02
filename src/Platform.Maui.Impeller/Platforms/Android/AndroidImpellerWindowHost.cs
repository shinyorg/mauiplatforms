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
using Microsoft.Maui.Platform.Impeller.Interop;
using Microsoft.Maui.Platform.Impeller.Media;
using Exception = System.Exception;
using Math = System.Math;
using Point = Microsoft.Maui.Graphics.Point;
using Rect = Microsoft.Maui.Graphics.Rect;
using Size = Microsoft.Maui.Graphics.Size;
using View = Android.Views.View;
using ClipboardManager = Android.Content.ClipboardManager;

namespace Microsoft.Maui.Platform.Impeller.Android;

/// <summary>
/// One MAUI window on Android: the activity's content is a SurfaceView Impeller draws into with OpenGL ES, on
/// the UI thread, a frame at a time when the scene asks. The app draws edge to edge: the scene covers the surface above
/// the on-screen keyboard, and the system bars and display cutout are <see cref="SafeAreaInsets"/>, kept clear by pages
/// and layouts as their SafeAreaEdges ask.
/// </summary>
public sealed class AndroidImpellerWindowHost : IImpellerWindowHost, IImpellerNativeViews
{
	readonly AndroidImpellerApplication _application;
	ImpellerActivity _activity;
	FrameLayout _container = null!;
	ImpellerSurfaceView _view = null!;
	FrameLayout _overlay = null!;
	ImpellerRoot? _root;
	(int Left, int Top, int Right, int Bottom) _insets;

	internal AndroidImpellerWindowHost(AndroidImpellerApplication application, ImpellerActivity activity)
	{
		_application = application;
		_activity = activity;
		BuildViews(activity);
		Clipboard = new AndroidClipboard(activity);
		// The app can force a theme (Application.UserAppTheme) after the window is up: the bar icons follow it.
		ImpellerTheme.Changed += OnImpellerThemeChanged;
	}

	void OnImpellerThemeChanged(object? sender, EventArgs e) => OnThemeApplied();

	void BuildViews(ImpellerActivity activity)
	{
		activity.Host = this;
		_view = new ImpellerSurfaceView(activity, this);
		var previousOverlay = _overlay;
		_overlay = new FrameLayout(activity);
		// A recreated activity: the platform views shown over the surface (web views) move into the new window.
		MoveChildren(previousOverlay, _overlay);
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

	static void MoveChildren(FrameLayout? from, FrameLayout to)
	{
		if (from is null)
			return;
		var children = Enumerable.Range(0, from.ChildCount).Select(from.GetChildAt).OfType<View>().ToList();
		from.RemoveAllViews();
		foreach (var child in children)
			to.AddView(child, child.LayoutParameters);
	}

	/// <summary>Android recreated the activity: the window's views move into it.</summary>
	internal void MoveTo(ImpellerActivity activity)
	{
		_activity = activity;
		BuildViews(activity);
		_root?.OnHostResized();
	}

	internal ImpellerRoot? Root => _root;

	Action? _frameSwapped;

	/// <summary>Runs <paramref name="action"/> once, after the next frame reaches the window surface.</summary>
	internal void AfterNextFrame(Action action) => _frameSwapped += action;

	internal void OnFrameSwapped()
	{
		var actions = _frameSwapped;
		_frameSwapped = null;
		actions?.Invoke();
	}

	internal ImpellerActivity Activity => _activity;

	public void Attach(ImpellerRoot root)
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

	public void SetCursor(ImpellerCursor cursor)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(24))
		{
			var type = cursor switch
			{
				ImpellerCursor.Hand => PointerIconType.Hand,
				ImpellerCursor.IBeam => PointerIconType.Text,
				ImpellerCursor.Move => PointerIconType.Grab,
				ImpellerCursor.ResizeHorizontal => PointerIconType.HorizontalDoubleArrow,
				ImpellerCursor.ResizeVertical => PointerIconType.VerticalDoubleArrow,
				ImpellerCursor.NotAllowed => PointerIconType.NoDrop,
				_ => PointerIconType.Arrow,
			};
			_view.PointerIcon = PointerIcon.GetSystemIcon(_activity, type);
		}
	}

	public void SetTitle(string? title) => _activity.Title = title;

	public void UpdateTextInput(ImpellerTextInputState? state) => _view.SetTextInput(state);

	public IImpellerClipboard Clipboard { get; }

	public void Close() => _activity.Finish();

	public IImpellerWebView? CreateWebView() => new AndroidWebView(_overlay, this);

	public IImpellerHybridWebView? CreateHybridWebView() => new AndroidHybridWebView(_overlay, this);

	public IImpellerNativeView? CreatePlatformView(object platformView)
		=> platformView is View view ? new AndroidPlatformViewSlot(_overlay, this, view) : null;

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
		// The scene covers the whole surface above the keyboard; the bars are the scene's to keep clear of (ImpellerSafeArea).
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
		var background = ImpellerTheme.Current.Background;
		var status = IsLight(_statusBarColor ?? background) ? (int)WindowInsetsControllerAppearance.LightStatusBars : 0;
		var navigation = IsLight(background) ? (int)WindowInsetsControllerAppearance.LightNavigationBars : 0;
		const int lightBars = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
		controller.SetSystemBarsAppearance(status | navigation, lightBars);
	}

	static bool IsLight(RenderColor color) => color.Red * 0.299 + color.Green * 0.587 + color.Blue * 0.114 >= 128;

	RenderColor? _statusBarColor;

	/// <summary>
	/// A native MAUI app (edge to edge) draws its theme's colorPrimary under the status bar: the AppBarLayout above a page
	/// with a navigation bar has <c>?attr/colorPrimary</c> as its background (MauiAppBarLayout) and is padded by the status
	/// bar's height (MauiWindowInsetListener). Maui.MainTheme and Maui.SplashTheme set it, and an app's
	/// Platforms/Android/Resources/values/colors.xml overrides it. An activity on a MAUI theme gets the same strip, drawn
	/// by the navigation bar (<see cref="ImpellerRoot.StatusBarColor"/>), so a flyout's scrim covers it as in the native app;
	/// any other theme leaves the bar showing the scene under it.
	/// </summary>
	static RenderColor? MauiStatusBarColor(ImpellerActivity activity)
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
		return resolved && isColor ? new RenderColor((uint)color.Data) : null;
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
		var background = ImpellerTheme.Current.Background;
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

	internal void OnActivityDestroyed(ImpellerActivity activity, bool finishing)
	{
		if (activity != _activity)
			return;
		_view.ReleaseGl();
		if (finishing && _root is { } root)
		{
			ImpellerTheme.Changed -= OnImpellerThemeChanged;
			_application.OnWindowClosed(root);
		}
	}

	/// <summary>The back button or gesture: MAUI's window gets it first (pops a page, closes a flyout).</summary>
	internal bool OnBackPressed()
	{
		if (_root is null)
			return false;
		if (_root.OnKeyDown("Escape", ImpellerKeyModifiers.None))
		{
			_root.OnKeyUp("Escape", ImpellerKeyModifiers.None);
			return true;
		}
		return _root.VirtualWindow?.BackButtonClicked() == true;
	}

	sealed class InsetsListener(AndroidImpellerWindowHost host) : Java.Lang.Object, View.IOnApplyWindowInsetsListener
	{
		public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
		{
			host.OnInsetsChanged(insets);
			return insets;
		}
	}
}

sealed class AndroidClipboard(Context context) : IImpellerClipboard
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
/// The surface a window's scene is drawn into: an EGL window surface Impeller's OpenGL ES backend renders to, on the UI
/// thread (where MAUI and the scene live), one frame per vsync while the scene asks for frames. Touches enter the scene
/// here (each pointer its own id, so pinches work), and so does the on-screen keyboard, through an InputConnection.
/// </summary>
sealed class ImpellerSurfaceView : SurfaceView, ISurfaceHolderCallback, Choreographer.IFrameCallback, IImpellerGpuFrame
{
	readonly AndroidImpellerWindowHost _host;
	EGLSurface? _surface;
	// The last frame, kept for partial repaints (an EGL window surface's back buffer has undefined contents).
	readonly ImpellerRetainedSurface _retained = new();
	bool _frameScheduled;

	public ImpellerSurfaceView(Context context, AndroidImpellerWindowHost host) : base(context)
	{
		_host = host;
		Holder?.AddCallback(this);
		Focusable = true;
		FocusableInTouchMode = true;
		ImportantForAccessibility = ImportantForAccessibility.Yes;
		_accessibility = new ImpellerAccessibilityProvider(this, host);
	}

	// ── Accessibility (TalkBack) ────────────────────────────────────────────

	readonly ImpellerAccessibilityProvider _accessibility;

	public override global::Android.Views.Accessibility.AccessibilityNodeProvider? AccessibilityNodeProvider => _accessibility;

	/// <summary>The host node: the view's own description, which the provider fills with the scene's nodes.</summary>
	internal void InitializeHostNodeInfo(global::Android.Views.Accessibility.AccessibilityNodeInfo info) => base.OnInitializeAccessibilityNodeInfo(info);

	internal bool PerformHostAction(global::Android.Views.Accessibility.Action action, Bundle? arguments) => base.PerformAccessibilityAction(action, arguments);

	// Touch exploration arrives as hover events: TalkBack moves to the node under the finger.
	protected override bool DispatchHoverEvent(MotionEvent? e)
		=> e is not null && _accessibility.OnHover(e) || base.DispatchHoverEvent(e);

	// ── EGL and drawing ─────────────────────────────────────────────────────

	public void SurfaceCreated(ISurfaceHolder holder)
	{
		try
		{
			AndroidGl.EnsureContext();
			_surface = EGL14.EglCreateWindowSurface(AndroidGl.Display, AndroidGl.Config, holder.Surface, [EGL14.EglNone], 0);
			RequestRender();
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("creating the GL surface", ex);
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
		if (_surface is not null)
		{
			AndroidGl.MakePbufferCurrent();
			EGL14.EglDestroySurface(AndroidGl.Display, _surface);
		}
		_surface = null;
		// A new window surface starts undrawn: the next frame is whole.
		_retained.Invalidate();
	}

	// ── Video frames (IImpellerGpuFrame) ────────────────────────────────────────

	/// <summary>Always 0: the process keeps one GL context (AndroidGl) for its lifetime.</summary>
	internal int ContextGeneration => 0;

	public ImpellerExternalTextureKind TextureKind => ImpellerExternalTextureKind.Gl;

	/// <summary>
	/// GL textures the app made can't be lent to Impeller (it deletes what it adopts): video and camera frames copy their
	/// external texture into one Impeller owns instead (<see cref="AndroidExternalTextureCopy"/>).
	/// </summary>
	public RenderImage? Wrap(in ImpellerExternalTexture texture) => null;

	readonly List<int> _texturesToDelete = new();

	/// <summary>Deletes a texture of the GL context at this view's next draw (when the context is current).</summary>
	internal void DeleteTextureLater(int texture, int generation)
	{
		_texturesToDelete.Add(texture);
		RequestRender();
	}

	void DeletePendingTextures()
	{
		if (_texturesToDelete.Count == 0)
			return;
		var names = _texturesToDelete.ToArray();
		_texturesToDelete.Clear();
		GLES20.GlDeleteTextures(names.Length, names, 0);
	}

	/// <summary>GL commands ran outside Impeller (a SurfaceTexture latched a frame). Impeller binds what it uses per draw.</summary>
	internal void ResetImpellerGlState()
	{
	}

	// GL submits in order: what this frame sampled can be released once its commands are queued.
	public void OnCompleted(Action release) => release();

	/// <summary>The window is closing: its surface goes (the process's GL context stays, see AndroidGl).</summary>
	internal void ReleaseGl()
	{
		_retained.Dispose();
		if (_surface is null)
			return;
		AndroidGl.MakePbufferCurrent();
		EGL14.EglDestroySurface(AndroidGl.Display, _surface);
		_surface = null;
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

	unsafe void DrawFrame()
	{
		if (_host.Root is not { } root || _surface is null || Width <= 0 || Height <= 0)
			return;
		if (!AndroidGl.MakeCurrent(_surface))
			return;
		DeletePendingTextures();

		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		// The scene repaints its damage into an offscreen surface that keeps the last frame, then the whole surface is
		// drawn into the window surface (its back buffer's contents are undefined). Nothing damaged: no swap.
		var retained = _retained.Acquire(Width, Height, out var preserved);
		var damage = default(ImpellerFrameDamage);
		var displayList = default(ImpellerDisplayList);
		using (var canvas = new ImpellerCanvas(RenderRect.Create(Width, Height)))
		{
			damage = DrawScene(root, canvas, retained && preserved);
			if (retained)
				_retained.Draw(canvas);
			else
				displayList = canvas.TakeDisplayList();
		}
		if (retained && damage.IsEmpty)
		{
			_accessibility.OnFrame();
			return;
		}

		var size = new ImpellerISize { width = Width, height = Height };
		var surface = ImpellerApi.ImpellerSurfaceCreateWrappedFBONew(AndroidGl.Impeller, 0, ImpellerPixelFormat.RGBA8888, &size);
		if (surface.IsNull)
		{
			if (!displayList.IsNull)
				ImpellerApi.ImpellerDisplayListRelease(displayList);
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
		var presenting = System.Diagnostics.Stopwatch.GetTimestamp();
		EGL14.EglSwapBuffers(AndroidGl.Display, _surface);
		ImpellerFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
			System.Diagnostics.Stopwatch.GetElapsedTime(presenting).TotalMilliseconds);
		_accessibility.OnFrame();
		_host.OnFrameSwapped();
	}

	ImpellerFrameDamage DrawScene(ImpellerRoot root, ImpellerCanvas canvas, bool preserved)
	{
		try
		{
			// The scene starts at the surface's corner (the system bars are the scene's to keep clear of, see ImpellerSafeArea).
			var (left, top) = _host.Origin;
			var save = canvas.Save();
			canvas.Translate(left, top);
			// Video and camera nodes wrap their textures on this frame (IImpellerGpuFrame).
			ImpellerFrameDamage damage;
			using (ImpellerGpuFrame.Enter(this))
				damage = root.RenderFrameRetained(canvas, preserved);
			canvas.RestoreToCount(save);
			return damage;
		}
		catch (Exception ex)
		{
			_retained.Invalidate();
			ImpellerDiagnostics.ReportUnhandled("frame", ex);
			return default;
		}
	}

	// ── Touch and mouse ─────────────────────────────────────────────────────

	static ImpellerPointerDevice Device(MotionEvent e, int index) => e.GetToolType(index) switch
	{
		MotionEventToolType.Mouse => ImpellerPointerDevice.Mouse,
		MotionEventToolType.Stylus or MotionEventToolType.Eraser => ImpellerPointerDevice.Pen,
		_ => ImpellerPointerDevice.Touch,
	};

	static ImpellerKeyModifiers Modifiers(MetaKeyStates meta)
	{
		var m = ImpellerKeyModifiers.None;
		if (meta.HasFlag(MetaKeyStates.ShiftOn)) m |= ImpellerKeyModifiers.Shift;
		if (meta.HasFlag(MetaKeyStates.CtrlOn)) m |= ImpellerKeyModifiers.Control;
		if (meta.HasFlag(MetaKeyStates.AltOn)) m |= ImpellerKeyModifiers.Alt;
		if (meta.HasFlag(MetaKeyStates.MetaOn)) m |= ImpellerKeyModifiers.Meta;
		return m;
	}

	static ImpellerPointerButtons Button(MotionEvent e) => e.ActionButton switch
	{
		MotionEventButtonState.Secondary => ImpellerPointerButtons.Secondary,
		MotionEventButtonState.Tertiary => ImpellerPointerButtons.Middle,
		_ => ImpellerPointerButtons.Primary,
	};

	// Android reuses pointer ids from 0 in every gesture; the scene's ids start at 1 (0 is the hover/wheel pointer).
	static long PointerId(MotionEvent e, int index) => e.GetPointerId(index) + 1;

	// ── Drags from other apps ───────────────────────────────────────────────
	// Files and text dragged in from another app (split screen, freeform windows on desktop mode, ChromeOS, Samsung DeX):
	// DragOver / DragLeave / Drop go to the DropGestureRecognizer of the view under the drag (ImpellerExternalDrag). A drag
	// inside the app never comes here: the scene runs it from touch input.

	ImpellerExternalDrag? _externalDrag;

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
			ImpellerDiagnostics.ReportUnhandled("drag and drop", ex);
			return false;
		}
	}

	bool OnExternalDrag(DragEvent e, ImpellerRoot root)
	{
		switch (e.Action)
		{
			case DragAction.Started:
				_externalDrag = null;
				return AndroidExternalDrop.Carries(e.ClipDescription);
			case DragAction.Entered:
			case DragAction.Location:
				_externalDrag ??= new ImpellerExternalDrag(root);
				_externalDrag.Over(_host.ToScene(e.GetX(), e.GetY()));
				return true;
			case DragAction.Drop:
				var drag = _externalDrag ?? new ImpellerExternalDrag(root);
				_externalDrag = null;
				var point = _host.ToScene(e.GetX(), e.GetY());
				// Whether the view there takes it is the drop's answer to the system (and the source app), so it's asked
				// now; only then is the permission to read the files asked for.
				if (drag.Over(point) == Microsoft.Maui.Controls.DataPackageOperation.None)
				{
					drag.Leave();
					return false;
				}
				var (text, files) = AndroidExternalDrop.Read(_host.Activity, e, static (name, type, size, open) => new ImpellerDroppedFile(name, type, size, null, open));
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

	static async void Drop(ImpellerExternalDrag drag, Point point, string? text, List<ImpellerDroppedFile> files)
	{
		try
		{
			await drag.Drop(point, text, files);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("drop", ex);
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
			ImpellerDiagnostics.ReportUnhandled("touch", ex);
		}
		return true;
	}

	void DeliverTouch(MotionEvent e, ImpellerRoot root)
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
					root.OnPointerMoved(PointerId(e, i), _host.ToScene(e.GetX(i), e.GetY(i)), Device(e, i), ImpellerPointerButtons.Primary, modifiers);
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
				root.OnPointerMoved(0, _host.ToScene(e.GetX(), e.GetY()), ImpellerPointerDevice.Mouse, ImpellerPointerButtons.None, Modifiers(e.MetaState));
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
		if (typed > 0 && !modifiers.HasFlag(ImpellerKeyModifiers.Control) && !modifiers.HasFlag(ImpellerKeyModifiers.Meta) && root.IsTextInputFocused)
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

	ImpellerTextInputState? _textInput;
	(Keyboard?, bool, bool) _inputKind;

	internal ImpellerTextInputState? TextInput => _textInput;

	InputMethodManager? Ime => Context?.GetSystemService(Context.InputMethodService) as InputMethodManager;

	internal void SetTextInput(ImpellerTextInputState? state)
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
			type |= ImpellerTextInputTraits.Capitalization(state) switch
			{
				ImpellerTextCapitalization.Characters => InputTypes.TextFlagCapCharacters,
				ImpellerTextCapitalization.Words => InputTypes.TextFlagCapWords,
				ImpellerTextCapitalization.Sentences => InputTypes.TextFlagCapSentences,
				_ => 0,
			};
			if (!ImpellerTextInputTraits.Suggests(state))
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
		return new ImpellerInputConnection(this, _host);
	}

	/// <summary>The keyboard's action key: the field's ReturnType (Done by default); none for a multi-line field, where Enter types a new line.</summary>
	static ImeAction ImeActionOf(ImpellerTextInputState? state) => state switch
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
sealed class ImpellerInputConnection(ImpellerSurfaceView view, AndroidImpellerWindowHost host) : BaseInputConnection(view, false)
{
	string _composing = string.Empty;

	ImpellerRoot? Root => host.Root;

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
		var handled = root.OnKeyDown(key, ImpellerKeyModifiers.None);
		root.OnKeyUp(key, ImpellerKeyModifiers.None);
		if (!handled && key == "Enter" && view.TextInput is { IsMultiline: true })
			root.OnTextInput("\n");
	}
}
