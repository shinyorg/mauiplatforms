using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// A real platform view shown over the drawn canvas (a web view: web content can't be drawn by Impeller). The host
/// positions it each frame where its node is, clipped to what the node's ancestors show.
/// </summary>
public interface IImpellerNativeView : IDisposable
{
	/// <summary>Places the view at <paramref name="bounds"/>, showing only <paramref name="clip"/> (both in window units), or hides it.</summary>
	void Place(Rect bounds, Rect clip, bool visible);
}

public interface IImpellerWebView : IImpellerNativeView
{
	/// <summary>A page finished loading (the URL when the host can tell, cross-origin pages hide it).</summary>
	event EventHandler<string?>? Navigated;

	void LoadUrl(string url);
	void LoadHtml(string html, string? baseUrl);
	void GoBack();
	void GoForward();
	void Reload();
	Task<string?> EvaluateJavaScriptAsync(string script);
}

/// <summary>A web view showing the app's own page with .NET MAUI's window.HybridWebView bridge.</summary>
public interface IImpellerHybridWebView : IImpellerNativeView
{
	event EventHandler<string>? RawMessageReceived;

	/// <summary>window.HybridWebView.InvokeDotNet: a request id and its JSON body; answer with <see cref="InvokeResult"/>.</summary>
	event EventHandler<(string Id, string Body)>? InvokeDotNetRequested;

	Task LoadAsync(string pageUrl);
	void InvokeResult(string id, string json);
	void SendRawMessage(string message);
	/// <summary>The script's value as JSON, or null when it throws or has none (as .NET MAUI's native platforms report it).</summary>
	Task<string?> EvaluateAsync(string script);
	Task<string?> InvokeAsync(string methodName, string argumentsJson);
}

/// <summary>Implemented by window hosts that can show platform views over the canvas.</summary>
public interface IImpellerNativeViews
{
	IImpellerWebView? CreateWebView();
	IImpellerHybridWebView? CreateHybridWebView();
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
			if (v.ClipsToBounds)
				clip = clip.Intersect(v.BoundsInRoot());
		}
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
