using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.TvOS;

namespace Shiny;

public static class TvControlsMauiAppBuilderExtensions
{
    /// <summary>
    /// Shiny's controls on Apple TV: calls <see cref="ControlsMauiAppBuilderExtensions.UseShinyControls"/>, then adds
    /// the tvOS controls (cards, shelves, the program guide, player overlays...) and their handlers. Call it after
    /// <c>UseTvOSMauiApp</c>.
    /// </summary>
    public static MauiAppBuilder UseShinyTvControls(
        this MauiAppBuilder builder,
        Action<ShinyControlConfiguration>? configureShiny = null,
        Action<TvControlsOptions>? configure = null)
    {
        var options = new TvControlsOptions();
        configure?.Invoke(options);
        TvTheme.Current = options.Theme;

        // Apple TV has no haptics: Shiny's feedback hooks go nowhere (registered first, so UseShinyControls keeps it).
        builder.Services.TryAddSingleton<IFeedbackService>(static _ => new TvNoFeedbackService());
        builder.UseShinyControls(configureShiny);

        builder.Services.AddSingleton(options);
        builder.Services.TryAddSingleton<ITvImageLoader>(options.ImageLoader ?? new TvImageLoader());
        TvControlsRegistration.AddServices(builder.Services, options);
        builder.ConfigureMauiHandlers(TvControlsRegistration.AddHandlers);
        return builder;
    }
}

/// <summary>Options for <see cref="TvControlsMauiAppBuilderExtensions.UseShinyTvControls"/>.</summary>
public sealed class TvControlsOptions
{
    /// <summary>The colours, type and spacing the controls use.</summary>
    public TvTheme Theme { get; set; } = new();

    /// <summary>Loads artwork for cards, shelves and the guide; the default caches in memory and fetches with NSUrlSession.</summary>
    public ITvImageLoader? ImageLoader { get; set; }

    /// <summary>The App Group shared with a Top Shelf extension (see <c>TopShelfStore</c>).</summary>
    public string? TopShelfAppGroup { get; set; }
}

sealed class TvNoFeedbackService : IFeedbackService
{
    public void OnRequested(object control, string eventName, object? args = null) { }
}
