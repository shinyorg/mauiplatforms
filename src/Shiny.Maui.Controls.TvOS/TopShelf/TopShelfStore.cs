using Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui;
using Microsoft.Maui.LifecycleEvents;
using Shiny.Maui.Controls.TvOS.TopShelf;
using TVServices;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Publishes the app's Top Shelf content: writes a <see cref="TopShelfDocument"/> to the App Group container (where
/// the Top Shelf extension's <see cref="ShinyTopShelfProvider"/> reads it) and tells tvOS to reload it. It also hands
/// over the Top Shelf deep links that open the app.
/// </summary>
public interface ITopShelfStore
{
    /// <summary>The App Group id (<see cref="TvControlsOptions.TopShelfAppGroup"/>, else the Info.plist <c>ShinyTopShelfAppGroup</c>).</summary>
    string? AppGroup { get; }

    /// <summary>True when the App Group container can be reached (the App Group is in the app's entitlements).</summary>
    bool IsAvailable { get; }

    /// <summary>Where the document is written, or null when <see cref="IsAvailable"/> is false.</summary>
    string? FilePath { get; }

    /// <summary>Shows the cinematic full-screen carousel.</summary>
    Task SetCarouselAsync(TopShelfCarousel carousel, CancellationToken cancellationToken = default);

    /// <summary>Shows rows of artwork.</summary>
    Task SetSectionsAsync(IEnumerable<TopShelfSection> sections, CancellationToken cancellationToken = default);

    /// <summary>Removes the dynamic content: tvOS shows the app's static Top Shelf image again.</summary>
    Task ClearAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads back what is published now (what the extension will read), or null.</summary>
    Task<TopShelfDocument?> GetCurrentAsync(CancellationToken cancellationToken = default);

    /// <summary>The newest Top Shelf link that opened the app (kept for a cold start, before any page listens).</summary>
    TopShelfLink? LastLink { get; }

    /// <summary>A Top Shelf item opened the app (<c>scheme://play/{id}</c> or <c>scheme://display/{id}</c>).</summary>
    event EventHandler<TopShelfLink>? LinkOpened;
}

/// <summary>The default <see cref="ITopShelfStore"/>.</summary>
public class TopShelfStore : ITopShelfStore
{
    public TopShelfStore(string? appGroup)
    {
        AppGroup = appGroup ?? TopShelfStorage.AppGroupFromInfoPlist();
    }

    public string? AppGroup { get; }

    public bool IsAvailable => FilePath != null;

    public string? FilePath => AppGroup == null ? null : TopShelfStorage.GetFilePath(AppGroup);

    public TopShelfLink? LastLink { get; private set; }

    public event EventHandler<TopShelfLink>? LinkOpened;

    public Task SetCarouselAsync(TopShelfCarousel carousel, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(carousel);
        return PublishAsync(new TopShelfDocument
        {
            Kind = TopShelfContentKind.Carousel,
            Carousel = carousel,
            UpdatedAt = DateTimeOffset.Now,
        }, cancellationToken);
    }

    public Task SetSectionsAsync(IEnumerable<TopShelfSection> sections, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sections);
        return PublishAsync(new TopShelfDocument
        {
            Kind = TopShelfContentKind.Sectioned,
            Sections = sections.ToList(),
            UpdatedAt = DateTimeOffset.Now,
        }, cancellationToken);
    }

    public Task ClearAsync(CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        TopShelfStorage.Delete(RequireGroup());
        NotifyChanged();
    }, cancellationToken);

    public Task<TopShelfDocument?> GetCurrentAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => AppGroup == null ? null : TopShelfStorage.Read(AppGroup), cancellationToken);

    protected virtual Task PublishAsync(TopShelfDocument document, CancellationToken cancellationToken) => Task.Run(() =>
    {
        TopShelfStorage.Write(RequireGroup(), document);
        NotifyChanged();
    }, cancellationToken);

    /// <summary>Asks tvOS to call the extension again (it does when the app is in the top row of the Home screen).</summary>
    protected virtual void NotifyChanged() => TVTopShelfContentProvider.DidChange();

    string RequireGroup() => AppGroup ?? throw new InvalidOperationException(
        "No Top Shelf App Group: set TvControlsOptions.TopShelfAppGroup or ShinyTopShelfAppGroup in Info.plist.");

    /// <summary>Called for every url that opens the app; raises <see cref="LinkOpened"/> for Top Shelf links.</summary>
    public void OnUrlOpened(NSUrl url)
    {
        var link = TopShelfLinks.Parse(url);
        if (link == null)
            return;
        LastLink = link;
        LinkOpened?.Invoke(this, link);
    }
}

static partial class TvControlsRegistration
{
    static partial void AddTopShelfServices(IServiceCollection services, TvControlsOptions options)
    {
        services.TryAddSingleton<ITopShelfStore>(new TopShelfStore(options.TopShelfAppGroup));

        // Top Shelf deep links arrive through the tvOS OpenUrl lifecycle event (warm and cold starts)
        services.AddSingleton(new LifecycleEventRegistration(builder => builder.AddTvOS(tvOS => tvOS.OpenUrl((_, url) =>
        {
            var store = IPlatformApplication.Current?.Services.GetService<ITopShelfStore>() as TopShelfStore;
            store?.OnUrlOpened(url);
        }))));
        // the same registration ConfigureLifecycleEvents makes, for apps that never call it
        services.TryAddSingleton<ILifecycleEventService>(sp => new LifecycleEventService(sp.GetServices<LifecycleEventRegistration>()));
    }
}
