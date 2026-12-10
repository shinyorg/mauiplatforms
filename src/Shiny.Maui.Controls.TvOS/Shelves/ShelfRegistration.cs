using Microsoft.Maui.Hosting;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvControlsRegistration
{
    static partial void AddShelfHandlers(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<ShelfView, ShelfViewHandler>();
        handlers.AddHandler<ShelfStack, ShelfStackHandler>();
    }
}
