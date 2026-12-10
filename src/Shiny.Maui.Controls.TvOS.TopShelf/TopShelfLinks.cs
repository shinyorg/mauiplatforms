using Foundation;

namespace Shiny.Maui.Controls.TvOS.TopShelf;

/// <summary>What a Top Shelf deep link asks the app to do.</summary>
public enum TopShelfLinkAction
{
    /// <summary>Show the item's details page (a click on the item, or More Info).</summary>
    Display,

    /// <summary>Start playing the item (Play/Pause on the item, or the Play button).</summary>
    Play,
}

/// <summary>A parsed Top Shelf deep link: <c>scheme://play/{id}</c> or <c>scheme://display/{id}</c>.</summary>
/// <param name="Action">Play or display.</param>
/// <param name="Id">The item id (unescaped).</param>
/// <param name="Url">The original url.</param>
public sealed record TopShelfLink(TopShelfLinkAction Action, string Id, string Url);

/// <summary>
/// Builds and parses the deep links Top Shelf items open. The app registers <c>scheme</c> under
/// <c>CFBundleURLTypes</c> in its Info.plist, and gets the url back through the tvOS <c>OpenUrl</c> lifecycle event.
/// </summary>
public static class TopShelfLinks
{
    /// <summary><c>scheme://play/{id}</c>.</summary>
    public static string Play(string scheme, string id) => Build(scheme, "play", id);

    /// <summary><c>scheme://display/{id}</c>.</summary>
    public static string Display(string scheme, string id) => Build(scheme, "display", id);

    static string Build(string scheme, string action, string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scheme);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return $"{scheme}://{action}/{Uri.EscapeDataString(id)}";
    }

    /// <summary>
    /// Parses <paramref name="url"/>; null when it isn't a Top Shelf link (or its scheme isn't <paramref name="scheme"/>,
    /// when given).
    /// </summary>
    public static TopShelfLink? Parse(string? url, string? scheme = null)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return null;
        if (scheme != null && !string.Equals(uri.Scheme, scheme, StringComparison.OrdinalIgnoreCase))
            return null;

        TopShelfLinkAction? action = uri.Host.ToLowerInvariant() switch
        {
            "play" => TopShelfLinkAction.Play,
            "display" => TopShelfLinkAction.Display,
            _ => null,
        };
        var id = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/'));
        return action == null || id.Length == 0 ? null : new TopShelfLink(action.Value, id, url);
    }

    /// <summary>Parses the url the <c>OpenUrl</c> lifecycle event hands over.</summary>
    public static TopShelfLink? Parse(NSUrl? url, string? scheme = null) => Parse(url?.AbsoluteString, scheme);
}
