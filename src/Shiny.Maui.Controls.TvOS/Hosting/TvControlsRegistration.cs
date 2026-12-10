using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Each feature area registers its handlers and services in its own partial method (in its own folder), so the
/// areas stay independent of each other.
/// </summary>
static partial class TvControlsRegistration
{
    public static void AddHandlers(IMauiHandlersCollection handlers)
    {
        AddFocusHandlers(handlers);
        AddInputHandlers(handlers);
        AddCardHandlers(handlers);
        AddShelfHandlers(handlers);
        AddHeroHandlers(handlers);
        AddGuideHandlers(handlers);
        AddPlayerHandlers(handlers);
        AddMultiviewHandlers(handlers);
        AddNavigationHandlers(handlers);
        AddAdaptedHandlers(handlers);
    }

    public static void AddServices(IServiceCollection services, TvControlsOptions options)
    {
        AddCardServices(services, options);
        AddAdaptedServices(services, options);
        AddTopShelfServices(services, options);
        AddNowPlayingServices(services, options);
        AddGamepadServices(services, options);
    }

    static partial void AddFocusHandlers(IMauiHandlersCollection handlers);
    static partial void AddInputHandlers(IMauiHandlersCollection handlers);
    static partial void AddCardHandlers(IMauiHandlersCollection handlers);
    static partial void AddShelfHandlers(IMauiHandlersCollection handlers);
    static partial void AddHeroHandlers(IMauiHandlersCollection handlers);
    static partial void AddGuideHandlers(IMauiHandlersCollection handlers);
    static partial void AddPlayerHandlers(IMauiHandlersCollection handlers);
    static partial void AddMultiviewHandlers(IMauiHandlersCollection handlers);
    static partial void AddNavigationHandlers(IMauiHandlersCollection handlers);
    static partial void AddAdaptedHandlers(IMauiHandlersCollection handlers);

    static partial void AddCardServices(IServiceCollection services, TvControlsOptions options);
    static partial void AddAdaptedServices(IServiceCollection services, TvControlsOptions options);
    static partial void AddTopShelfServices(IServiceCollection services, TvControlsOptions options);
    static partial void AddNowPlayingServices(IServiceCollection services, TvControlsOptions options);
    static partial void AddGamepadServices(IServiceCollection services, TvControlsOptions options);
}
