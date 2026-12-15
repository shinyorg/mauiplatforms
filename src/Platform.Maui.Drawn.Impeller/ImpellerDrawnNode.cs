using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;

namespace Microsoft.Maui.Platform.Drawn.Impeller;

/// <summary>The Skia node hosting a <see cref="DrawnRenderer"/>: draws it, routes input, focus and semantics to it, and holds its content.</summary>
public sealed class ImpellerDrawnNode : ImpellerView, IDrawnHost, IDrawnNodeSync
{
	readonly ImpellerGraphicsCanvas _canvas = new();
	readonly ImpellerDrawnBackdrop _backdrop = new();
	readonly IImpellerDrawnOwner _owner;
	ImpellerView? _contentNode;

	internal ImpellerDrawnNode(IImpellerDrawnOwner owner) => _owner = owner;

	internal DrawnRenderer? Renderer { get; set; }

	string IDrawnHost.Backend => "Impeller";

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

	IDrawnFullScreenWindow? IDrawnHost.FullScreenWindow => ImpellerFullScreenWindow.For(Root);

	// ── State ─────────────────────────────────────────────────────────────

	public void SyncState()
	{
		if (Renderer is not { } r)
			return;
		HandlesInput = r.HandlesInput;
		IsFocusable = r.IsFocusable;
		Cursor = ImpellerDrawnConvert.Cursor(r.Cursor);
		Semantics.Role = ImpellerDrawnConvert.Role(r.SemanticRole);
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

	protected override void DrawBackground(ImpellerCanvas canvas)
	{
		ImpellerDrawnDrawing.Backdrop(Renderer, _backdrop, canvas, Width, Height);
		base.DrawBackground(canvas);
	}

	protected override void OnDraw(ImpellerCanvas canvas) => ImpellerDrawnDrawing.Draw(Renderer, _canvas, canvas, Width, Height, overlay: false);

	protected override void OnDrawOverlay(ImpellerCanvas canvas) => ImpellerDrawnDrawing.Draw(Renderer, _canvas, canvas, Width, Height, overlay: true);

	// ── Input ─────────────────────────────────────────────────────────────

	protected override void OnPointerPressed(ImpellerPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerPressed(a));
	protected override void OnPointerMoved(ImpellerPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerMoved(a));
	protected override void OnPointerReleased(ImpellerPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerReleased(a));
	protected override void OnPointerCanceled(ImpellerPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerCanceled(a));
	protected override void OnPointerEntered(ImpellerPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerEntered(a));
	protected override void OnPointerExited(ImpellerPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerExited(a));
	protected override void OnPointerWheel(ImpellerPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerWheel(a));

	void Route(ImpellerPointerEventArgs e, Action<DrawnRenderer, DrawnPointerEventArgs> deliver)
	{
		if (Renderer is not { } renderer)
			return;
		var args = ImpellerDrawnConvert.Pointer(e);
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

	protected override void OnKeyDown(ImpellerKeyEventArgs e) => RouteKey(e, up: false);
	protected override void OnKeyUp(ImpellerKeyEventArgs e) => RouteKey(e, up: true);

	void RouteKey(ImpellerKeyEventArgs e, bool up)
	{
		if (Renderer is not { } renderer)
			return;
		var args = ImpellerDrawnConvert.Key(e);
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

	protected override bool OnSemanticAction(ImpellerSemanticAction action) => Renderer is { } r && action switch
	{
		ImpellerSemanticAction.Activate => r.OnSemanticAction(DrawnSemanticAction.Activate),
		ImpellerSemanticAction.Increment => r.OnSemanticAction(DrawnSemanticAction.Increment),
		ImpellerSemanticAction.Decrement => r.OnSemanticAction(DrawnSemanticAction.Decrement),
		_ => false,
	};
}

/// <summary>A content view's border node with a <see cref="DrawnDecorator"/> around its drawing.</summary>
public sealed class ImpellerDrawnBorderNode : ImpellerBorderView, IDrawnHost
{
	readonly ImpellerGraphicsCanvas _canvas = new();
	readonly ImpellerDrawnBackdrop _backdrop = new();
	readonly ImpellerDrawnContentViewHandler _handler;

	internal ImpellerDrawnBorderNode(ImpellerDrawnContentViewHandler handler) => _handler = handler;

	internal DrawnDecorator? Decorator { get; set; }

	string IDrawnHost.Backend => "Impeller";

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

	IDrawnFullScreenWindow? IDrawnHost.FullScreenWindow => ImpellerFullScreenWindow.For(Root);

	protected override Rect PaintBounds => Bounds.Inflate(PaintMargin + (Decorator?.PaintOverflow ?? 0), PaintMargin + (Decorator?.PaintOverflow ?? 0));

	protected override bool ReadsBackdrop => Decorator?.ReadsBackdrop == true;

	protected override void DrawBackground(ImpellerCanvas canvas)
	{
		ImpellerDrawnDrawing.Backdrop(Decorator, _backdrop, canvas, Width, Height);
		base.DrawBackground(canvas);
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		base.OnDraw(canvas);
		ImpellerDrawnDrawing.Draw(Decorator, _canvas, canvas, Width, Height, overlay: false);
	}

	protected override void OnDrawOverlay(ImpellerCanvas canvas)
	{
		base.OnDrawOverlay(canvas);
		ImpellerDrawnDrawing.Draw(Decorator, _canvas, canvas, Width, Height, overlay: true);
	}
}

/// <summary>What a <see cref="ImpellerDrawnNode"/> needs from the handler hosting it (the adapter's own, or a <see cref="DrawnViewHandler{TView}"/>'s bridge).</summary>
interface IImpellerDrawnOwner
{
	ImpellerView ToContentNode(IView content);

	void InvalidateDrawnMeasure();
}

/// <summary>A root's window, where its host can go full screen.</summary>
sealed class ImpellerFullScreenWindow(IImpellerFullScreenWindowHost host) : IDrawnFullScreenWindow
{
	public static IDrawnFullScreenWindow? For(ImpellerRoot? root) => root?.Host is IImpellerFullScreenWindowHost host ? new ImpellerFullScreenWindow(host) : null;

	public bool IsFullScreen => host.IsFullScreen;

	public void SetFullScreen(bool fullScreen) => host.SetFullScreen(fullScreen);

	public event EventHandler? FullScreenChanged
	{
		add => host.FullScreenChanged += value;
		remove => host.FullScreenChanged -= value;
	}
}

static class ImpellerDrawnDrawing
{
	public static void Backdrop(DrawnDecorator? decorator, ImpellerDrawnBackdrop backdrop, ImpellerCanvas canvas, double width, double height)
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

	public static void Draw(DrawnDecorator? decorator, ImpellerGraphicsCanvas graphics, ImpellerCanvas canvas, double width, double height, bool overlay)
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
/// Impeller's backdrop effects: a layer whose backdrop is the destination under it, through a blur filter (where the
/// platform canvas can read its target back), drawn with the canvas's current matrix and clip, so it follows scrolling, transforms and the
/// ancestors' clips.
/// </summary>
sealed class ImpellerDrawnBackdrop : IDrawnBackdrop
{
	public ImpellerCanvas? Canvas { get; set; }

	public bool IsSupported => true;

	public void Blur(RectF bounds, float cornerRadius, float sigma)
	{
		if (Canvas is not { } canvas || sigma <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
			return;
		var rect = new RenderRect(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
		var radius = Math.Min(cornerRadius, Math.Min(bounds.Width, bounds.Height) / 2);
		var save = canvas.Save();
		canvas.ClipRoundRect(new RenderRoundRect(rect, radius, radius), RenderClipOperation.Intersect, antialias: true);
		// Clamp: samples beyond the bounds take the edge's colors instead of fading to transparent black.
		canvas.SaveLayerWithBackdrop(rect, RenderImageFilter.CreateBlur(sigma, sigma, RenderShaderTileMode.Clamp));
		canvas.RestoreToCount(save);
	}
}
