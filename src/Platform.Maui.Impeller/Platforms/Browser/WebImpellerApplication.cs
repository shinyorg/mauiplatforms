using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Animations;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Hosting;
using Microsoft.Maui.Platform.Impeller.Web.Interop;
using Microsoft.Maui.Platform.Impeller.Handlers;
using Microsoft.Maui.Platform.Drawn.Web;

namespace Microsoft.Maui.Platform.Impeller.Web;

/// <summary>
/// Entry point for a Impeller-drawn MAUI app in the browser. Subclass it, return your MauiApp from CreateMauiApp, and
/// await <see cref="RunAsync"/> from Main. The page needs no markup: the module creates the canvas.
/// </summary>
[SupportedOSPlatform("browser")]
public abstract class WebImpellerApplication : ImpellerMauiApplication
{
	internal static new WebImpellerApplication? Current { get; private set; }

	internal static WebImpellerWindowHost? CurrentHost { get; private set; }

	/// <summary>CSS selector of the element to fill. Defaults to the document body.</summary>
	protected virtual string? HostElementSelector => null;

	/// <summary>The GPU paths to try, best first: Impeller on the web is WebGL2.</summary>
	protected virtual IReadOnlyList<WebRenderBackend> PreferredBackends => [WebRenderBackend.WebGl];

	/// <summary>The backend drawing the page, once started.</summary>
	public WebRenderBackend? Backend => CurrentHost?.Backend;

	bool _darkAtStart;

	/// <summary>Starts MAUI. The returned task completes once the first window is displayed.</summary>
	public async Task RunAsync()
	{
		Current = this;
		var baseUri = JSHost.GlobalThis.GetPropertyAsJSObject("document")?.GetPropertyAsString("baseURI") ?? "/";
		await JSHost.ImportAsync(ImpellerWebJs.Module, new Uri(new Uri(baseUri), ImpellerWebJs.ModulePath).ToString());
		_darkAtStart = await ImpellerWebJs.Init(HostElementSelector, JSHost.DotnetInstance);
		WebSplashScreen.OnModuleLoaded();
		ImpellerPlatform.IsApple = ImpellerWebJs.IsApplePlatform();

		await LoadDefaultFontsAsync();
		ImpellerFonts.AssetLoader = FetchAsync;
		ImpellerImages.AssetLoader = FetchAsync;
		ImpellerFonts.GlyphRasterizer = RasterizeGlyph;
		// Images are decoded by the browser (createImageBitmap): the wasm build carries no image codecs.
		ImpellerImaging.AsyncDecoder = DecodeImageAsync;

		var host = new WebImpellerWindowHost(this);
		CurrentHost = host;
		ApplyDebugQuery();
		await host.InitializeRendererAsync(PreferredBackends);
		ImpellerWebJs.Log($"[maui-impeller] Drawing with {host.Backend}.");

		StartMaui();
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
	/// The page's URL stands in for the environment variables of the native hosts: <c>?maui-impeller-damage=0</c> (redraw
	/// whole frames), <c>?maui-impeller-layer-aa=0</c> (draw without the antialiasing layer, to compare),
	/// <c>?maui-impeller-debug-damage=1|verify</c> (tint repainted rectangles, or check every partial frame
	/// against a whole one) and <c>?maui-impeller-stats=1</c> (frame counters in the console).
	/// </summary>
	static void ApplyDebugQuery()
	{
		if (QueryValue("maui-impeller-damage") is "0" or "false")
			ImpellerRenderDebug.DamageTracking = false;
		if (QueryValue("maui-impeller-layer-aa") is "0" or "false")
			ImpellerRenderDebug.LayerAntialiasing = false;
		switch (QueryValue("maui-impeller-debug-damage"))
		{
			case "verify":
				ImpellerRenderDebug.VerifyDamage = true;
				ImpellerRenderDebug.FlashDamage = true;
				break;
			case "1" or "true":
				ImpellerRenderDebug.FlashDamage = true;
				break;
		}
		if (QueryValue("maui-impeller-stats") is "1" or "true")
			ImpellerFrameStats.Enabled = true;
		// ?maui-impeller-start-page=conformance: IMPELLER_START_PAGE for apps that read it (the sample's accessibility fixture).
		if (QueryValue("maui-impeller-start-page") is { Length: > 0 } startPage)
			Environment.SetEnvironmentVariable("IMPELLER_START_PAGE", startPage);
		// ?maui-impeller-page=Shapes: IMPELLER_PAGE for apps that read it (a page to open at launch; case kept).
		if (RawQueryValue("maui-impeller-page") is { Length: > 0 } page)
			Environment.SetEnvironmentVariable("IMPELLER_PAGE", page);
	}

	static string? RawQueryValue(string name)
	{
		var query = JSHost.GlobalThis.GetPropertyAsJSObject("location")?.GetPropertyAsString("search") ?? "";
		return query.TrimStart('?').Split('&')
			.Select(pair => pair.Split('=', 2))
			.Where(pair => pair.Length == 2 && pair[0] == name)
			.Select(pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')))
			.FirstOrDefault();
	}

	/// <summary>
	/// Whether the browser's Back button (and mobile browsers' back gesture) steps back through the app: it closes an open
	/// popup or flyout, pops the top modal or pushed page, and leaves the page from the root. Forward is ignored. On by
	/// default; override to return false to leave browser history to the app.
	/// </summary>
	protected internal virtual bool HandlesBrowserBack => true;

	protected override AppTheme InitialSystemTheme => _darkAtStart ? AppTheme.Dark : AppTheme.Light;

	/// <summary>The first window is the page; windows opened after it float inside the page in frames of their own.</summary>
	protected override IImpellerWindowHost CreateWindowHost(IWindow window)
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
			using var stream = await FetchAsync(ImpellerWebJs.ContentPath + "fonts/" + file);
			var typeface = stream is null ? null : ImpellerFonts.Load(stream);
			if (typeface is not null)
				ImpellerFonts.AddFallback(typeface);
			else
				ImpellerWebJs.Log($"[maui-impeller] Default font {file} failed to load.");
		}
	}

	/// <summary>Emoji and scripts the bundled fonts lack, drawn by the browser (which has the system's fonts).</summary>
	/// <summary>An image decoded by the browser, premultiplied; null when the browser can't read it.</summary>
	static async Task<RenderBitmap?> DecodeImageAsync(byte[] data)
	{
		if (await ImpellerWebJs.DecodeImage(new ArraySegment<byte>(data)) is not byte[] decoded || decoded.Length < 8)
			return null;
		var width = BitConverter.ToInt32(decoded, 0);
		var height = BitConverter.ToInt32(decoded, 4);
		if (width <= 0 || height <= 0 || decoded.Length < 8 + width * height * 4)
			return null;
		var pixels = decoded.AsSpan(8, width * height * 4).ToArray();
		RenderBitmap.Premultiply(pixels);
		return new RenderBitmap(width, height, pixels);
	}

	static ImpellerRasterGlyph? RasterizeGlyph(string text, Text.TextStyle style)
	{
		// At least twice the size, so the glyph stays crisp at the device pixel ratio and when zoomed.
		var scale = Math.Max(2, Math.Ceiling(CurrentHost?.Scale ?? 2));
		var color = style.Color;
		var css = $"rgba({color.Red},{color.Green},{color.Blue},{(color.Alpha / 255.0).ToString(System.Globalization.CultureInfo.InvariantCulture)})";
		using var result = ImpellerWebJs.RasterizeText(text, style.FontSize * scale, style.FontWeight, style.Italic, css);
		var width = result.GetPropertyAsInt32("width");
		var height = result.GetPropertyAsInt32("height");
		var pixels = result.GetPropertyAsByteArray("data");
		if (pixels is null || width <= 0 || height <= 0)
			return null;
		// The 2D canvas' pixels are unpremultiplied RGBA; textures are premultiplied.
		RenderBitmap.Premultiply(pixels);
		var image = RenderImage.FromPixels(width, height, pixels);
		var s = (float)scale;
		return new ImpellerRasterGlyph(image, (float)(result.GetPropertyAsDouble("advance") / s), (float)(result.GetPropertyAsDouble("ascent") / s), s);
	}

	static async Task<Stream?> FetchAsync(string path)
	{
		var bytes = await ImpellerWebJs.FetchBytes(path) as byte[];
		return bytes is null ? null : new MemoryStream(bytes);
	}
}

/// <summary>The page as the app's one window: the canvas, its renderer, and the input it receives.</summary>
[SupportedOSPlatform("browser")]
public sealed class WebImpellerWindowHost : IImpellerWindowHost, IImpellerNativeViews, IImpellerFullScreenWindowHost
{
	readonly WebImpellerApplication _application;
	IWebRenderer? _renderer;
	Size _size;
	double _ratio = 1;

	internal WebImpellerWindowHost(WebImpellerApplication application)
	{
		_application = application;
		_semantics = new WebSemantics(this);
		using var size = ImpellerWebJs.GetSize();
		_size = new Size(size.GetPropertyAsDouble("width"), size.GetPropertyAsDouble("height"));
		_ratio = size.GetPropertyAsDouble("ratio");
	}

	internal ImpellerRoot? Root { get; private set; }

	internal WebRenderBackend? Backend => _renderer?.Backend;

	internal Task InitializeRendererAsync(IReadOnlyList<WebRenderBackend> backends)
	{
		foreach (var backend in backends)
		{
			try
			{
				_renderer = backend switch
				{
					_ => WebGlRenderer.Create(),
				};
			}
			catch (Exception ex)
			{
				ImpellerWebJs.Log($"[maui-impeller] {backend} failed to start: {ex.Message}");
				_renderer = null;
			}
			if (_renderer is not null)
				return Task.CompletedTask;
			// A canvas keeps the first context type it was asked for: the next backend needs a fresh one.
			ImpellerWebJs.ResetCanvas();
		}
		ImpellerWebJs.Log("[maui-impeller] WebGL2 is unavailable in this browser: nothing can be drawn.");
		return Task.CompletedTask;
	}

	public void Attach(ImpellerRoot root)
	{
		Root = root;
		root.FrameRendered += (_, _) => _semantics.Invalidate();
		if (_application.HandlesBrowserBack)
			AttachHistory(root);
	}

	DrawnBrowserHistory? _history;

	/// <summary>Browser Back steps back through the app (see <see cref="DrawnBrowserHistory"/>); checked after every frame.</summary>
	void AttachHistory(ImpellerRoot root)
	{
		_history = new DrawnBrowserHistory(
			() => root.VirtualWindow,
			() =>
			{
				if (!root.OnKeyDown("Escape", ImpellerKeyModifiers.None))
					return false;
				root.OnKeyUp("Escape", ImpellerKeyModifiers.None);
				return true;
			},
			FlyoutPageHandler.IsSplit,
			ImpellerWebJs.HistorySync);
		ImpellerWebJs.HistoryInit(_history.OnBrowserBack);
		root.FrameRendered += (_, _) => _history.Update();
	}

	readonly WebSemantics _semantics;

	internal IEnumerable<(ImpellerRoot Root, Point Origin)> SemanticRoots()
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
		ImpellerSemanticAction? parsed = action switch
		{
			"focus" => ImpellerSemanticAction.Focus,
			"increment" => ImpellerSemanticAction.Increment,
			"decrement" => ImpellerSemanticAction.Decrement,
			"activate" => ImpellerSemanticAction.Activate,
			_ => null,
		};
		if (parsed is not { } a)
			return false;
		var done = SemanticRoots().Any(w => ImpellerAccessibility.Perform(w.Root, id, a));
		if (done)
			_semantics.Invalidate();
		return done;
	}

	/// <summary>The canvas less what the on-screen keyboard covers: the scene lays out above the keyboard, as on iOS.</summary>
	public Size Size => new(_size.Width, Math.Max(0, _size.Height - _keyboardOverlap));

	public double Scale => _ratio;

	public void RequestFrame() => ImpellerWebJs.RequestFrame();

	internal void RenderFrame()
	{
		if (Root is not { } root || _renderer is null)
			return;
		var width = Math.Max(1, (int)Math.Round(_size.Width * _ratio));
		var height = Math.Max(1, (int)Math.Round(_size.Height * _ratio));
		var started = System.Diagnostics.Stopwatch.GetTimestamp();
		if (_renderer.Render((canvas, preserved) => Compose(root, canvas, preserved), width, height))
		{
			ImpellerFrameStats.RecordHostFrame(root, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
			WebSplashScreen.OnFrameDrawn();
			return;
		}

		// The GPU path failed (a lost context): report it once; the next frame tries again.
		ImpellerWebJs.Log($"[maui-impeller] {_renderer.Backend} failed to draw a frame.");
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

	ImpellerFrameDamage Compose(ImpellerRoot root, ImpellerCanvas canvas, bool preserved)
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
	ImpellerView? _textInputTarget;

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
		var pointerDevice = (ImpellerPointerDevice)device;
		var pointerButtons = (ImpellerPointerButtons)buttons;
		var mods = (ImpellerKeyModifiers)modifiers;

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

	internal static bool Dispatch(ImpellerRoot root, int kind, long id, Point position, ImpellerPointerDevice device, ImpellerPointerButtons buttons, ImpellerKeyModifiers mods)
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

	internal bool OnWheel(double x, double y, double deltaX, double deltaY, ImpellerKeyModifiers modifiers, bool precise)
	{
		var position = new Point(x, y);
		if (FramedAt(position) is { } framed)
			return framed.OnWheel(position, new Vector2(deltaX, deltaY), modifiers, precise);
		return Root?.OnPointerWheel(position, new Vector2(deltaX, deltaY), modifiers, precise) ?? false;
	}

	// ── Drags from outside the page ─────────────────────────────────────────

	ImpellerExternalDrag? _externalDrag;
	ImpellerRoot? _externalDragRoot;

	/// <summary>
	/// The drag for the window under <paramref name="position"/> (canvas CSS pixels, the page's DIPs), a framed one or
	/// the page's own, and the point in that window. Crossing into another window leaves the last one first.
	/// </summary>
	(ImpellerExternalDrag? Drag, Point Window) ExternalDragAt(Point position)
	{
		var framed = FramedAt(position);
		var root = framed is null ? Root : framed.Root;
		var window = framed?.ToWindow(position) ?? position;
		if (root != _externalDragRoot)
		{
			_externalDrag?.Leave();
			_externalDrag = root is null ? null : new ImpellerExternalDrag(root);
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
				.Select(f => new ImpellerDroppedFile(f.Name, f.Type, f.Size, null, DrawnWebDrop.Opener(f.Id, ImpellerWebJs.ReadDroppedFile, ImpellerWebJs.CopyDroppedFile)))
				.ToList();
			await drag.Drop(window, dropped.Text, files);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("drop", ex);
		}
	}

	internal bool OnKey(bool down, string key, string? code, ImpellerKeyModifiers modifiers, bool repeat)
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

	public void SetCursor(ImpellerCursor cursor) => ImpellerWebJs.SetCursor(cursor switch
	{
		ImpellerCursor.Hand => "pointer",
		ImpellerCursor.IBeam => "text",
		ImpellerCursor.Move => "move",
		ImpellerCursor.ResizeHorizontal => "ew-resize",
		ImpellerCursor.ResizeVertical => "ns-resize",
		ImpellerCursor.NotAllowed => "not-allowed",
		_ => "default",
	});

	public void SetTitle(string? title) => ImpellerWebJs.SetTitle(title);

	// ── Fullscreen: the Fullscreen API on the page's host element (Esc or the browser's UI leave it too) ──

	bool _fullScreen;

	public bool IsFullScreen => _fullScreen;

	public event EventHandler? FullScreenChanged;

	public void SetFullScreen(bool fullScreen) => ImpellerWebJs.SetFullScreen(fullScreen);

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
	static string TextBeforeCaret(ImpellerTextInputState state)
	{
		var end = Math.Clamp(state.SelectionStart, 0, state.Text.Length);
		var start = Math.Max(0, end - 200);
		if (start > 0 && char.IsLowSurrogate(state.Text[start]))
			start++;
		return state.Text[start..end];
	}

	public void UpdateTextInput(ImpellerTextInputState? state)
	{
		if (_active is not null && state is null)
			return;
		if (state is null)
		{
			_textInputTarget = null;
			ImpellerWebJs.HideTextInput();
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
		ImpellerWebJs.ShowTextInput(state.CaretBounds.X, state.CaretBounds.Y, state.CaretBounds.Height, mode, state.IsMultiline, (int)state.ContentKind, (int)state.ReturnType,
			ImpellerTextInputTraits.Capitalization(state) switch
			{
				ImpellerTextCapitalization.Characters => "characters",
				ImpellerTextCapitalization.Words => "words",
				ImpellerTextCapitalization.Sentences => "sentences",
				_ => "off",
			},
			ImpellerTextInputTraits.Suggests(state), TextBeforeCaret(state));
	}

	public IImpellerClipboard Clipboard { get; } = new WebClipboard();

	/// <summary>Web content in iframes over the canvas.</summary>
	public IImpellerWebView? CreateWebView() => new WebViewFrame();

	public IImpellerHybridWebView? CreateHybridWebView() => new WebHybridFrame();

	/// <summary>An HTML element (a JSObject) floated over the canvas where its node is.</summary>
	public IImpellerNativeView? CreatePlatformView(object platformView)
		=> platformView is JSObject element ? new WebAdoptedElement(element) : null;

	/// <summary>The page can't close itself.</summary>
	public void Close()
	{
	}
}

/// <summary>The async Clipboard API; pasting goes through the browser's paste event on the hidden text input.</summary>
[SupportedOSPlatform("browser")]
sealed class WebClipboard : IBrowserClipboard
{
	public Task<string?> GetTextAsync() => ImpellerWebJs.ReadClipboard();

	public Task SetTextAsync(string? text)
	{
		ImpellerWebJs.WriteClipboard(text ?? "");
		return Task.CompletedTask;
	}
}

[SupportedOSPlatform("browser")]
public static class WebImpellerAppHostBuilderExtensions
{
	/// <summary>
	/// Configures MAUI to draw the app with Impeller into a canvas. Use instead of <c>UseMauiApp</c>. The app is created by
	/// <paramref name="createApp"/> (no reflection: nothing is activated by type).
	/// </summary>
	// The annotation is MAUI's own on UseMauiApp<TApp>: it only tells the trimmer to keep TApp's constructors.
	public static MauiAppBuilder UseMauiAppImpellerWeb<[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicConstructors)] TApp>(this MauiAppBuilder builder, Func<IServiceProvider, TApp> createApp)
		where TApp : class, IApplication
	{
		builder.UseMauiApp(createApp);
		builder.ConfigureImpellerBackend();
		builder.Services.TryAddSingleton<IAppInfo>(static _ => new WebImpellerAppInfo());
		// Announcements go through the window's accessibility mirror, and through Platform.Maui.Web.Essentials' aria-live
		// region (registered under this key) when no window has one. Registered first, so UseWebEssentials keeps it.
		builder.Services.TryAddSingleton<Microsoft.Maui.Accessibility.ISemanticScreenReader>(static sp =>
			new Microsoft.Maui.Platform.Impeller.ImpellerSemanticScreenReader(sp.GetKeyedService<Microsoft.Maui.Accessibility.ISemanticScreenReader>("Platform.Maui.Web.Essentials")));
		// Video players for control adapters (Shiny MediaElement): <video> elements drawn as textures in the scene.
		builder.Services.TryAddSingleton<Microsoft.Maui.Platform.Impeller.Media.IImpellerMediaPlatform>(static _ => new Media.WebMediaPlatform());
		builder.Services.AddSingleton<IDispatcherProvider>(static _ => new WebImpellerDispatcherProvider());
		builder.Services.AddScoped(svc =>
		{
			DispatcherProvider.SetCurrent(svc.GetRequiredService<IDispatcherProvider>());
			return Dispatcher.GetForCurrentThread()!;
		});
		builder.Services.RemoveAll<ITicker>();
		builder.Services.AddSingleton<ITicker>(static _ => new WebImpellerTicker());
		return builder;
	}
}

[SupportedOSPlatform("browser")]
sealed class WebImpellerDispatcherProvider : IDispatcherProvider
{
	static readonly WebImpellerDispatcher Instance = new();

	// One thread on WebAssembly: the dispatcher is always the current thread's.
	public IDispatcher? GetForCurrentThread() => Instance;
}

[SupportedOSPlatform("browser")]
sealed class WebImpellerDispatcher : IDispatcher
{
	public bool IsDispatchRequired => false;

	public bool Dispatch(Action action) => DispatchDelayed(TimeSpan.Zero, action);

	public bool DispatchDelayed(TimeSpan delay, Action action)
	{
		ImpellerWebJs.SetTimer(() => Run(action), (int)Math.Max(0, delay.TotalMilliseconds));
		return true;
	}

	public IDispatcherTimer CreateTimer() => new WebImpellerDispatcherTimer();

	internal static void Run(Action action)
	{
		try
		{
			action();
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("dispatched action", ex);
		}
	}
}

[SupportedOSPlatform("browser")]
sealed class WebImpellerDispatcherTimer : IDispatcherTimer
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

	void Arm() => _id = ImpellerWebJs.SetTimer(OnTimer, (int)Math.Max(0, Interval.TotalMilliseconds));

	void OnTimer()
	{
		_id = -1;
		if (IsRepeating)
			Arm();
		WebImpellerDispatcher.Run(() => Tick?.Invoke(this, EventArgs.Empty));
	}

	public void Stop()
	{
		if (_id >= 0)
			ImpellerWebJs.ClearTimer(_id);
		_id = -1;
	}
}

/// <summary>MAUI animations, stepped by a 16ms timer (requestAnimationFrame drives drawing).</summary>
[SupportedOSPlatform("browser")]
sealed class WebImpellerTicker : ImpellerTicker
{
	readonly WebImpellerDispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };

	public WebImpellerTicker() => _timer.Tick += (_, _) => Fire?.Invoke();

	public override bool IsRunning => _timer.IsRunning;

	public override void Start() => _timer.Start();

	public override void Stop() => _timer.Stop();
}

/// <summary>
/// The app's identity from MSBuild (ApplicationTitle, ApplicationId, ApplicationDisplayVersion, ApplicationVersion),
/// passed through runtimeconfig.json by buildTransitive/Platform.Maui.Impeller.Web.targets: no assembly attributes.
/// </summary>
[SupportedOSPlatform("browser")]
sealed class WebImpellerAppInfo : IAppInfo
{
	static string? Setting(string name) => AppContext.GetData("Platform.Maui.Impeller." + name) as string is { Length: > 0 } value ? value : null;

	public string PackageName => Setting("ApplicationId") ?? "app";
	public string Name => Setting("ApplicationTitle") ?? "App";
	public string VersionString => Setting("ApplicationDisplayVersion") ?? "1.0";
	public Version Version => Version.TryParse(Setting("ApplicationDisplayVersion"), out var v) ? v : new Version(1, 0);
	public string BuildString => Setting("ApplicationVersion") ?? "1";
	public AppTheme RequestedTheme => ImpellerTheme.SystemTheme;
	public AppPackagingModel PackagingModel => AppPackagingModel.Unpackaged;
	public LayoutDirection RequestedLayoutDirection => LayoutDirection.LeftToRight;
	public void ShowSettingsUI()
	{
	}
}
