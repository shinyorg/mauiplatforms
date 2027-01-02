// Compiled into each drawn backend's Android host (Platform.Maui.Skia, .Impeller and .Graphics, in their net11.0-android builds).
// The host's surface view hands it the drag events; it hands back what was dropped, built into the backend's own
// dropped-file type by the factory the host passes.
using Android.App;
using Android.Content;
using Android.Provider;
using Android.Views;

namespace Microsoft.Maui.Platform.Drawn.Android;

/// <summary>
/// Reads a drag from another app (split screen, freeform windows on desktop mode, ChromeOS and Samsung DeX): whether it
/// carries anything a drop target could take, and on drop its text and its files, which are content URIs read through
/// the ContentResolver under the permission the drop grants.
/// </summary>
internal static class AndroidExternalDrop
{
	/// <summary>
	/// Whether the drag the system offers (ACTION_DRAG_STARTED's clip description) carries files or text: any MIME type
	/// but an intent's, which no drop target here can use.
	/// </summary>
	public static bool Carries(ClipDescription? description)
	{
		if (description is null)
			return false;
		return Enumerable.Range(0, description.MimeTypeCount)
			.Select(description.GetMimeType)
			.Any(mime => !string.IsNullOrEmpty(mime) && mime != ClipDescription.MimetypeTextIntent);
	}

	/// <summary>
	/// What ACTION_DROP carries: the text of its text items (and of links that aren't content), joined by line breaks,
	/// and a file for each content or file URI, made by <paramref name="file"/> from its name, MIME type, size (0 when
	/// the provider doesn't say) and a function that opens its stream. The drop's permission to read the URIs is asked
	/// for first and kept while the files are.
	/// </summary>
	public static (string? Text, List<T> Files) Read<T>(Activity activity, DragEvent e, Func<string, string?, long, Func<Task<Stream>>, T> file)
	{
		var files = new List<T>();
		var texts = new List<string>();
		if (e.ClipData is not { } clip)
			return (null, files);

		var permissions = activity.RequestDragAndDropPermissions(e);
		var resolver = activity.ContentResolver;
		var items = Enumerable.Range(0, clip.ItemCount).Select(clip.GetItemAt).Where(item => item is not null).Select(item => item!);
		foreach (var item in items)
		{
			var uri = item.Uri;
			if (uri is not null && resolver is not null && (uri.Scheme == ContentResolver.SchemeContent || uri.Scheme == ContentResolver.SchemeFile))
			{
				var (name, size) = Describe(resolver, uri);
				var type = TypeOf(resolver, uri) ?? (clip.Description?.MimeTypeCount == 1 ? clip.Description.GetMimeType(0) : null);
				files.Add(file(name, type, size, () => Open(resolver, uri, permissions)));
			}
			else if (item.Text?.ToString() is { Length: > 0 } text)
				texts.Add(text);
			else if (uri?.ToString() is { Length: > 0 } link)
				texts.Add(link);
		}
		return (texts.Count > 0 ? string.Join("\n", texts) : null, files);
	}

	static (string Name, long Size) Describe(ContentResolver resolver, global::Android.Net.Uri uri)
	{
		var name = uri.LastPathSegment ?? "file";
		long size = 0;
		try
		{
			using var cursor = resolver.Query(uri, [IOpenableColumns.DisplayName, IOpenableColumns.Size], null, null, null);
			if (cursor is not null && cursor.MoveToFirst())
			{
				var nameColumn = cursor.GetColumnIndex(IOpenableColumns.DisplayName);
				if (nameColumn >= 0 && !cursor.IsNull(nameColumn) && cursor.GetString(nameColumn) is { Length: > 0 } displayName)
					name = displayName;
				var sizeColumn = cursor.GetColumnIndex(IOpenableColumns.Size);
				if (sizeColumn >= 0 && !cursor.IsNull(sizeColumn))
					size = cursor.GetLong(sizeColumn);
			}
		}
		catch (Java.Lang.Exception)
		{
			// A provider that won't describe its content (or a file URI): the name from the URI, no size.
		}
		return (name, size);
	}

	static string? TypeOf(ContentResolver resolver, global::Android.Net.Uri uri)
	{
		try
		{
			return resolver.GetType(uri);
		}
		catch (Java.Lang.Exception)
		{
			return null;
		}
	}

	// Off the UI thread: a provider in another process may take a while to answer. The permissions object rides along,
	// so the grant it holds lives as long as something can still open the file.
	static Task<Stream> Open(ContentResolver resolver, global::Android.Net.Uri uri, DragAndDropPermissions? permissions)
		=> Task.Run(() =>
		{
			GC.KeepAlive(permissions);
			return resolver.OpenInputStream(uri) ?? throw new IOException($"The dropped file {uri} can't be opened.");
		});
}
