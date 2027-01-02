// Compiled into each drawn backend's browser host (Platform.Maui.Skia, .Impeller and .Graphics, in their net11.0-browser builds). The host
// hands it its JavaScript calls; the backend's own dropped-file type is built from what this reads.
using System.Text.Json;

namespace Microsoft.Maui.Platform.Drawn.Web;

/// <summary>
/// What the page's JavaScript read from a drop onto the canvas from outside the page, as MAUI Web reads it:
/// <c>{ text, files: [{ id, name, type, size }] }</c>. The page keeps each File by id; its bytes are copied into .NET
/// when the app opens it. Parsed with JsonDocument (System.Text.Json's generated contexts carry reflection metadata).
/// </summary>
internal sealed class DrawnWebDrop
{
	/// <summary>Copies the bytes <c>readDroppedFile</c> parked for file <paramref name="id"/> into <paramref name="into"/>.</summary>
	public delegate void CopyBytes(int id, Span<byte> into);

	public string? Text { get; private init; }

	public List<DrawnWebDropFile> Files { get; } = [];

	public static DrawnWebDrop Parse(string? json)
	{
		if (string.IsNullOrEmpty(json))
			return new DrawnWebDrop();
		using var document = JsonDocument.Parse(json);
		var root = document.RootElement;
		var drop = new DrawnWebDrop
		{
			Text = String(root, "text") is { Length: > 0 } text ? text : null,
		};
		if (root.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
		{
			drop.Files.AddRange(files.EnumerateArray()
				.Where(file => file.ValueKind == JsonValueKind.Object)
				.Select(file => new DrawnWebDropFile(
					file.TryGetProperty("id", out var id) && id.TryGetInt32(out var number) ? number : 0,
					String(file, "name") ?? "",
					String(file, "type") is { Length: > 0 } type ? type : null,
					file.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0)));
		}
		return drop;
	}

	/// <summary>
	/// Reads file <paramref name="id"/>: <paramref name="read"/> resolves with its length once the page has its bytes,
	/// and <paramref name="copy"/> copies them into a buffer of that size. It can be opened again while the page keeps it.
	/// </summary>
	public static Func<Task<Stream>> Opener(int id, Func<int, Task<int>> read, CopyBytes copy) => async () =>
	{
		var length = await read(id);
		var bytes = new byte[length];
		copy(id, bytes);
		return new MemoryStream(bytes, writable: false);
	};

	static string? String(JsonElement element, string name)
		=> element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

internal sealed record DrawnWebDropFile(int Id, string Name, string? Type, long Size);
