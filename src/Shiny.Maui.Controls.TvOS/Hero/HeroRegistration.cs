using Microsoft.Maui.Hosting;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvControlsRegistration
{
    // HeroBanner is MAUI composition; its artwork is native
    static partial void AddHeroHandlers(IMauiHandlersCollection handlers) =>
        handlers.AddHandler<ArtworkView>(static _ => new ArtworkViewHandler());
}
