using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// A platform view (<see cref="IImpellerNativeView"/>) the host can capture for screenshots: the canvas can't draw it, so a
/// window snapshot draws it in from here.
/// </summary>
public interface IImpellerNativeSnapshot
{
	/// <summary>Where the view was last placed and the part of it shown (window units), or null while it's hidden.</summary>
	(Rect Bounds, Rect Clip)? Placement { get; }

	/// <summary>The view's content as a PNG at <paramref name="scale"/> pixels per unit, or null when it can't be captured.</summary>
	Task<byte[]?> SnapshotPngAsync(double scale);
}

/// <summary>
/// A real platform view shown over the drawn canvas (a web view, whose content Impeller can't draw, or a video the app
/// can't read the frames of). The host positions it each frame where its node is, clipped to what the node's ancestors show.
/// </summary>
public interface IImpellerNativeView : IDisposable
{
	/// <summary>Places the view at <paramref name="bounds"/>, showing only <paramref name="clip"/> (both in window units), or hides it.</summary>
	void Place(Rect bounds, Rect clip, bool visible);
}

/// <summary>MAUI's WebView content: a platform web view (WKWebView, Android WebView, an iframe in the browser).</summary>
public interface IImpellerWebView : IImpellerNativeView
{
	/// <summary>A page finished loading (the URL when the host can tell, cross-origin pages hide it).</summary>
	event EventHandler<string?>? Navigated;

	void LoadUrl(string url);
	void LoadHtml(string html, string? baseUrl);
	void GoBack();
	void GoForward();
	void Reload();
	/// <summary>The script's value as text (strings as they are, other values as JSON), or null.</summary>
	Task<string?> EvaluateJavaScriptAsync(string script);
}

/// <summary>A web view showing the app's own page with .NET MAUI's window.HybridWebView bridge.</summary>
public interface IImpellerHybridWebView : IImpellerNativeView
{
	event EventHandler<string>? RawMessageReceived;

	/// <summary>window.HybridWebView.InvokeDotNet: a request id and its JSON body; answer with <see cref="InvokeResult"/>.</summary>
	event EventHandler<(string Id, string Body)>? InvokeDotNetRequested;

	/// <summary>Loads the app package's <paramref name="pageUrl"/> ("hybrid/index.html"); completes when it has loaded.</summary>
	Task LoadAsync(string pageUrl);
	void InvokeResult(string id, string json);
	void SendRawMessage(string message);
	/// <summary>The script's value as JSON, or null when it throws or has none (as .NET MAUI's native platforms report it).</summary>
	Task<string?> EvaluateAsync(string script);
	Task<string?> InvokeAsync(string methodName, string argumentsJson);
}

/// <summary>
/// Implemented by window hosts that can show platform views over the canvas. The window's MAUI context resolves its
/// host as <see cref="IImpellerWindowHost"/>; <see cref="ImpellerNativeViews.From"/> finds it for a handler.
/// </summary>
public interface IImpellerNativeViews
{
	/// <summary>A web view for MAUI's WebView, or null when the host has none.</summary>
	IImpellerWebView? CreateWebView();

	/// <summary>A web view for MAUI's HybridWebView, or null when the host has none.</summary>
	IImpellerHybridWebView? CreateHybridWebView();

	/// <summary>
	/// Shows any view of the host's own toolkit over the canvas: an NSView on macOS, a UIView on iOS, an
	/// Android.Views.View on Android, an HTML element (a JSObject) in the browser. Give the result to an
	/// <see cref="ImpellerNativeViewHost"/> to have it follow a node. Null when the host can't show that kind of view.
	/// Disposing the result takes the view off the overlay; the caller still owns (and disposes) the view itself.
	/// </summary>
	IImpellerNativeView? CreatePlatformView(object platformView);
}

/// <summary>Finds a window host's <see cref="IImpellerNativeViews"/>.</summary>
public static class ImpellerNativeViews
{
	/// <summary>The native views of the window <paramref name="context"/> belongs to, or null when its host can't show any.</summary>
	public static IImpellerNativeViews? From(IMauiContext? context)
		=> context?.Services.GetService(typeof(IImpellerWindowHost)) as IImpellerNativeViews;
}

/// <summary>
/// A node whose content is a platform view (<see cref="IImpellerNativeView"/>): after each frame it places that view at its
/// window bounds, clipped by clipping ancestors (scroll views), and hides it when it's covered by a modal page or an
/// overlay, or detached. Without a native view (the host can't make one) it draws a placeholder.
/// </summary>
public class ImpellerNativeViewHost : ImpellerView
{
	IImpellerNativeView? _native;
	string _placeholder = "";

	public IImpellerNativeView? Native
	{
		get => _native;
		set
		{
			_native = value;
			Invalidate();
		}
	}

	/// <summary>Shown when the host has no platform view for this content.</summary>
	public string Placeholder { get => _placeholder; set { _placeholder = value; Invalidate(); } }

	protected override void OnAttached()
	{
		base.OnAttached();
		if (Root is { } root)
			root.FrameRendered += OnFrameRendered;
	}

	protected override void OnDetached()
	{
		_native?.Place(Rect.Zero, Rect.Zero, false);
		base.OnDetached();
	}

	internal void DetachFrom(ImpellerRoot root) => root.FrameRendered -= OnFrameRendered;

	void OnFrameRendered(object? sender, EventArgs e)
	{
		if (sender is ImpellerRoot root && Root != root)
		{
			root.FrameRendered -= OnFrameRendered;
			return;
		}
		if (_native is null || Root is not { } current)
			return;
		var bounds = BoundsInRoot();
		var clip = bounds;
		var visible = IsVisible && Width > 0 && Height > 0;
		for (var v = Parent; v is not null && v is not ImpellerRoot; v = v.Parent)
		{
			visible &= v.IsVisible && v.Opacity > 0;
			// What the ancestor clips its drawn children to (a scroll view's content inset, not only its bounds).
			if (v.ChildClipInRoot() is { } ancestorClip)
				clip = clip.Intersect(ancestorClip);
		}
		clip = clip.Intersect(current.Bounds);
		visible &= clip.Width > 0 && clip.Height > 0 && !current.IsCovered(this);
		_native.Place(bounds, clip, visible);
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		if (_native is not null || _placeholder.Length == 0)
			return;
		var theme = ImpellerTheme.Current;
		var paint = new RenderPaint { Color = theme.SurfaceVariant.WithOpacity(0.4) };
		canvas.DrawRect(Bounds.ToRenderRect(), paint);
		var text = new TextLayout(_placeholder, new TextStyle { FontSize = 13, Color = theme.OnSurfaceMuted }, new TextLayoutOptions { MaxWidth = (float)Width - 24, Alignment = TextAlignment.Center });
		text.Draw(canvas, 12, (float)(Height - text.Size.Height) / 2, (float)Width - 24);
	}
}
