using Microsoft.Maui.Hosting;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvControlsRegistration
{
    static partial void AddShelfHandlers(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<ShelfView>(static _ => new ShelfViewHandler());
        handlers.AddHandler<ShelfStack>(static _ => new ShelfStackHandler());
    }
}
