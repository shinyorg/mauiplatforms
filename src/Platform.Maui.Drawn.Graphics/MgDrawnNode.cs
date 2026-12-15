using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.MauiGraphics;
using Microsoft.Maui.Platform.MauiGraphics.Controls;

namespace Microsoft.Maui.Platform.Drawn.Graphics;

/// <summary>The Skia node hosting a <see cref="DrawnRenderer"/>: draws it, routes input, focus and semantics to it, and holds its content.</summary>
public sealed class MgDrawnNode : MgView, IDrawnHost, IDrawnNodeSync
{
	readonly MgGraphicsCanvas _canvas = new();
	readonly MgDrawnBackdrop _backdrop = new();
	readonly IMgDrawnOwner _owner;
	MgView? _contentNode;

	internal MgDrawnNode(IMgDrawnOwner owner) => _owner = owner;

	internal DrawnRenderer? Renderer { get; set; }

	string IDrawnHost.Backend => "Maui.Graphics";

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

	IDrawnFullScreenWindow? IDrawnHost.FullScreenWindow => MgFullScreenWindow.For(Root);

	// ── State ─────────────────────────────────────────────────────────────

	public void SyncState()
	{
		if (Renderer is not { } r)
			return;
		HandlesInput = r.HandlesInput;
		IsFocusable = r.IsFocusable;
		Cursor = MgDrawnConvert.Cursor(r.Cursor);
		Semantics.Role = MgDrawnConvert.Role(r.SemanticRole);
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

	protected override void DrawBackground(MgCanvas canvas)
	{
		MgDrawnDrawing.Backdrop(Renderer, _backdrop, canvas, Width, Height);
		base.DrawBackground(canvas);
	}

	protected override void OnDraw(MgCanvas canvas) => MgDrawnDrawing.Draw(Renderer, _canvas, canvas, Width, Height, overlay: false);

	protected override void OnDrawOverlay(MgCanvas canvas) => MgDrawnDrawing.Draw(Renderer, _canvas, canvas, Width, Height, overlay: true);

	// ── Input ─────────────────────────────────────────────────────────────

	protected override void OnPointerPressed(MgPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerPressed(a));
	protected override void OnPointerMoved(MgPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerMoved(a));
	protected override void OnPointerReleased(MgPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerReleased(a));
	protected override void OnPointerCanceled(MgPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerCanceled(a));
	protected override void OnPointerEntered(MgPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerEntered(a));
	protected override void OnPointerExited(MgPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerExited(a));
	protected override void OnPointerWheel(MgPointerEventArgs e) => Route(e, static (r, a) => r.OnPointerWheel(a));

	void Route(MgPointerEventArgs e, Action<DrawnRenderer, DrawnPointerEventArgs> deliver)
	{
		if (Renderer is not { } renderer)
			return;
		var args = MgDrawnConvert.Pointer(e);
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

	protected override void OnKeyDown(MgKeyEventArgs e) => RouteKey(e, up: false);
	protected override void OnKeyUp(MgKeyEventArgs e) => RouteKey(e, up: true);

	void RouteKey(MgKeyEventArgs e, bool up)
	{
		if (Renderer is not { } renderer)
			return;
		var args = MgDrawnConvert.Key(e);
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

	protected override bool OnSemanticAction(MgSemanticAction action) => Renderer is { } r && action switch
	{
		MgSemanticAction.Activate => r.OnSemanticAction(DrawnSemanticAction.Activate),
		MgSemanticAction.Increment => r.OnSemanticAction(DrawnSemanticAction.Increment),
		MgSemanticAction.Decrement => r.OnSemanticAction(DrawnSemanticAction.Decrement),
		_ => false,
	};
}

/// <summary>A content view's border node with a <see cref="DrawnDecorator"/> around its drawing.</summary>
public sealed class MgDrawnBorderNode : MgBorderView, IDrawnHost
{
	readonly MgGraphicsCanvas _canvas = new();
	readonly MgDrawnBackdrop _backdrop = new();
	readonly MgDrawnContentViewHandler _handler;

	internal MgDrawnBorderNode(MgDrawnContentViewHandler handler) => _handler = handler;

	internal DrawnDecorator? Decorator { get; set; }

	string IDrawnHost.Backend => "Maui.Graphics";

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

	IDrawnFullScreenWindow? IDrawnHost.FullScreenWindow => MgFullScreenWindow.For(Root);

	protected override Rect PaintBounds => Bounds.Inflate(PaintMargin + (Decorator?.PaintOverflow ?? 0), PaintMargin + (Decorator?.PaintOverflow ?? 0));

	protected override bool ReadsBackdrop => Decorator?.ReadsBackdrop == true;

	protected override void DrawBackground(MgCanvas canvas)
	{
		MgDrawnDrawing.Backdrop(Decorator, _backdrop, canvas, Width, Height);
		base.DrawBackground(canvas);
	}

	protected override void OnDraw(MgCanvas canvas)
	{
		base.OnDraw(canvas);
		MgDrawnDrawing.Draw(Decorator, _canvas, canvas, Width, Height, overlay: false);
	}

	protected override void OnDrawOverlay(MgCanvas canvas)
	{
		base.OnDrawOverlay(canvas);
		MgDrawnDrawing.Draw(Decorator, _canvas, canvas, Width, Height, overlay: true);
	}
}

/// <summary>What a <see cref="MgDrawnNode"/> needs from the handler hosting it (the adapter's own, or a <see cref="DrawnViewHandler{TView}"/>'s bridge).</summary>
interface IMgDrawnOwner
{
	MgView ToContentNode(IView content);

	void InvalidateDrawnMeasure();
}

/// <summary>A root's window, where its host can go full screen.</summary>
sealed class MgFullScreenWindow(IMgFullScreenWindowHost host) : IDrawnFullScreenWindow
{
	public static IDrawnFullScreenWindow? For(MgRoot? root) => root?.Host is IMgFullScreenWindowHost host ? new MgFullScreenWindow(host) : null;

	public bool IsFullScreen => host.IsFullScreen;

	public void SetFullScreen(bool fullScreen) => host.SetFullScreen(fullScreen);

	public event EventHandler? FullScreenChanged
	{
		add => host.FullScreenChanged += value;
		remove => host.FullScreenChanged -= value;
	}
}

static class MgDrawnDrawing
{
	public static void Backdrop(DrawnDecorator? decorator, MgDrawnBackdrop backdrop, MgCanvas canvas, double width, double height)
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

	public static void Draw(DrawnDecorator? decorator, MgGraphicsCanvas graphics, MgCanvas canvas, double width, double height, bool overlay)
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
/// Maui.Graphics's backdrop effects: a layer whose backdrop is the destination under it, through a blur filter (where the
/// platform canvas can read its target back), drawn with the canvas's current matrix and clip, so it follows scrolling, transforms and the
/// ancestors' clips.
/// </summary>
sealed class MgDrawnBackdrop : IDrawnBackdrop
{
	public MgCanvas? Canvas { get; set; }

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
