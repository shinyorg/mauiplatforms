using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Drawn.Skia;

/// <summary>The Skia node hosting a <see cref="DrawnRenderer"/>: draws it, routes input, focus and semantics to it, and holds its content.</summary>
public sealed class SkiaDrawnNode : SkiaView, IDrawnHost, IDrawnNodeSync
{
	readonly SkiaGraphicsCanvas _canvas = new();
	readonly SkiaDrawnBackdrop _backdrop = new();
	readonly ISkiaDrawnOwner _owner;
	SkiaView? _contentNode;

	internal SkiaDrawnNode(ISkiaDrawnOwner owner) => _owner = owner;

	internal DrawnRenderer? Renderer { get; set; }

	string IDrawnHost.Backend => "Skia";

	double IDrawnHost.DisplayScale => Root?.Host.Scale ?? 1;

	Size IDrawnHost.Size => Bounds.Size;

	void IDrawnHost.InvalidateMeasure() => _owner.InvalidateDrawnMeasure();

	bool IDrawnHost.Focus()
	{
		if (Root is not { } root)
			return false;
		root.Focus(this);
		return IsFocused;
	}

	IDrawnFullScreenWindow? IDrawnHost.FullScreenWindow => SkiaFullScreenWindow.For(Root);

	// ── State ─────────────────────────────────────────────────────────────

	public void SyncState()
	{
		if (Renderer is not { } r)
			return;
		HandlesInput = r.HandlesInput;
		IsFocusable = r.IsFocusable;
		Cursor = SkiaDrawnConvert.Cursor(r.Cursor);
		Semantics.Role = SkiaDrawnConvert.Role(r.SemanticRole);
		Invalidate();
	}

	public void SyncContent()
	{
		var content = Renderer?.Content;
		if (_contentNode is not null)
		{
			Remove(_contentNode);
			_contentNode = null;
		}
		if (content is not null)
		{
			_contentNode = _owner.ToContentNode(content);
			Insert(0, _contentNode);
		}
		Invalidate();
	}

	// ── Drawing ───────────────────────────────────────────────────────────

	protected override Rect PaintBounds => Bounds.Inflate(PaintMargin + (Renderer?.PaintOverflow ?? 0), PaintMargin + (Renderer?.PaintOverflow ?? 0));

	protected override bool ReadsBackdrop => Renderer?.ReadsBackdrop == true;

	protected override void DrawBackground(SKCanvas canvas)
	{
		SkiaDrawnDrawing.Backdrop(Renderer, _backdrop, canvas, Width, Height);
		base.DrawBackground(canvas);
	}

	protected override void OnDraw(SKCanvas canvas) => SkiaDrawnDrawing.Draw(Renderer, _canvas, canvas, Width, Height, overlay: false);

	protected override void OnDrawOverlay(SKCanvas canvas) => SkiaDrawnDrawing.Draw(Renderer, _canvas, canvas, Width, Height, overlay: true);

	// ── Input ─────────────────────────────────────────────────────────────

	protected override void OnPointerPressed(SkiaPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerPressed(a));
	protected override void OnPointerMoved(SkiaPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerMoved(a));
	protected override void OnPointerReleased(SkiaPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerReleased(a));
	protected override void OnPointerCanceled(SkiaPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerCanceled(a));
	protected override void OnPointerEntered(SkiaPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerEntered(a));
	protected override void OnPointerExited(SkiaPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerExited(a));
	protected override void OnPointerWheel(SkiaPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerWheel(a));

	void Route(SkiaPointerEventArgs e, Action<DrawnRenderer, DrawnPointerEventArgs> deliver)
	{
		if (Renderer is not { } renderer)
			return;
		var args = SkiaDrawnConvert.Pointer(e);
		try
		{
			deliver(renderer, args);
		}
		catch (Exception ex)
		{
			DrawnDiagnostics.Report($"{VirtualView} pointer", ex);
		}
		e.Handled |= args.Handled;
	}

	protected override void OnKeyDown(SkiaKeyEventArgs e) => RouteKey(e, up: false);
	protected override void OnKeyUp(SkiaKeyEventArgs e) => RouteKey(e, up: true);

	void RouteKey(SkiaKeyEventArgs e, bool up)
	{
		if (Renderer is not { } renderer)
			return;
		var args = SkiaDrawnConvert.Key(e);
		try
		{
			if (up)
				renderer.OnKeyUp(args);
			else
				renderer.OnKeyDown(args);
		}
		catch (Exception ex)
		{
			DrawnDiagnostics.Report($"{VirtualView} key", ex);
		}
		e.Handled |= args.Handled;
	}

	protected override void OnFocusChanged(bool focused) => Renderer?.OnFocusChanged(focused);

	public override bool AcceptsTextInput => Renderer?.AcceptsTextInput == true;

	public override Rect? TextInputCaretBounds => Renderer?.TextInputCaretBounds;

	protected override void OnTextInput(string text) => Renderer?.OnTextInput(text);

	// ── Accessibility ─────────────────────────────────────────────────────

	protected override string? SemanticText => Renderer?.SemanticText;

	protected override string? SemanticValue => Renderer?.SemanticValue;

	protected override bool? SemanticChecked => Renderer?.SemanticChecked;

	protected override bool OnSemanticAction(SkiaSemanticAction action) => Renderer is { } r && action switch
	{
		SkiaSemanticAction.Activate => r.OnSemanticAction(DrawnSemanticAction.Activate),
		SkiaSemanticAction.Increment => r.OnSemanticAction(DrawnSemanticAction.Increment),
		SkiaSemanticAction.Decrement => r.OnSemanticAction(DrawnSemanticAction.Decrement),
		_ => false,
	};
}

/// <summary>A content view's border node with a <see cref="DrawnDecorator"/> around its drawing.</summary>
public sealed class SkiaDrawnBorderNode : SkiaBorderView, IDrawnHost
{
	readonly SkiaGraphicsCanvas _canvas = new();
	readonly SkiaDrawnBackdrop _backdrop = new();
	readonly SkiaDrawnContentViewHandler _handler;

	internal SkiaDrawnBorderNode(SkiaDrawnContentViewHandler handler) => _handler = handler;

	internal DrawnDecorator? Decorator { get; set; }

	string IDrawnHost.Backend => "Skia";

	double IDrawnHost.DisplayScale => Root?.Host.Scale ?? 1;

	Size IDrawnHost.Size => Bounds.Size;

	void IDrawnHost.InvalidateMeasure() => _handler.InvalidateDrawnMeasure();

	bool IDrawnHost.Focus()
	{
		if (Root is not { } root)
			return false;
		root.Focus(this);
		return IsFocused;
	}

	IDrawnFullScreenWindow? IDrawnHost.FullScreenWindow => SkiaFullScreenWindow.For(Root);

	protected override Rect PaintBounds => Bounds.Inflate(PaintMargin + (Decorator?.PaintOverflow ?? 0), PaintMargin + (Decorator?.PaintOverflow ?? 0));

	protected override bool ReadsBackdrop => Decorator?.ReadsBackdrop == true;

	protected override void DrawBackground(SKCanvas canvas)
	{
		SkiaDrawnDrawing.Backdrop(Decorator, _backdrop, canvas, Width, Height);
		base.DrawBackground(canvas);
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		base.OnDraw(canvas);
		SkiaDrawnDrawing.Draw(Decorator, _canvas, canvas, Width, Height, overlay: false);
	}

	protected override void OnDrawOverlay(SKCanvas canvas)
	{
		base.OnDrawOverlay(canvas);
		SkiaDrawnDrawing.Draw(Decorator, _canvas, canvas, Width, Height, overlay: true);
	}
}

/// <summary>What a <see cref="SkiaDrawnNode"/> needs from the handler hosting it (the adapter's own, or a <see cref="DrawnViewHandler{TView}"/>'s bridge).</summary>
interface ISkiaDrawnOwner
{
	SkiaView ToContentNode(IView content);

	void InvalidateDrawnMeasure();
}

/// <summary>A root's window, where its host can go full screen.</summary>
sealed class SkiaFullScreenWindow(ISkiaFullScreenWindowHost host) : IDrawnFullScreenWindow
{
	public static IDrawnFullScreenWindow? For(SkiaRoot? root) => root?.Host is ISkiaFullScreenWindowHost host ? new SkiaFullScreenWindow(host) : null;

	public bool IsFullScreen => host.IsFullScreen;

	public void SetFullScreen(bool fullScreen) => host.SetFullScreen(fullScreen);

	public event EventHandler? FullScreenChanged
	{
		add => host.FullScreenChanged += value;
		remove => host.FullScreenChanged -= value;
	}
}

static class SkiaDrawnDrawing
{
	public static void Backdrop(DrawnDecorator? decorator, SkiaDrawnBackdrop backdrop, SKCanvas canvas, double width, double height)
	{
		if (decorator is not { ReadsBackdrop: true } || width <= 0 || height <= 0)
			return;
		backdrop.Canvas = canvas;
		try
		{
			decorator.InvokeDrawBackdrop(backdrop, new RectF(0, 0, (float)width, (float)height));
		}
		finally
		{
			backdrop.Canvas = null;
		}
	}

	public static void Draw(DrawnDecorator? decorator, SkiaGraphicsCanvas graphics, SKCanvas canvas, double width, double height, bool overlay)
	{
		if (decorator is null || width <= 0 || height <= 0)
			return;
		var save = canvas.Save();
		graphics.Canvas = canvas;
		try
		{
			var bounds = new RectF(0, 0, (float)width, (float)height);
			if (overlay)
				decorator.InvokeDrawOverlay(graphics, bounds);
			else
				decorator.InvokeDraw(graphics, bounds);
		}
		finally
		{
			graphics.Canvas = null;
			canvas.RestoreToCount(save);
		}
	}
}

/// <summary>
/// Skia's backdrop effects: a layer whose backdrop is the destination under it, through a blur filter (on the GPU with
/// WebGPU, Metal or GL), drawn with the canvas's current matrix and clip, so it follows scrolling, transforms and the
/// ancestors' clips.
/// </summary>
sealed class SkiaDrawnBackdrop : IDrawnBackdrop
{
	public SKCanvas? Canvas { get; set; }

	public bool IsSupported => true;

	public void Blur(RectF bounds, float cornerRadius, float sigma)
	{
		if (Canvas is not { } canvas || sigma <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
			return;
		var rect = new SKRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
		var radius = Math.Min(cornerRadius, Math.Min(bounds.Width, bounds.Height) / 2);
		var save = canvas.Save();
		using var shape = new SKRoundRect(rect, radius, radius);
		canvas.ClipRoundRect(shape, SKClipOperation.Intersect, antialias: true);
		// Clamp: samples beyond the bounds take the edge's colors instead of fading to transparent black.
		using var blur = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp);
		canvas.SaveLayer(new SKCanvasSaveLayerRec { Bounds = rect, Backdrop = blur });
		canvas.RestoreToCount(save);
	}
}
