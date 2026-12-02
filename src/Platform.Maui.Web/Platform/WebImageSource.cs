using System.Reflection;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// Resolves MAUI image sources to URLs an &lt;img&gt; can display.
/// </summary>
public static class WebImageSource
{
	static HashSet<string>? _vectorImages;

	/// <summary>
	/// Resolves a source to a URL. Stream and font sources produce blob/data URLs; callers
	/// release blob URLs with <see cref="Release"/> when the image changes.
	/// </summary>
	public static async Task<string?> ResolveAsync(IImageSource? source, IFontManager? fontManager, CancellationToken token = default)
	{
		switch (source)
		{
			case null:
				return null;
			case IFileImageSource file:
				return ResolveFile(file.File);
			case IUriImageSource uri:
				return uri.Uri?.ToString();
			case IFontImageSource font:
				var family = (fontManager as WebFontManager)?.GetFontFamily(font.Font.Family) ?? "var(--maui-font)";
				var size = font.Font.Size > 0 ? font.Font.Size : 24;
				return await Dom.RenderGlyph(font.Glyph, family, size, WebCss.Color(font.Color) ?? "#000");
			case IStreamImageSource stream:
				await using (var s = await stream.GetStreamAsync(token))
				{
					if (s is null)
						return null;
					using var memory = new MemoryStream();
					await s.CopyToAsync(memory, token);
					return Dom.CreateObjectUrl(new ArraySegment<byte>(memory.GetBuffer(), 0, (int)memory.Length), Sniff(memory.GetBuffer()));
				}
			default:
				return null;
		}
	}

	public static void Release(string? url) => Dom.RevokeObjectUrl(url);

	/// <summary>
	/// MAUI apps reference "name.png" for an SVG MauiImage. The build targets deploy SVGs as-is
	/// (browsers render them natively) and list them in assembly metadata so the name can be mapped.
	/// </summary>
	public static string? ResolveFile(string? file)
	{
		if (string.IsNullOrWhiteSpace(file))
			return null;
		if (file.Contains("://") || file.StartsWith("data:", StringComparison.Ordinal) || file.StartsWith('/'))
			return file;

		var name = Path.GetFileNameWithoutExtension(file);
		if (!file.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) && VectorImages.Contains(name))
			return Path.ChangeExtension(file, ".svg");
		return file;
	}

	// The app's SVG MauiImages and those of the libraries loaded so far (a library declares its own, and is loaded
	// by the time one of its controls asks for an image). Re-read when more assemblies have loaded.
	static HashSet<string> VectorImages
	{
		get
		{
			var assemblies = AppDomain.CurrentDomain.GetAssemblies();
			if (_vectorImages is null || assemblies.Length != _vectorImageAssemblyCount)
			{
				_vectorImages = LoadVectorImages(assemblies);
				_vectorImageAssemblyCount = assemblies.Length;
			}
			return _vectorImages;
		}
	}

	static int _vectorImageAssemblyCount;

	static HashSet<string> LoadVectorImages(Assembly[] assemblies)
	{
		var values = assemblies
			.Where(a => !a.IsDynamic)
			.SelectMany(a => a.GetCustomAttributes<AssemblyMetadataAttribute>())
			.Where(meta => meta.Key == "MauiWebVectorImage" && meta.Value is { Length: > 0 })
			.Select(meta => meta.Value!);
		return new HashSet<string>(values, StringComparer.OrdinalIgnoreCase);
	}

	static string? Sniff(byte[] data)
	{
		if (data.Length >= 4 && data[0] == 0x89 && data[1] == 0x50)
			return "image/png";
		if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8)
			return "image/jpeg";
		if (data.Length >= 4 && data[0] == 0x47 && data[1] == 0x49)
			return "image/gif";
		if (data.Length >= 12 && data[8] == 0x57 && data[9] == 0x45)
			return "image/webp";
		if (data.Length >= 1 && data[0] == (byte)'<')
			return "image/svg+xml";
		return null;
	}
}
