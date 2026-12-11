using System.Text.Json;
using Foundation;

namespace Shiny.Maui.Controls.TvOS.TopShelf;

/// <summary>
/// Where the Top Shelf document lives: <c>Library/Application Support/Shiny/topshelf.json</c> in the App Group's
/// shared container, which the app and its Top Shelf extension can both reach. Both sides need the same App Group in
/// their entitlements (<c>com.apple.security.application-groups</c>).
/// </summary>
public static class TopShelfStorage
{
    /// <summary>The Info.plist key both the app and the extension can carry the App Group id in.</summary>
    public const string AppGroupInfoKey = "ShinyTopShelfAppGroup";

    public const string FileName = "topshelf.json";

    /// <summary>The App Group id from the bundle's Info.plist (<see cref="AppGroupInfoKey"/>), or null.</summary>
    public static string? AppGroupFromInfoPlist()
    {
        var value = NSBundle.MainBundle.ObjectForInfoDictionary(AppGroupInfoKey) as NSString;
        var text = value?.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>
    /// The shared container of <paramref name="appGroup"/>, or null when the process isn't entitled to it (the App
    /// Group is missing from the entitlements or the provisioning profile).
    /// </summary>
    public static string? GetContainerPath(string appGroup)
    {
        if (string.IsNullOrWhiteSpace(appGroup))
            return null;
        var url = NSFileManager.DefaultManager.GetContainerUrl(appGroup);
        return url?.Path;
    }

    /// <summary>The document's full path, or null when the App Group container isn't available.</summary>
    public static string? GetFilePath(string appGroup)
    {
        var container = GetContainerPath(appGroup);
        return container == null ? null : Path.Combine(container, "Library", "Application Support", "Shiny", FileName);
    }

    /// <summary>Reads the document; null when there is none, the container is unavailable or the file is unreadable.</summary>
    public static TopShelfDocument? Read(string appGroup)
    {
        var path = GetFilePath(appGroup);
        if (path == null || !File.Exists(path))
            return null;

        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize(stream, TopShelfJsonContext.Default.TopShelfDocument);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[TopShelf] could not read {path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>The raw JSON (for diagnostics), or null.</summary>
    public static string? ReadJson(string appGroup)
    {
        var path = GetFilePath(appGroup);
        return path != null && File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>
    /// Writes the document atomically (a temporary file renamed over the old one, so the extension never reads half a
    /// document). Throws <see cref="InvalidOperationException"/> when the App Group container isn't available.
    /// </summary>
    public static string Write(string appGroup, TopShelfDocument document)
    {
        var path = GetFilePath(appGroup) ?? throw new InvalidOperationException(
            $"The App Group '{appGroup}' container is not available: add it to the app's entitlements (com.apple.security.application-groups).");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var temp = path + ".tmp";
        using (var stream = File.Create(temp))
            JsonSerializer.Serialize(stream, document, TopShelfJsonContext.Default.TopShelfDocument);
        File.Move(temp, path, overwrite: true);
        return path;
    }

    /// <summary>Deletes the document, if any.</summary>
    public static void Delete(string appGroup)
    {
        var path = GetFilePath(appGroup);
        if (path != null && File.Exists(path))
            File.Delete(path);
    }
}
