// Compiled into each drawn backend's macOS and iOS hosts as internal types (src/Shared/Apple).
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.AppleHost;

/// <summary>
/// A file a drag from outside the app brought, on disk: the file itself (Finder's), or the host's own copy (a file
/// promise received, or an iOS item provider's file, which iOS deletes once its callback returns).
/// </summary>
readonly record struct AppleDroppedPath(string Path, string? ContentType);

/// <summary>
/// The backend's external drag session (SkiaExternalDrag, ImpellerExternalDrag, MgExternalDrag), as the Apple hosts'
/// shared drop code drives it. Points are in the scene's window coordinates, as pointer input to the root.
/// </summary>
interface IAppleExternalDropTarget
{
	/// <summary>A drag entered the window, with what is known of it so far. Ends a session still open.</summary>
	void Enter(string? text, IReadOnlyList<AppleDroppedPath> files);

	/// <summary>The operation the view under <paramref name="window"/> accepts.</summary>
	DataPackageOperation Over(Point window);

	/// <summary>The drag left the window, or was canceled.</summary>
	void Leave();

	/// <summary>Released at <paramref name="window"/>, with what the platform handed over then (null: what it gave on enter).</summary>
	Task<bool> Drop(Point window, string? text, IReadOnlyList<AppleDroppedPath>? files);
}

static class AppleExternalDropFiles
{
	/// <summary>A new empty folder for dropped files, under the app's temporary folder.</summary>
	public static string NewFolder()
	{
		var folder = Path.Combine(Path.GetTempPath(), "PlatformMauiDrops", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		return folder;
	}

	/// <summary>
	/// Copies <paramref name="source"/> into a folder of its own, named <paramref name="name"/> (with the source's
	/// extension when it has none), or else as the source is.
	/// </summary>
	public static string Copy(string source, string? name = null)
	{
		var named = string.IsNullOrWhiteSpace(name) ? "" : Path.GetFileName(name.Trim());
		var fileName = named.Length == 0 ? Path.GetFileName(source) : Path.HasExtension(named) ? named : named + Path.GetExtension(source);
		var target = Path.Combine(NewFolder(), fileName);
		File.Copy(source, target, overwrite: true);
		return target;
	}

	/// <summary>The MIME type of a file by its extension, when the system knows one.</summary>
	public static string? MimeOfPath(string path)
	{
		var extension = Path.GetExtension(path).TrimStart('.');
		return extension.Length == 0 ? null : UniformTypeIdentifiers.UTType.CreateFromExtension(extension)?.PreferredMimeType;
	}

	/// <summary>The MIME type of a uniform type identifier (public.png: image/png), when it has one.</summary>
	public static string? MimeOfType(string identifier) => UniformTypeIdentifiers.UTType.CreateFromIdentifier(identifier)?.PreferredMimeType;
}
