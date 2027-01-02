using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Hosting;
using Microsoft.Maui.Platform.Skia.Web.Interop;
using Microsoft.Maui.Platform.Skia.Handlers;
using Microsoft.Maui.Platform.Drawn.Web;

namespace Microsoft.Maui.Platform.Skia.Web;

/// <summary>
/// Entry point for a Skia-drawn MAUI app in the browser. Subclass it, return your MauiApp from CreateMauiApp, and
/// await <see cref="RunAsync"/> from Main. The page needs no markup: the module creates the canvas.
/// </summary>
[SupportedOSPlatform("browser")]
public abstract class WebSkiaApplication : SkiaMauiApplication
{
	internal static new WebSkiaApplication? Current { get; private set; }

	internal static WebSkiaWindowHost? CurrentHost { get; private set; }

	/// <summary>CSS selector of the element to fill. Defaults to the document body.</summary>
	protected virtual string? HostElementSelector => null;

	/// <summary>The GPU paths to try, best first. Override to force one (Raster for pixel-exact tests).</summary>
	protected virtual IReadOnlyList<WebRenderBackend> PreferredBackends => [WebRenderBackend.WebGpu, WebRenderBackend.WebGl, WebRenderBackend.Raster];

	/// <summary>The backend drawing the page, once started.</summary>
	public WebRenderBackend? Backend => CurrentHost?.Backend;

	bool _darkAtStart;

	/// <summary>Starts MAUI. The returned task completes once the first window is displayed.</summary>
	public async Task RunAsync()
	{
		Current = this;
		var baseUri = JSHost.GlobalThis.GetPropertyAsJSObject("document")?.GetPropertyAsString("baseURI") ?? "/";
		await JSHost.ImportAsync(SkiaWebJs.Module, new Uri(new Uri(baseUri), SkiaWebJs.ModulePath).ToString());
		_darkAtStart = await SkiaWebJs.Init(HostElementSelector, JSHost.DotnetInstance);
		WebSplashScreen.OnModuleLoaded();
		SkiaPlatform.IsApple = SkiaWebJs.IsApplePlatform();

		await LoadDefaultFontsAsync();
		SkiaFonts.AssetLoader = FetchAsync;
		SkiaImages.AssetLoader = FetchAsync;
		SkiaFonts.GlyphRasterizer = RasterizeGlyph;

		var host = new WebSkiaWindowHost(this);
		CurrentHost = host;
		ApplyDebugQuery();
		await host.InitializeRendererAsync(BackendFromQuery() ?? PreferredBackends);
		SkiaWebJs.Log($"[maui-skia] Drawing with {host.Backend}.");

		StartMaui();
	}

	/// <summary>
	/// <c>?maui-skia-backend=webgpu|webgl|raster</c> on the page's URL forces a renderer (falling back to the CPU), so
	/// every drawing path can be checked in one browser without rebuilding.
	/// </summary>
	static IReadOnlyList<WebRenderBackend>? BackendFromQuery()
	{
		var value = QueryValue("maui-skia-backend");
		return value switch
		{
			"webgpu" => [WebRenderBackend.WebGpu, WebRenderBackend.Raster],
			"webgl" => [WebRenderBackend.WebGl, WebRenderBackend.Raster],
			"raster" or "cpu" => [WebRenderBackend.Raster],
			_ => null,
		};
	}

	static string? QueryValue(string name)
	{
		var query = JSHost.GlobalThis.GetPropertyAsJSObject("location")?.GetPropertyAsString("search") ?? "";
		return query.TrimStart('?').Split('&')
			.Select(pair => pair.Split('=', 2))
			.Where(pair => pair.Length == 2 && pair[0] == name)
			.Select(pair => pair[1].ToLowerInvariant())
			.FirstOrDefault();
	}

	/// <summary>
	/// The page's URL stands in for the environment variables of the native hosts: <c>?maui-skia-damage=0</c> (redraw
	/// whole frames), <c>?maui-skia-debug-damage=1|verify</c> (tint repainted rectangles, or check every partial frame
	/// against a whole one) and <c>?maui-skia-stats=1</c> (frame counters in the console).
	/// </summary>
	static void ApplyDebugQuery()
	{
		if (QueryValue("maui-skia-damage") is "0" or "false")
			SkiaRenderDebug.DamageTracking = false;
		switch (QueryValue("maui-skia-debug-damage"))
		{
			case "verify":
				SkiaRenderDebug.VerifyDamage = true;
				SkiaRenderDebug.FlashDamage = true;
				break;
			case "1" or "true":
				SkiaRenderDebug.FlashDamage = true;
				break;
		}
		if (QueryValue("maui-skia-stats") is "1" or "true")
			SkiaFrameStats.Enabled = true;
		// ?maui-skia-start-page=conformance: SKIA_START_PAGE for apps that read it (the sample's accessibility fixture).
		if (QueryValue("maui-skia-start-page") is { Length: > 0 } startPage)
			Environment.SetEnvironmentVariable("SKIA_START_PAGE", startPage);
	}

	/// <summary>
	/// Whether the browser's Back button (and mobile browsers' back gesture) steps back through the app: it closes an open
	/// popup or flyout, pops the top modal or pushed page, and leaves the page from the root. Forward is ignored. On by
	/// default; override to return false to leave browser history to the app.
	/// </summary>
	protected internal virtual bool HandlesBrowserBack => true;

	protected override AppTheme InitialSystemTheme => _darkAtStart ? AppTheme.Dark : AppTheme.Light;

	/// <summary>The first window is the page; windows opened after it float inside the page in frames of their own.</summary>
	protected override ISkiaWindowHost CreateWindowHost(IWindow window)
	{
		var page = CurrentHost ?? throw new InvalidOperationException("The page host isn't ready.");
		return page.Root is null ? page : page.AddFramedWindow(window);
	}

	internal void OnSystemTheme(bool dark) => SetSystemTheme(dark ? AppTheme.Dark : AppTheme.Light);

	internal void OnVisibility(bool visible)
	{
		if (visible)
			OnResumed();
		else
			OnStopped();
	}

	/// <summary>The default UI font, served next to the module (the browser gives WebAssembly no system fonts).</summary>
	static readonly string[] DefaultFonts = ["OpenSans-Regular.ttf", "OpenSans-Semibold.ttf"];

	static async Task LoadDefaultFontsAsync()
	{
		foreach (var file in DefaultFonts)
		{
			using var stream = await FetchAsync(SkiaWebJs.ContentPath + "fonts/" + file);
			var typeface = stream is null ? null : SkiaFonts.Load(stream);
			if (typeface is not null)
				SkiaFonts.AddFallback(typeface);
			else
				SkiaWebJs.Log($"[maui-skia] Default font {file} failed to load.");
		}
	}

	/// <summary>Emoji and scripts the bundled fonts lack, drawn by the browser (which has the system's fonts).</summary>
	static SkiaRasterGlyph? RasterizeGlyph(string text, Text.TextStyle style)
	{
		// At least twice the size, so the glyph stays crisp at the device pixel ratio and when zoomed.
		var scale = Math.Max(2, Math.Ceiling(CurrentHost?.Scale ?? 2));
		var color = style.Color;
		var css = $"rgba({color.Red},{color.Green},{color.Blue},{(color.Alpha / 255.0).ToString(System.Globalization.CultureInfo.InvariantCulture)})";
		using var result = SkiaWebJs.RasterizeText(text, style.FontSize * scale, style.FontWeight, style.Italic, css);
		var width = result.GetPropertyAsInt32("width");
		var height = result.GetPropertyAsInt32("height");
		var pixels = result.GetPropertyAsByteArray("data");
		if (pixels is null || width <= 0 || height <= 0)
			return null;
		var info = new SkiaSharp.SKImageInfo(width, height, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul);
		using var data = SkiaSharp.SKData.CreateCopy(pixels);
		var image = SkiaSharp.SKImage.FromPixels(info, data, info.RowBytes);
		if (image is null)
			return null;
		var s = (float)scale;
		return new SkiaRasterGlyph(image, (float)(result.GetPropertyAsDouble("advance") / s), (float)(result.GetPropertyAsDouble("ascent") / s), s);
	}

	static async Task<Stream?> FetchAsync(string path)
	{
		var bytes = await SkiaWebJs.FetchBytes(path) as byte[];
		return bytes is null ? null : new MemoryStream(bytes);
	}
}

/// <summary>The page as the app's one window: the canvas, its renderer, and the input it receives.</summary>
[SupportedOSPlatform("browser")]
public sealed class WebSkiaWindowHost : ISkiaWindowHost, ISkiaNativeViews, ISkiaFullScreenWindowHost
{
	readonly WebSkiaApplication _application;
	IWebRenderer? _renderer;
	Size _size;
	double _ratio = 1;

	internal WebSkiaWindowHost(WebSkiaApplication application)
	{
		_application = application;
		_semantics = new WebSemantics(this);
		using var size = SkiaWebJs.GetSize();
		_size = new Size(size.GetPropertyAsDouble("width"), size.GetPropertyAsDouble("height"));
		_ratio = size.GetPropertyAsDouble("ratio");
	}

	internal SkiaRoot? Root { get; private set; }

	internal WebRenderBackend? Backend => _renderer?.Backend;

	// The backends the page may use, best first: after a GPU path fails mid-flight, the host moves to the ones after it.
	IReadOnlyList<WebRenderBackend> _backends = [WebRenderBackend.Raster];

	internal async Task InitializeRendererAsync(IReadOnlyList<WebRenderBackend> backends)
	{
		_backends = backends;
		foreach (var backend in backends)
		{
			try
			{
				_renderer = backend switch
				{
					WebRenderBackend.WebGpu => await WebGpuRenderer.CreateAsync(),
					WebRenderBackend.WebGl => WebGlRenderer.Create(),
					_ => new RasterRenderer(),
				};
			}
			catch (Exception ex)
			{
				SkiaWebJs.Log($"[maui-skia] {backend} failed to start: {ex.Message}");
				_renderer = null;
			}
			if (_renderer is not null)
				return;
			// A canvas keeps the first context type it was asked for: the next backend needs a fresh one.
			SkiaWebJs.ResetCanvas();
		}
	}

	public void Attach(SkiaRoot root)
	{
		Root = root;
		root.FrameRendered += (_, _) => _semantics.Invalidate();
		if (_application.HandlesBrowserBack)
			AttachHistory(root);
	}

	DrawnBrowserHistory? _history;

	/// <summary>Browser Back steps back through the app (see <see cref="DrawnBrowserHistory"/>); checked after every frame.</summary>
	void AttachHistory(SkiaRoot root)
	{
		_history = new DrawnBrowserHistory(
			() => root.VirtualWindow,
			() =>
			{
				if (!root.OnKeyDown("Escape", SkiaKeyModifiers.None))
					return false;
				root.OnKeyUp("Escape", SkiaKeyModifiers.None);
				return true;
			},
			FlyoutPageHandler.IsSplit,
			SkiaWebJs.HistorySync);
		SkiaWebJs.HistoryInit(_history.OnBrowserBack);
		root.FrameRendered += (_, _) => _history.Update();
	}

	readonly WebSemantics _semantics;

	internal IEnumerable<(SkiaRoot Root, Point Origin)> SemanticRoots()
	{
		if (Root is { } root)
			yield return (root, Point.Zero);
		foreach (var framed in _framed.Where(f => f.Root is not null))
			yield return (framed.Root!, framed.WindowFrame.Location);
	}

	internal void InvalidateSemantics() => _semantics.Invalidate();

	internal void ActivateSemantic(double x, double y)
	{
		var position = new Point(x, y);
		if (FramedAt(position) is { } framed)
		{
			framed.Root?.ActivateAt(new Point(x - framed.WindowFrame.X, y - framed.WindowFrame.Y));
			return;
		}
		Root?.ActivateAt(position);
	}

	/// <summary>An action on an item of the ARIA mirror, by its id (unique across the page's windows).</summary>
	internal bool SemanticAction(string id, string action)
	{
		SkiaSemanticAction? parsed = action switch
		{
			"focus" => SkiaSemanticAction.Focus,
			"increment" => SkiaSemanticAction.Increment,
			"decrement" => SkiaSemanticAction.Decrement,
			"activate" => SkiaSemanticAction.Activate,
			_ => null,
		};
		if (parsed is not { } a)
			return false;
		var done = SemanticRoots().Any(w => SkiaAccessibility.Perform(w.Root, id, a));
		if (done)
			_semantics.Invalidate();
		return done;
	}

	/// <summary>The canvas less what the on-screen keyboard covers: the scene lays out above the keyboard, as on iOS.</summary>
	public Size Size => new(_size.Width, Math.Max(0, _size.Height - _keyboardOverlap));

	public double Scale => _ratio;

	public void RequestFrame() => SkiaWebJs.RequestFrame();

	internal void RenderFrame()
	{
		if (Root is not { } root || _renderer is null)
			return;
		var width = Math.Max(1, (int)Math.Round(_size.Width * _ratio));
		var height = Math.Max(1, (int)Math.Round(_size.Height * _ratio));
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		if (_renderer.Render((canvas, preserved) => Compose(root, canvas, preserved), width, height))
		{
			SkiaFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
			WebSplashScreen.OnFrameDrawn();
			return;
		}

		// The GPU path failed mid-flight (a lost device, an unsupported format, the browser rejecting its commands): fall
		// back for good to the next backend in the list that starts (the CPU, at worst).
		var failed = _renderer.Backend;
		_renderer.Dispose();
		SkiaWebJs.ResetCanvas();
		_renderer = StartFallback(failed);
		SkiaWebJs.Log($"[maui-skia] {failed} failed to draw a frame; drawing with {_renderer.Backend}.");
		root.InvalidateVisual();
		// The failed frame never composed the scene, so the root still counts a frame as requested and ignores new
		// requests: ask the page for the next frame directly, which composes it with the new backend.
		RequestFrame();
	}

	// The backends after the failed one that start without waiting (WebGPU's start is asynchronous, and it is only ever
	// first), ending with the CPU, which always does.
	IWebRenderer StartFallback(WebRenderBackend failed)
	{
		var next = _backends
			.SkipWhile(b => b != failed)
			.Skip(1)
			.Where(b => b == WebRenderBackend.WebGl);
		foreach (var backend in next)
		{
			try
			{
				if (WebGlRenderer.Create() is { } gl)
					return gl;
			}
			catch (Exception ex)
			{
				SkiaWebJs.Log($"[maui-skia] {backend} failed to start: {ex.Message}");
			}
			SkiaWebJs.ResetCanvas();
		}
		return new RasterRenderer();
	}

	// ── Framed windows ──────────────────────────────────────────────────────

	readonly List<WebFramedWindowHost> _framed = new();
	WebFramedWindowHost? _active;
	readonly Dictionary<long, object> _pointerTargets = new();

	internal WebFramedWindowHost AddFramedWindow(IWindow window)
	{
		var offset = 40 * (_framed.Count + 1);
		var width = window.Width > 0 && double.IsFinite(window.Width) ? window.Width : 480;
		var height = window.Height > 0 && double.IsFinite(window.Height) ? window.Height : 360;
		var x = window.X > 0 && double.IsFinite(window.X) ? window.X : 80 + offset;
		var y = window.Y > 0 && double.IsFinite(window.Y) ? window.Y : 60 + offset;
		var framed = new WebFramedWindowHost(this, window, new Rect(x, y, width, height + WebFramedWindowHost.TitleHeight));
		_framed.Add(framed);
		_active = framed;
		RequestFrame();
		return framed;
	}

	internal void RemoveFramedWindow(WebFramedWindowHost framed)
	{
		_framed.Remove(framed);
		if (_active == framed)
			_active = _framed.LastOrDefault();
		RequestFrame();
	}

	internal void BringToFront(WebFramedWindowHost framed)
	{
		_framed.Remove(framed);
		_framed.Add(framed);
		_active = framed;
		if (framed.Root is { } root)
			_application.OnWindowActivated(root);
		RequestFrame();
	}

	bool _framedDrawn;

	SkiaFrameDamage Compose(SkiaRoot root, SkiaSharp.SKCanvas canvas, bool preserved)
	{
		// Framed windows are drawn over the page's frame in the same surface, so while any is open (and for the frame
		// after the last one closes) every frame is whole: partial repaints would leave their old pixels behind.
		var framedNow = _framed.Count > 0;
		var damage = root.RenderFrameRetained(canvas, preserved && !framedNow && !_framedDrawn);
		_framedDrawn = framedNow;
		foreach (var framed in _framed.ToList())
			framed.Draw(canvas, _ratio, framed == _active);
		return damage;
	}

	WebFramedWindowHost? FramedAt(Point p) => Enumerable.Reverse(_framed).FirstOrDefault(f => f.Frame.Contains(p));

	internal void OnResized(double width, double height, double ratio)
	{
		var shrank = height < _size.Height;
		_size = new Size(width, height);
		_ratio = ratio;
		Root?.OnHostResized();
		foreach (var framed in _framed)
			framed.Root?.OnHostResized();
		// A keyboard that resizes the page (Android with interactive-widget=resizes-content) shrinks the canvas itself.
		if (shrank)
			Root?.RevealTextInput();
	}

	// ── On-screen keyboard ──────────────────────────────────────────────────

	double _keyboardOverlap;
	SkiaView? _textInputTarget;

	/// <summary>
	/// The on-screen keyboard came up, moved or went down (the visual viewport, which it shrinks, says how much of the
	/// canvas it covers). The scene lays out in what's left and the field being edited scrolls into view.
	/// </summary>
	internal void OnKeyboardOverlap(double overlap)
	{
		if (Math.Abs(overlap - _keyboardOverlap) < 0.5)
			return;
		_keyboardOverlap = Math.Max(0, overlap);
		Root?.OnHostResized();
		if (_keyboardOverlap > 0)
			Root?.RevealTextInput();
	}

	internal bool OnPointer(int kind, int id, double x, double y, int device, int buttons, int modifiers)
	{
		if (Root is not { } root)
			return false;
		var position = new Point(x, y);
		var pointerDevice = (SkiaPointerDevice)device;
		var pointerButtons = (SkiaPointerButtons)buttons;
		var mods = (SkiaKeyModifiers)modifiers;

		// A press picks the window under it (and keeps it for the rest of the gesture); hover goes to the window under the pointer.
		object target = _pointerTargets.TryGetValue(id, out var captured) ? captured : (object?)FramedAt(position) ?? root;
		if (kind == 0)
		{
			_pointerTargets[id] = target;
			if (target is WebFramedWindowHost framed)
				BringToFront(framed);
			else if (_active is not null)
			{
				_active = null;
				_application.OnWindowActivated(root);
			}
		}
		if (kind is 2 or 3)
			_pointerTargets.Remove(id);

		if (target is WebFramedWindowHost window)
			return window.OnPointer(kind, id, position, pointerDevice, pointerButtons, mods);
		return Dispatch(root, kind, id, position, pointerDevice, pointerButtons, mods);
	}

	internal static bool Dispatch(SkiaRoot root, int kind, long id, Point position, SkiaPointerDevice device, SkiaPointerButtons buttons, SkiaKeyModifiers mods)
	{
		switch (kind)
		{
			case 0:
				return root.OnPointerPressed(id, position, device, buttons, mods);
			case 1:
				return root.OnPointerMoved(id, position, device, buttons, mods);
			case 2:
				return root.OnPointerReleased(id, position, device, buttons, mods);
			case 3:
				root.OnPointerCanceled(id);
				return true;
			default:
				root.OnPointerExitedWindow();
				return false;
		}
	}

	internal bool OnWheel(double x, double y, double deltaX, double deltaY, SkiaKeyModifiers modifiers, bool precise)
	{
		var position = new Point(x, y);
		if (FramedAt(position) is { } framed)
			return framed.OnWheel(position, new Vector2(deltaX, deltaY), modifiers, precise);
		return Root?.OnPointerWheel(position, new Vector2(deltaX, deltaY), modifiers, precise) ?? false;
	}

	// ── Drags from outside the page ─────────────────────────────────────────

	SkiaExternalDrag? _externalDrag;
	SkiaRoot? _externalDragRoot;

	/// <summary>
	/// The drag for the window under <paramref name="position"/> (canvas CSS pixels, the page's DIPs), a framed one or
	/// the page's own, and the point in that window. Crossing into another window leaves the last one first.
	/// </summary>
	(SkiaExternalDrag? Drag, Point Window) ExternalDragAt(Point position)
	{
		var framed = FramedAt(position);
		var root = framed is null ? Root : framed.Root;
		var window = framed?.ToWindow(position) ?? position;
		if (root != _externalDragRoot)
		{
			_externalDrag?.Leave();
			_externalDrag = root is null ? null : new SkiaExternalDrag(root);
			_externalDragRoot = root;
		}
		return (_externalDrag, window);
	}

	/// <summary>A drag from outside the page moved over the canvas: the operation the view under it accepts.</summary>
	internal Microsoft.Maui.Controls.DataPackageOperation OnExternalDragOver(double x, double y)
	{
		var (drag, window) = ExternalDragAt(new Point(x, y));
		return drag?.Over(window) ?? Microsoft.Maui.Controls.DataPackageOperation.None;
	}

	/// <summary>The drag left the canvas, or the user canceled it.</summary>
	internal void OnExternalDragLeave()
	{
		_externalDrag?.Leave();
		_externalDrag = null;
		_externalDragRoot = null;
	}

	/// <summary>Dropped on the canvas: <paramref name="json"/> is what the page read (<see cref="DrawnWebDrop"/>).</summary>
	internal async void OnExternalDrop(double x, double y, string? json)
	{
		try
		{
			var (drag, window) = ExternalDragAt(new Point(x, y));
			_externalDrag = null;
			_externalDragRoot = null;
			if (drag is null)
				return;
			var dropped = DrawnWebDrop.Parse(json);
			var files = dropped.Files
				.Select(f => new SkiaDroppedFile(f.Name, f.Type, f.Size, null, DrawnWebDrop.Opener(f.Id, SkiaWebJs.ReadDroppedFile, SkiaWebJs.CopyDroppedFile)))
				.ToList();
			await drag.Drop(window, dropped.Text, files);
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("drop", ex);
		}
	}

	internal bool OnKey(bool down, string key, string? code, SkiaKeyModifiers modifiers, bool repeat)
	{
		var root = _active?.Root ?? Root;
		if (root is null)
			return false;
		return down ? root.OnKeyDown(key, modifiers, repeat, code) : root.OnKeyUp(key, modifiers, code);
	}

	internal void OnWindowFocus(bool focused)
	{
		if (Root is not { } root)
			return;
		if (focused)
			_application.OnWindowActivated(root);
		else
			_application.OnWindowDeactivated(root);
	}

	public void SetCursor(SkiaCursor cursor) => SkiaWebJs.SetCursor(cursor switch
	{
		SkiaCursor.Hand => "pointer",
		SkiaCursor.IBeam => "text",
		SkiaCursor.Move => "move",
		SkiaCursor.ResizeHorizontal => "ew-resize",
		SkiaCursor.ResizeVertical => "ns-resize",
		SkiaCursor.NotAllowed => "not-allowed",
		_ => "default",
	});

	public void SetTitle(string? title) => SkiaWebJs.SetTitle(title);

	// ── Fullscreen: the Fullscreen API on the page's host element (Esc or the browser's UI leave it too) ──

	bool _fullScreen;

	public bool IsFullScreen => _fullScreen;

	public event EventHandler? FullScreenChanged;

	public void SetFullScreen(bool fullScreen) => SkiaWebJs.SetFullScreen(fullScreen);

	internal void OnFullScreen(bool fullScreen)
	{
		if (fullScreen == _fullScreen)
			return;
		_fullScreen = fullScreen;
		FullScreenChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// The text before the caret (its last 200 characters) the hidden textarea holds, so the on-screen keyboard's
	/// capitalization and corrections see where a sentence or word starts. None for a password (the state has no text).
	/// </summary>
	static string TextBeforeCaret(SkiaTextInputState state)
	{
		var end = Math.Clamp(state.SelectionStart, 0, state.Text.Length);
		var start = Math.Max(0, end - 200);
		if (start > 0 && char.IsLowSurrogate(state.Text[start]))
			start++;
		return state.Text[start..end];
	}

	public void UpdateTextInput(SkiaTextInputState? state)
	{
		if (_active is not null && state is null)
			return;
		if (state is null)
		{
			_textInputTarget = null;
			SkiaWebJs.HideTextInput();
			return;
		}
		// Focus moved to another field while the keyboard is up (its size won't change): reveal that one, after this
		// update (revealing updates the text input again).
		var target = (_active?.Root ?? Root)?.FocusedView;
		if (target != _textInputTarget)
		{
			_textInputTarget = target;
			if (_keyboardOverlap > 0 && _active is null)
				Dispatcher.GetForCurrentThread()?.Dispatch(() => Root?.RevealTextInput());
		}
		var keyboard = state.Keyboard;
		var mode = keyboard == Keyboard.Numeric ? 2
			: keyboard == Keyboard.Telephone ? 3
			: keyboard == Keyboard.Email ? 4
			: keyboard == Keyboard.Url ? 5
			: 0;
		SkiaWebJs.ShowTextInput(state.CaretBounds.X, state.CaretBounds.Y, state.CaretBounds.Height, mode, state.IsMultiline, (int)state.ContentKind, (int)state.ReturnType,
			SkiaTextInputTraits.Capitalization(state) switch
			{
				SkiaTextCapitalization.Characters => "characters",
				SkiaTextCapitalization.Words => "words",
				SkiaTextCapitalization.Sentences => "sentences",
				_ => "off",
			},
			SkiaTextInputTraits.Suggests(state), TextBeforeCaret(state));
	}

	public ISkiaClipboard Clipboard { get; } = new WebClipboard();

	/// <summary>Web content in iframes over the canvas.</summary>
	public ISkiaWebView? CreateWebView() => new WebViewFrame();

	public ISkiaHybridWebView? CreateHybridWebView() => new WebHybridFrame();

	/// <summary>The page can't close itself.</summary>
	public void Close()
	{
	}
}

/// <summary>The async Clipboard API; pasting goes through the browser's paste event on the hidden text input.</summary>
[SupportedOSPlatform("browser")]
sealed class WebClipboard : IBrowserClipboard
{
	public Task<string?> GetTextAsync() => SkiaWebJs.ReadClipboard();

	public Task SetTextAsync(string? text)
	{
		SkiaWebJs.WriteClipboard(text ?? "");
		return Task.CompletedTask;
	}
}

[SupportedOSPlatform("browser")]
public static class WebSkiaAppHostBuilderExtensions
{
	/// <summary>
	/// Configures MAUI to draw the app with Skia into a canvas. Use instead of <c>UseMauiApp</c>. The app is created by
	/// <paramref name="createApp"/> (no reflection: nothing is activated by type).
	/// </summary>
	// The annotation is MAUI's own on UseMauiApp<TApp>: it only tells the trimmer to keep TApp's constructors.
	public static MauiAppBuilder UseMauiAppSkiaWeb<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp)
		where TApp : class, IApplication
	{
		builder.UseMauiApp(createApp);
		builder.ConfigureSkiaBackend();
		builder.Services.TryAddSingleton<IAppInfo>(static _ => new WebSkiaAppInfo());
		// Announcements go through the window's accessibility mirror, and through Platform.Maui.Web.Essentials' aria-live
		// region (registered under this key) when no window has one. Registered first, so UseWebEssentials keeps it.
		builder.Services.TryAddSingleton<Microsoft.Maui.Accessibility.ISemanticScreenReader>(static sp =>
			new Microsoft.Maui.Platform.Skia.SkiaSemanticScreenReader(sp.GetKeyedService<Microsoft.Maui.Accessibility.ISemanticScreenReader>("Platform.Maui.Web.Essentials")));
		// Video players for control adapters (Shiny MediaElement): <video> elements drawn as textures in the scene.
		builder.Services.TryAddSingleton<Microsoft.Maui.Platform.Skia.Media.ISkiaMediaPlatform>(static _ => new Media.WebMediaPlatform());
		builder.Services.AddSingleton<IDispatcherProvider>(static _ => new WebSkiaDispatcherProvider());
		builder.Services.AddScoped(svc =>
		{
			DispatcherProvider.SetCurrent(svc.GetRequiredService<IDispatcherProvider>());
			return Dispatcher.GetForCurrentThread()!;
		});
		builder.Services.RemoveAll<ITicker>();
		builder.Services.AddSingleton<ITicker>(static _ => new WebSkiaTicker());
		return builder;
	}
}

[SupportedOSPlatform("browser")]
sealed class WebSkiaDispatcherProvider : IDispatcherProvider
{
	static readonly WebSkiaDispatcher Instance = new();

	// One thread on WebAssembly: the dispatcher is always the current thread's.
	public IDispatcher? GetForCurrentThread() => Instance;
}

[SupportedOSPlatform("browser")]
sealed class WebSkiaDispatcher : IDispatcher
{
	public bool IsDispatchRequired => false;

	public bool Dispatch(Action action) => DispatchDelayed(TimeSpan.Zero, action);

	public bool DispatchDelayed(TimeSpan delay, Action action)
	{
		SkiaWebJs.SetTimer(() => Run(action), (int)Math.Max(0, delay.TotalMilliseconds));
		return true;
	}

	public IDispatcherTimer CreateTimer() => new WebSkiaDispatcherTimer();

	internal static void Run(Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("dispatched action", ex);
		}
	}
}

[SupportedOSPlatform("browser")]
sealed class WebSkiaDispatcherTimer : IDispatcherTimer
{
	int _id = -1;

	public TimeSpan Interval { get; set; } = TimeSpan.FromMilliseconds(16);
	public bool IsRepeating { get; set; } = true;
	public bool IsRunning => _id >= 0;
	public event EventHandler? Tick;

	public void Start()
	{
		Stop();
		Arm();
	}

	void Arm() => _id = SkiaWebJs.SetTimer(OnTimer, (int)Math.Max(0, Interval.TotalMilliseconds));

	void OnTimer()
	{
		_id = -1;
		if (IsRepeating)
			Arm();
		WebSkiaDispatcher.Run(() => Tick?.Invoke(this, EventArgs.Empty));
	}

	public void Stop()
	{
		if (_id >= 0)
			SkiaWebJs.ClearTimer(_id);
		_id = -1;
	}
}

/// <summary>MAUI animations, stepped by a 16ms timer (requestAnimationFrame drives drawing).</summary>
[SupportedOSPlatform("browser")]
sealed class WebSkiaTicker : SkiaTicker
{
	readonly WebSkiaDispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };

	public WebSkiaTicker() => _timer.Tick += (_, _) => Fire?.Invoke();

	public override bool IsRunning => _timer.IsRunning;

	public override void Start() => _timer.Start();

	public override void Stop() => _timer.Stop();
}

/// <summary>
/// The app's identity from MSBuild (ApplicationTitle, ApplicationId, ApplicationDisplayVersion, ApplicationVersion),
/// passed through runtimeconfig.json by buildTransitive/Platform.Maui.Skia.Web.targets: no assembly attributes.
/// </summary>
[SupportedOSPlatform("browser")]
sealed class WebSkiaAppInfo : IAppInfo
{
	static string? Setting(string name) => AppContext.GetData("Platform.Maui.Skia." + name) as string is { Length: > 0 } value ? value : null;

	public string PackageName => Setting("ApplicationId") ?? "app";
	public string Name => Setting("ApplicationTitle") ?? "App";
	public string VersionString => Setting("ApplicationDisplayVersion") ?? "1.0";
	public Version Version => Version.TryParse(Setting("ApplicationDisplayVersion"), out var v) ? v : new Version(1, 0);
	public string BuildString => Setting("ApplicationVersion") ?? "1";
	public AppTheme RequestedTheme => SkiaTheme.SystemTheme;
	public AppPackagingModel PackagingModel => AppPackagingModel.Unpackaged;
	public LayoutDirection RequestedLayoutDirection => LayoutDirection.LeftToRight;
	public void ShowSettingsUI()
	{
	}
}
