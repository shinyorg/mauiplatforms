using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>
/// GraphicsView on tvOS: a <see cref="TvOSGraphicsView"/> that draws the <see cref="IGraphicsView.Drawable"/> with
/// CoreGraphics through <see cref="TvOSCanvas"/>. The background is painted by the canvas, under the drawable, so
/// gradients and other paints work and nothing is layered over the drawing.
/// <para>
/// The remote has no pointer. A GraphicsView with a TapGestureRecognizer is focusable and raises the tap on Select,
/// like any other tvOS view, and Select also stands in for a touch at its centre: <c>StartInteraction</c> when it goes
/// down, <c>EndInteraction</c> when it comes up, so drawables that react to touches react to the remote. Hover has no
/// equivalent on a TV.
/// </para>
/// </summary>
public partial class GraphicsViewHandler : TvOSViewHandler<IGraphicsView, TvOSGraphicsView>
{
    public static readonly IPropertyMapper<IGraphicsView, GraphicsViewHandler> Mapper =
        new PropertyMapper<IGraphicsView, GraphicsViewHandler>(ViewMapper)
        {
            [nameof(IGraphicsView.Drawable)] = MapDrawable,
            [nameof(IView.Background)] = MapBackground,
            [nameof(IView.FlowDirection)] = MapFlowDirection,
        };

    public static readonly CommandMapper<IGraphicsView, GraphicsViewHandler> CommandMapper =
        new(ViewCommandMapper)
        {
            [nameof(IGraphicsView.Invalidate)] = MapInvalidate,
        };

    public GraphicsViewHandler() : base(Mapper, CommandMapper)
    {
    }

    // No natural size: TvOSGraphicsView.SizeThatFits is zero, so the view measures as its Width/HeightRequest (or
    // zero) and layout gives it the rest.
    protected override TvOSGraphicsView CreatePlatformView() => new();

    protected override void ConnectHandler(TvOSGraphicsView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.SelectInteraction = (point, down) =>
        {
            if (VirtualView is not { } view)
                return;
            if (down)
                view.StartInteraction([point]);
            else
                view.EndInteraction([point], true);
        };
    }

    protected override void DisconnectHandler(TvOSGraphicsView platformView)
    {
        platformView.SelectInteraction = null;
        base.DisconnectHandler(platformView);
    }

    public static void MapDrawable(GraphicsViewHandler handler, IGraphicsView graphicsView) =>
        handler.PlatformView.Drawable = graphicsView.Drawable;

    /// <summary>Paints the background in the canvas, under the drawable, rather than on the layer.</summary>
    public static void MapBackground(GraphicsViewHandler handler, IGraphicsView graphicsView) =>
        handler.PlatformView.BackgroundPaint = graphicsView.Background;

    /// <summary>Drawables lay themselves out (MAUI's other platforms don't mirror them either): just redraw.</summary>
    public static void MapFlowDirection(GraphicsViewHandler handler, IGraphicsView graphicsView) =>
        handler.PlatformView.Invalidate();

    public static void MapInvalidate(GraphicsViewHandler handler, IGraphicsView graphicsView, object? args) =>
        handler.PlatformView.Invalidate();
}
