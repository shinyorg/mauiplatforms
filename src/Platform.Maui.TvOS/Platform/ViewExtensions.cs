using UIKit;

namespace Microsoft.Maui.Platform.TvOS;

public static class ViewExtensions
{
    public static UIView ToTvOSPlatform(this IView view, IMauiContext context)
    {
        var handler = view.ToHandler(context);
        return handler.ToPlatformView();
    }

    public static UIView ToPlatformView(this IElementHandler handler)
    {
        if (handler.PlatformView is UIView uiView)
            return uiView;

        throw new InvalidOperationException(handler.PlatformView is null
            ? "The handler has no platform view."
            : "The handler's platform view is not a UIView.");
    }

    public static IElementHandler ToHandler(this IView view, IMauiContext context)
    {
        // Reuse the view's handler (as MAUI's own ToHandler does) so switching tabs or
        // popping back to a page keeps its native views and state instead of rebuilding them.
        if (view.Handler is IElementHandler existing && existing.MauiContext == context && existing.PlatformView != null)
            return existing;

        // MAUI resolves the view's handler, connects it and binds the view (no reflection here).
        return Microsoft.Maui.Platform.ElementExtensions.ToHandler(view, context);
    }
}
