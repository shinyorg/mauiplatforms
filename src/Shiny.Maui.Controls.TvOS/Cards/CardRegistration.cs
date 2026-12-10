using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Hosting;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvControlsRegistration
{
    static partial void AddCardHandlers(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<PosterCard, PosterCardHandler>();
        handlers.AddHandler<LockupCard, LockupCardHandler>();
        handlers.AddHandler<MonogramView, MonogramViewHandler>();
        handlers.AddHandler<CaptionButton, CaptionButtonHandler>();
    }

    static partial void AddCardServices(IServiceCollection services, TvControlsOptions options) =>
        services.TryAddSingleton<ITvDigitEntry>(TvDigitEntry.Default);
}
