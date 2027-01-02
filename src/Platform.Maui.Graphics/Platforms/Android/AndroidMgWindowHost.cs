using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Java.Lang;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn.Android;
using Microsoft.Maui.Platform.MauiGraphics.Media;
using Microsoft.Maui.Graphics.Platform;
using Exception = System.Exception;
using Math = System.Math;
using Point = Microsoft.Maui.Graphics.Point;
using Rect = Microsoft.Maui.Graphics.Rect;
using Size = Microsoft.Maui.Graphics.Size;
using View = Android.Views.View;
using ClipboardManager = Android.Content.ClipboardManager;

namespace Microsoft.Maui.Platform.MauiGraphics.Android;

/// <summary>
/// One MAUI window on Android: the activity's content is a SurfaceView whose hardware canvas Microsoft.Maui.Graphics
/// draws into, on the UI thread, a frame at a time when the scene asks. The app draws edge to edge: the scene covers the surface above
/// the on-screen keyboard, and the system bars and display cutout are <see cref="SafeAreaInsets"/>, kept clear by pages
/// and layouts as their SafeAreaEdges ask.
/// </summary>
public sealed class AndroidMgWindowHost : IMgWindowHost, IMgNativeViews
{
	readonly AndroidMgApplication _application;
	MgActivity _activity;
	FrameLayout _container = null!;
	MgSurfaceView _view = null!;
	FrameLayout _overlay = null!;
	MgRoot? _root;
	(int Left, int Top, int Right, int Bottom) _insets;

	internal AndroidMgWindowHost(AndroidMgApplication application, MgActivity activity)
	{
		_application = application;
		_activity = activity;
		BuildViews(activity);
		Clipboard = new AndroidClipboard(activity);
		// The app can force a theme (Application.UserAppTheme) after the window is up: the bar icons follow it.
		MgTheme.Changed += OnMgThemeChanged;
	}

	void OnMgThemeChanged(object? sender, EventArgs e) => OnThemeApplied();

	void BuildViews(MgActivity activity)
	{
		activity.Host = this;
		_view = new MgSurfaceView(activity, this);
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

	/// <summary>Android recreated the activity: the window's views move into it.</summary>
	internal void MoveTo(MgActivity activity)
	{
		_activity = activity;
		BuildViews(activity);
		_root?.OnHostResized();
	}

	internal MgRoot? Root => _root;

	Action? _frameSwapped;

	/// <summary>Runs <paramref name="action"/> once, after the next frame reaches the window surface.</summary>
	internal void AfterNextFrame(Action action) => _frameSwapped += action;

	internal void OnFrameSwapped()
	{
		var actions = _frameSwapped;
		_frameSwapped = null;
		actions?.Invoke();
	}

	internal MgActivity Activity => _activity;

	public void Attach(MgRoot root)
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

	public void SetCursor(MgCursor cursor)
	{
		if (OperatingSystem.IsAndroidVersionAtLeast(24))
		{
			var type = cursor switch
			{
				MgCursor.Hand => PointerIconType.Hand,
				MgCursor.IBeam => PointerIconType.Text,
				MgCursor.Move => PointerIconType.Grab,
				MgCursor.ResizeHorizontal => PointerIconType.HorizontalDoubleArrow,
				MgCursor.ResizeVertical => PointerIconType.VerticalDoubleArrow,
				MgCursor.NotAllowed => PointerIconType.NoDrop,
				_ => PointerIconType.Arrow,
			};
			_view.PointerIcon = PointerIcon.GetSystemIcon(_activity, type);
		}
	}

	public void SetTitle(string? title) => _activity.Title = title;

	public void UpdateTextInput(MgTextInputState? state) => _view.SetTextInput(state);

	public IMgClipboard Clipboard { get; }

	public void Close() => _activity.Finish();

	public IMgWebView? CreateWebView() => new AndroidWebView(_overlay, this);

	public IMgHybridWebView? CreateHybridWebView() => new AndroidHybridWebView(_overlay, this);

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
		// The scene covers the whole surface above the keyboard; the bars are the scene's to keep clear of (MgSafeArea).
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
		var background = MgTheme.Current.Background;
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
	/// by the navigation bar (<see cref="MgRoot.StatusBarColor"/>), so a flyout's scrim covers it as in the native app;
	/// any other theme leaves the bar showing the scene under it.
	/// </summary>
	static RenderColor? MauiStatusBarColor(MgActivity activity)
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
		var background = MgTheme.Current.Background;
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

	internal void OnActivityDestroyed(MgActivity activity, bool finishing)
	{
		if (activity != _activity)
			return;
		if (finishing && _root is { } root)
		{
			MgTheme.Changed -= OnMgThemeChanged;
			_application.OnWindowClosed(root);
		}
	}

	/// <summary>The back button or gesture: MAUI's window gets it first (pops a page, closes a flyout).</summary>
	internal bool OnBackPressed()
	{
		if (_root is null)
			return false;
		if (_root.OnKeyDown("Escape", MgKeyModifiers.None))
		{
			_root.OnKeyUp("Escape", MgKeyModifiers.None);
			return true;
		}
		return _root.VirtualWindow?.BackButtonClicked() == true;
	}

	sealed class InsetsListener(AndroidMgWindowHost host) : Java.Lang.Object, View.IOnApplyWindowInsetsListener
	{
		public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
		{
			host.OnInsetsChanged(insets);
			return insets;
		}
	}
}

sealed class AndroidClipboard(Context context) : IMgClipboard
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
/// The surface a window's scene is drawn into: an EGL window surface Mg's Ganesh GL backend renders to, on the UI
/// thread (where MAUI and the scene live), one frame per vsync while the scene asks for frames. Touches enter the scene
/// here (each pointer its own id, so pinches work), and so does the on-screen keyboard, through an InputConnection.
/// </summary>
sealed class MgSurfaceView : SurfaceView, ISurfaceHolderCallback, Choreographer.IFrameCallback
{
	readonly AndroidMgWindowHost _host;
	bool _frameScheduled;

	public MgSurfaceView(Context context, AndroidMgWindowHost host) : base(context)
	{
		_host = host;
		_canvas = new PlatformCanvas(context);
		Holder?.AddCallback(this);
		Focusable = true;
		FocusableInTouchMode = true;
		ImportantForAccessibility = ImportantForAccessibility.Yes;
		_accessibility = new MgAccessibilityProvider(this, host);
	}

	// ── Accessibility (TalkBack) ────────────────────────────────────────────

	readonly MgAccessibilityProvider _accessibility;

	public override global::Android.Views.Accessibility.AccessibilityNodeProvider? AccessibilityNodeProvider => _accessibility;

	/// <summary>The host node: the view's own description, which the provider fills with the scene's nodes.</summary>
	internal void InitializeHostNodeInfo(global::Android.Views.Accessibility.AccessibilityNodeInfo info) => base.OnInitializeAccessibilityNodeInfo(info);

	internal bool PerformHostAction(global::Android.Views.Accessibility.Action action, Bundle? arguments) => base.PerformAccessibilityAction(action, arguments);

	// Touch exploration arrives as hover events: TalkBack moves to the node under the finger.
	protected override bool DispatchHoverEvent(MotionEvent? e)
		=> e is not null && _accessibility.OnHover(e) || base.DispatchHoverEvent(e);

	// ── Drawing ─────────────────────────────────────────────────────────────

	// Microsoft.Maui.Graphics' Android canvas, set over each frame's hardware canvas.
	readonly PlatformCanvas _canvas;
	bool _hasSurface;

	public void SurfaceCreated(ISurfaceHolder holder)
	{
		_hasSurface = true;
		_keptValid = false;
		RequestRender();
	}

	public void SurfaceChanged(ISurfaceHolder holder, [GeneratedEnum] Format format, int width, int height)
	{
		_keptValid = false;
		_host.OnLayoutChanged();
		// Draw now: the system shows the surface once this returns, and an undrawn frame would flash.
		DrawFrame();
	}

	public void SurfaceDestroyed(ISurfaceHolder holder)
	{
		_hasSurface = false;
		_keptValid = false;
		AndroidFrameRetention.Stop(this);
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

	/// <summary>
	/// Draws a frame into the surface's hardware-accelerated canvas (lockHardwareCanvas: drawn by Android's GPU renderer).
	/// Its buffer isn't kept, so on Android 10+ the window is kept as RenderNodes instead (see <see cref="DrawKept"/>);
	/// before that every frame is whole.
	/// </summary>
	void DrawFrame()
	{
		if (_host.Root is not { } root || !_hasSurface || Width <= 0 || Height <= 0 || Holder?.Surface is not { IsValid: true } surface)
			return;
		if (OperatingSystem.IsAndroidVersionAtLeast(29) && MgRenderDebug.DamageTracking)
			DrawKept(root, surface);
		else
			DrawWhole(root, surface);
		_accessibility.OnFrame();
		_host.OnFrameSwapped();
	}

	// ── Kept frames (Android 10+) ───────────────────────────────────────────

	/// <summary>More patches than this, or this many releases held for them, and the next frame is whole again.</summary>
	const int MaxPatches = 8;
	const int MaxHeldReleases = 128;

	RenderNode? _kept;
	readonly List<(RenderNode Node, RenderRectI[] Rects)> _patches = new();
	bool _keptValid;
	int _keptWidth, _keptHeight;
	(int Left, int Top) _keptOrigin;

	/// <summary>
	/// The window is kept as a RenderNode holding the last whole frame plus a patch node for each later frame's damage
	/// (the scene paints each damaged rectangle in full, so a patch covers what's under it). A frame renders only its
	/// damage into a new patch, drops the patches it covers, then posts the kept nodes: a drawRenderNode each, their
	/// display lists recorded once. A frame with no damage posts nothing (the surface keeps showing the last one).
	/// The nodes refer to cached pictures' nodes and to image bitmaps, whose release <see cref="AndroidFrameRetention"/>
	/// holds back until the next whole frame.
	/// </summary>
	[System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
	void DrawKept(MgRoot root, Surface surface)
	{
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		// Android's renderer frees a node's display list once no frame draws it: a kept node that lost its recording
		// makes this frame whole.
		var preserved = _keptValid && _kept is { HasDisplayList: true } && _keptWidth == Width && _keptHeight == Height && _keptOrigin == _host.Origin
			&& _patches.Count < MaxPatches && _patches.All(p => p.Node.HasDisplayList) && AndroidFrameRetention.Pending < MaxHeldReleases;
		RenderPicture picture;
		MgFrameDamage damage;
		using (var recorder = new MgCanvas(RenderRect.Create(Width, Height)))
		{
			damage = DrawScene(root, recorder, preserved);
			picture = recorder.EndRecording();
		}
		if (damage.IsEmpty && preserved)
			return;

		var dropped = new List<RenderNode>();
		var whole = damage.IsFull || !preserved;
		if (whole)
		{
			AndroidFrameRetention.BeginWholeFrame(this);
			_kept ??= new RenderNode("maui-graphics-window");
			Record(_kept, picture);
			dropped.AddRange(_patches.Select(p => p.Node));
			_patches.Clear();
			_keptValid = true;
			_keptWidth = Width;
			_keptHeight = Height;
			_keptOrigin = _host.Origin;
		}
		else
		{
			var rects = damage.Rects.ToArray();
			// A patch whose every rectangle this frame repaints is hidden under the new one: drop it.
			var covered = _patches.Where(p => p.Rects.All(r => rects.Any(n => Contains(n, r)))).ToList();
			dropped.AddRange(covered.Select(p => p.Node));
			_patches.RemoveAll(covered.Contains);
			var node = new RenderNode("maui-graphics-patch");
			Record(node, picture);
			_patches.Add((node, rects));
		}

		Canvas? canvas = null;
		var presenting = 0L;
		try
		{
			canvas = surface.LockHardwareCanvas();
			canvas.DrawRenderNode(_kept!);
			foreach (var patch in _patches)
				canvas.DrawRenderNode(patch.Node);
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled("frame", ex);
			_keptValid = false;
		}
		finally
		{
			presenting = System.Diagnostics.Stopwatch.GetTimestamp();
			if (canvas is not null)
				surface.UnlockCanvasAndPost(canvas);
		}
		// The posted frame no longer draws these.
		foreach (var node in dropped)
			new AndroidCanvas.NodeRelease(node).Dispose();
		if (whole)
			AndroidFrameRetention.Release();
		MgFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
			System.Diagnostics.Stopwatch.GetElapsedTime(presenting).TotalMilliseconds);
	}

	static bool Contains(RenderRectI outer, RenderRectI inner)
		=> outer.Left <= inner.Left && outer.Top <= inner.Top && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom;

	/// <summary>Plays <paramref name="picture"/> (the surface's pixels) into <paramref name="node"/>'s display list.</summary>
	[System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
	void Record(RenderNode node, RenderPicture picture)
	{
		node.SetPosition(0, 0, Width, Height);
		var recording = node.BeginRecording(Width, Height);
		try
		{
			_canvas.Canvas = recording;
			_canvas.DisplayScale = (float)_host.Scale;
			new MgCanvasPlayer(_canvas, MgGraphics.Platform).Play(picture);
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled("frame", ex);
			_keptValid = false;
		}
		finally
		{
			_canvas.Canvas = null;
			node.EndRecording();
		}
	}

	// ── Whole frames (before Android 10, or MG_DAMAGE=0) ────────────────────

	/// <summary>Records the scene, then plays all of it into the surface's canvas.</summary>
	void DrawWhole(MgRoot root, Surface surface)
	{
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		RenderPicture picture;
		using (var recorder = new MgCanvas(RenderRect.Create(Width, Height)))
		{
			DrawScene(root, recorder, false);
			picture = recorder.EndRecording();
		}
		Canvas? canvas = null;
		var presenting = 0L;
		try
		{
			canvas = surface.LockHardwareCanvas();
			_canvas.Canvas = canvas;
			_canvas.DisplayScale = (float)_host.Scale;
			new MgCanvasPlayer(_canvas, MgGraphics.Platform).Play(picture);
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled("frame", ex);
		}
		finally
		{
			_canvas.Canvas = null;
			presenting = System.Diagnostics.Stopwatch.GetTimestamp();
			if (canvas is not null)
				surface.UnlockCanvasAndPost(canvas);
		}
		MgFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds,
			System.Diagnostics.Stopwatch.GetElapsedTime(presenting).TotalMilliseconds);
	}

	MgFrameDamage DrawScene(MgRoot root, MgCanvas canvas, bool preserved)
	{
		try
		{
			// The scene starts at the surface's corner (the system bars are the scene's to keep clear of, see MgSafeArea).
			var (left, top) = _host.Origin;
			var save = canvas.Save();
			canvas.Translate(left, top);
			var damage = root.RenderFrameRetained(canvas, preserved);
			canvas.RestoreToCount(save);
			return damage;
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled("frame", ex);
			_keptValid = false;
			return default;
		}
	}

	// ── Touch and mouse ─────────────────────────────────────────────────────

	static MgPointerDevice Device(MotionEvent e, int index) => e.GetToolType(index) switch
	{
		MotionEventToolType.Mouse => MgPointerDevice.Mouse,
		MotionEventToolType.Stylus or MotionEventToolType.Eraser => MgPointerDevice.Pen,
		_ => MgPointerDevice.Touch,
	};

	static MgKeyModifiers Modifiers(MetaKeyStates meta)
	{
		var m = MgKeyModifiers.None;
		if (meta.HasFlag(MetaKeyStates.ShiftOn)) m |= MgKeyModifiers.Shift;
		if (meta.HasFlag(MetaKeyStates.CtrlOn)) m |= MgKeyModifiers.Control;
		if (meta.HasFlag(MetaKeyStates.AltOn)) m |= MgKeyModifiers.Alt;
		if (meta.HasFlag(MetaKeyStates.MetaOn)) m |= MgKeyModifiers.Meta;
		return m;
	}

	static MgPointerButtons Button(MotionEvent e) => e.ActionButton switch
	{
		MotionEventButtonState.Secondary => MgPointerButtons.Secondary,
		MotionEventButtonState.Tertiary => MgPointerButtons.Middle,
		_ => MgPointerButtons.Primary,
	};

	// Android reuses pointer ids from 0 in every gesture; the scene's ids start at 1 (0 is the hover/wheel pointer).
	static long PointerId(MotionEvent e, int index) => e.GetPointerId(index) + 1;

	// ── Drags from other apps ───────────────────────────────────────────────
	// Files and text dragged in from another app (split screen, freeform windows on desktop mode, ChromeOS, Samsung DeX):
	// DragOver / DragLeave / Drop go to the DropGestureRecognizer of the view under the drag (MgExternalDrag). A drag
	// inside the app never comes here: the scene runs it from touch input.

	MgExternalDrag? _externalDrag;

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
			MgDiagnostics.ReportUnhandled("drag and drop", ex);
			return false;
		}
	}

	bool OnExternalDrag(DragEvent e, MgRoot root)
	{
		switch (e.Action)
		{
			case DragAction.Started:
				_externalDrag = null;
				return AndroidExternalDrop.Carries(e.ClipDescription);
			case DragAction.Entered:
			case DragAction.Location:
				_externalDrag ??= new MgExternalDrag(root);
				_externalDrag.Over(_host.ToScene(e.GetX(), e.GetY()));
				return true;
			case DragAction.Drop:
				var drag = _externalDrag ?? new MgExternalDrag(root);
				_externalDrag = null;
				var point = _host.ToScene(e.GetX(), e.GetY());
				// Whether the view there takes it is the drop's answer to the system (and the source app), so it's asked
				// now; only then is the permission to read the files asked for.
				if (drag.Over(point) == Microsoft.Maui.Controls.DataPackageOperation.None)
				{
					drag.Leave();
					return false;
				}
				var (text, files) = AndroidExternalDrop.Read(_host.Activity, e, static (name, type, size, open) => new MgDroppedFile(name, type, size, null, open));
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

	static async void Drop(MgExternalDrag drag, Point point, string? text, List<MgDroppedFile> files)
	{
		try
		{
			await drag.Drop(point, text, files);
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled("drop", ex);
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
			MgDiagnostics.ReportUnhandled("touch", ex);
		}
		return true;
	}

	void DeliverTouch(MotionEvent e, MgRoot root)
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
					root.OnPointerMoved(PointerId(e, i), _host.ToScene(e.GetX(i), e.GetY(i)), Device(e, i), MgPointerButtons.Primary, modifiers);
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
				root.OnPointerMoved(0, _host.ToScene(e.GetX(), e.GetY()), MgPointerDevice.Mouse, MgPointerButtons.None, Modifiers(e.MetaState));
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
		if (typed > 0 && !modifiers.HasFlag(MgKeyModifiers.Control) && !modifiers.HasFlag(MgKeyModifiers.Meta) && root.IsTextInputFocused)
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

	MgTextInputState? _textInput;
	(Keyboard?, bool, bool) _inputKind;

	internal MgTextInputState? TextInput => _textInput;

	InputMethodManager? Ime => Context?.GetSystemService(Context.InputMethodService) as InputMethodManager;

	internal void SetTextInput(MgTextInputState? state)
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
			type |= MgTextInputTraits.Capitalization(state) switch
			{
				MgTextCapitalization.Characters => InputTypes.TextFlagCapCharacters,
				MgTextCapitalization.Words => InputTypes.TextFlagCapWords,
				MgTextCapitalization.Sentences => InputTypes.TextFlagCapSentences,
				_ => 0,
			};
			if (!MgTextInputTraits.Suggests(state))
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
		return new MgInputConnection(this, _host);
	}

	/// <summary>The keyboard's action key: the field's ReturnType (Done by default); none for a multi-line field, where Enter types a new line.</summary>
	static ImeAction ImeActionOf(MgTextInputState? state) => state switch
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
sealed class MgInputConnection(MgSurfaceView view, AndroidMgWindowHost host) : BaseInputConnection(view, false)
{
	string _composing = string.Empty;

	MgRoot? Root => host.Root;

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
		var handled = root.OnKeyDown(key, MgKeyModifiers.None);
		root.OnKeyUp(key, MgKeyModifiers.None);
		if (!handled && key == "Enter" && view.TextInput is { IsMultiline: true })
			root.OnTextInput("\n");
	}
}
