using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.MauiGraphics.Linux;

/// <summary>
/// The desktop's fonts through fontconfig, as GTK and every Linux app finds them: a family at a weight and slant
/// (FcFontMatch after the config's substitutions, so "sans-serif" is the desktop's sans), and the font the config
/// picks for a character the others lack (a charset in the pattern).
/// </summary>
public sealed unsafe partial class LinuxFontProvider : IMgFontProvider
{
	const string Library = "libfontconfig.so.1";

	readonly object _gate = new();
	readonly Dictionary<(string Family, int Weight, bool Italic), Typeface?> _families = new();
	readonly Dictionary<(int Codepoint, int Weight, bool Italic), Typeface?> _characters = new();
	readonly Dictionary<(string Path, int Index), Typeface?> _files = new();
	bool _initialized;

	public Typeface? MatchFamily(string? family, int weight, bool italic)
	{
		var key = (family ?? "", weight, italic);
		lock (_gate)
		{
			if (_families.TryGetValue(key, out var cached))
				return cached;
			var name = family ?? "sans-serif";
			var match = Match(name, weight, italic, codepoint: null);
			// fontconfig falls back to its default for an unknown family: that's no match, unless a generic name was asked for.
			var generic = name is "sans-serif" or "serif" or "monospace" or "system-ui";
			var result = match is { } m && (generic || string.Equals(m.Family, name, StringComparison.OrdinalIgnoreCase)) ? Load(m.Path, m.Index) : null;
			_families[key] = result;
			return result;
		}
	}

	public Typeface? MatchCharacter(int codepoint, int weight, bool italic)
	{
		var key = (codepoint, weight, italic);
		lock (_gate)
		{
			if (_characters.TryGetValue(key, out var cached))
				return cached;
			var match = Match("sans-serif", weight, italic, codepoint);
			// A colour emoji font's glyphs are bitmaps, with no outlines to fill: no match, so the backend has Pango draw
			// the emoji instead (LinuxGlyphRasterizer).
			var result = match is { } m && m.Family?.Contains("Emoji", StringComparison.OrdinalIgnoreCase) != true ? Load(m.Path, m.Index) : null;
			if (result is not null && !result.ContainsGlyph(codepoint))
				result = null;
			_characters[key] = result;
			return result;
		}
	}

	(string Path, int Index, string? Family)? Match(string family, int weight, bool italic, int? codepoint)
	{
		try
		{
			if (!_initialized)
			{
				FcInit();
				_initialized = true;
			}
			var pattern = FcPatternCreate();
			if (pattern == 0)
				return null;
			nint charset = 0;
			try
			{
				FcPatternAddString(pattern, "family", family);
				FcPatternAddInteger(pattern, "weight", FcWeightFromOpenType(weight));
				FcPatternAddInteger(pattern, "slant", italic ? 100 : 0);
				if (codepoint is { } cp)
				{
					charset = FcCharSetCreate();
					FcCharSetAddChar(charset, (uint)cp);
					FcPatternAddCharSet(pattern, "charset", charset);
				}
				FcConfigSubstitute(0, pattern, 0);
				FcDefaultSubstitute(pattern);
				var match = FcFontMatch(0, pattern, out _);
				if (match == 0)
					return null;
				try
				{
					if (FcPatternGetString(match, "file", 0, out var file) != 0 || file == 0)
						return null;
					FcPatternGetInteger(match, "index", 0, out var index);
					var matched = FcPatternGetString(match, "family", 0, out var name) == 0 ? Marshal.PtrToStringUTF8(name) : null;
					return (Marshal.PtrToStringUTF8(file)!, index, matched);
				}
				finally
				{
					FcPatternDestroy(match);
				}
			}
			finally
			{
				if (charset != 0)
					FcCharSetDestroy(charset);
				FcPatternDestroy(pattern);
			}
		}
		catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
		{
			Console.Error.WriteLine($"[maui-graphics] fontconfig isn't available ({ex.Message}): only the app's fonts are used.");
			return null;
		}
	}

	Typeface? Load(string path, int index)
	{
		if (_files.TryGetValue((path, index), out var cached))
			return cached;
		Typeface? typeface = null;
		try
		{
			if (File.Exists(path))
				typeface = Typeface.FromData(File.ReadAllBytes(path), index);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-graphics] Font {path} failed to load: {ex.Message}");
		}
		_files[(path, index)] = typeface;
		return typeface;
	}

	[LibraryImport(Library)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool FcInit();

	[LibraryImport(Library)]
	private static partial nint FcPatternCreate();

	[LibraryImport(Library)]
	private static partial void FcPatternDestroy(nint pattern);

	[LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool FcPatternAddString(nint pattern, string obj, string value);

	[LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool FcPatternAddInteger(nint pattern, string obj, int value);

	[LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool FcPatternAddCharSet(nint pattern, string obj, nint charset);

	[LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
	private static partial int FcPatternGetString(nint pattern, string obj, int n, out nint value);

	[LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
	private static partial int FcPatternGetInteger(nint pattern, string obj, int n, out int value);

	[LibraryImport(Library)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool FcConfigSubstitute(nint config, nint pattern, int kind);

	[LibraryImport(Library)]
	private static partial void FcDefaultSubstitute(nint pattern);

	[LibraryImport(Library)]
	private static partial nint FcFontMatch(nint config, nint pattern, out int result);

	[LibraryImport(Library)]
	private static partial int FcWeightFromOpenType(int weight);

	[LibraryImport(Library)]
	private static partial nint FcCharSetCreate();

	[LibraryImport(Library)]
	private static partial void FcCharSetDestroy(nint charset);

	[LibraryImport(Library)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool FcCharSetAddChar(nint charset, uint codepoint);
}

/// <summary>Images decoded by GdkPixbuf (every format its loaders read) and encoded by it (PNG, JPEG).</summary>
public sealed class LinuxImageCodec : IMgImageCodec
{
	public RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation)
	{
		orientation = 1;
		try
		{
			var loader = GdkPixbuf.PixbufLoader.New();
			using var bytes = GLib.Bytes.New(data.ToArray());
			loader.WriteBytes(bytes);
			loader.Close();
			var pixbuf = loader.GetPixbuf();
			if (pixbuf is null)
				return null;
			if (applyOrientation && pixbuf.ApplyEmbeddedOrientation() is { } upright)
				pixbuf = upright;
			var width = pixbuf.GetWidth();
			var height = pixbuf.GetHeight();
			var channels = pixbuf.GetNChannels();
			var stride = pixbuf.GetRowstride();
			var pixels = pixbuf.ReadPixelBytes().GetRegionSpan<byte>(0, (nuint)(stride * (height - 1) + width * channels)).ToArray();
			var bitmap = new RenderBitmap(width, height);
			for (var y = 0; y < height; y++)
			{
				for (var x = 0; x < width; x++)
				{
					var s = y * stride + x * channels;
					var d = (y * width + x) * 4;
					bitmap.Pixels[d] = pixels[s];
					bitmap.Pixels[d + 1] = pixels[s + 1];
					bitmap.Pixels[d + 2] = pixels[s + 2];
					bitmap.Pixels[d + 3] = channels == 4 ? pixels[s + 3] : (byte)255;
				}
			}
			RenderBitmap.Premultiply(bitmap.Pixels);
			return bitmap;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality) => format == RenderImageFormat.Png ? bitmap.EncodePng() : null;
}
