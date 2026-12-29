using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Hosting;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvControlsRegistration
{
    static partial void AddCardHandlers(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<PosterCard>(static _ => new PosterCardHandler());
        handlers.AddHandler<LockupCard>(static _ => new LockupCardHandler());
        handlers.AddHandler<MonogramView>(static _ => new MonogramViewHandler());
        handlers.AddHandler<CaptionButton>(static _ => new CaptionButtonHandler());
    }

    static partial void AddCardServices(IServiceCollection services, TvControlsOptions options) =>
        services.TryAddSingleton<ITvDigitEntry>(TvDigitEntry.Default);
}
