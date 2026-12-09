using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using Microsoft.Win32;
using PixelFormat = System.Drawing.Imaging.PixelFormat;

namespace Microsoft.Maui.Platform.MauiGraphics.Windows;

/// <summary>
/// Windows' installed fonts: the registry's font list (HKLM and the user's HKCU), whose names ("Segoe UI Bold
/// (TrueType)") give each file's family and style, and a fallback chain of the system fonts Windows itself falls back
/// to for scripts Segoe UI lacks.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsFontProvider : IMgFontProvider
{
	const string FontsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";

	static readonly string[] Fallbacks =
	[
		"Segoe UI", "Segoe UI Symbol", "Segoe UI Emoji", "Segoe UI Historic", "Microsoft YaHei", "Microsoft JhengHei",
		"Yu Gothic", "Malgun Gothic", "Nirmala UI", "Leelawadee UI", "Ebrima", "Gadugi", "Javanese Text", "Myanmar Text",
		"Mongolian Baiti", "Microsoft Himalaya", "Sylfaen", "Segoe UI Variable Text", "Arial Unicode MS",
	];

	sealed record FontFile(string Family, string Path, int Weight, bool Italic);

	readonly object _gate = new();
	readonly Dictionary<(string Family, int Weight, bool Italic), Typeface?> _families = new();
	readonly Dictionary<(int Codepoint, int Weight, bool Italic), Typeface?> _characters = new();
	readonly Dictionary<string, Typeface?> _files = new(StringComparer.OrdinalIgnoreCase);
	List<FontFile>? _installed;

	public Typeface? MatchFamily(string? family, int weight, bool italic)
	{
		var key = (family ?? "", weight, italic);
		lock (_gate)
		{
			if (_families.TryGetValue(key, out var cached))
				return cached;
			var name = family is null or "sans-serif" or "system-ui" ? "Segoe UI" : family;
			var result = Find(name, weight, italic);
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
			var result = Fallbacks.Select(f => Find(f, weight, italic)).FirstOrDefault(t => t is not null && t.ContainsGlyph(codepoint));
			_characters[key] = result;
			return result;
		}
	}

	Typeface? Find(string family, int weight, bool italic)
	{
		var candidates = Installed().Where(f => string.Equals(f.Family, family, StringComparison.OrdinalIgnoreCase)).ToList();
		var best = candidates.OrderBy(f => f.Italic == italic ? 0 : 1).ThenBy(f => Math.Abs(f.Weight - weight)).FirstOrDefault();
		return best is null ? null : Load(best.Path);
	}

	Typeface? Load(string path)
	{
		if (_files.TryGetValue(path, out var cached))
			return cached;
		Typeface? typeface = null;
		try
		{
			if (File.Exists(path))
				typeface = Typeface.FromData(File.ReadAllBytes(path));
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-graphics] Font {path} failed to load: {ex.Message}");
		}
		_files[path] = typeface;
		return typeface;
	}

	List<FontFile> Installed()
	{
		if (_installed is not null)
			return _installed;
		_installed = new();
		var system = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
		var user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts");
		foreach (var (hive, folder) in new[] { (Registry.LocalMachine, system), (Registry.CurrentUser, user) })
		{
			using var key = hive.OpenSubKey(FontsKey);
			foreach (var name in key?.GetValueNames() ?? [])
			{
				if (key!.GetValue(name) is not string file || file.EndsWith(".fon", StringComparison.OrdinalIgnoreCase))
					continue;
				_installed.AddRange(Parse(name, Path.IsPathRooted(file) ? file : Path.Combine(folder, file)));
			}
		}
		return _installed;
	}

	/// <summary>"Segoe UI Semibold Italic (TrueType)" to (Segoe UI, 600, italic); "A &amp; B (TrueType)" (a collection) to both.</summary>
	static IEnumerable<FontFile> Parse(string name, string path)
	{
		var label = name;
		var paren = label.LastIndexOf(" (", StringComparison.Ordinal);
		if (paren > 0)
			label = label[..paren];
		var words = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
		{
			["Thin"] = 100, ["ExtraLight"] = 200, ["Light"] = 300, ["Semilight"] = 350, ["Regular"] = 400, ["Medium"] = 500,
			["Semibold"] = 600, ["SemiBold"] = 600, ["Bold"] = 700, ["ExtraBold"] = 800, ["Black"] = 900,
		};
		return label.Split(" & ").Select(part =>
		{
			var tokens = part.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
			var italic = false;
			var weight = 400;
			while (tokens.Count > 1 && (words.ContainsKey(tokens[^1]) || tokens[^1] is "Italic" or "Oblique"))
			{
				if (tokens[^1] is "Italic" or "Oblique")
					italic = true;
				else
					weight = words[tokens[^1]];
				tokens.RemoveAt(tokens.Count - 1);
			}
			return new FontFile(string.Join(' ', tokens), path, weight, italic);
		});
	}
}

/// <summary>Images decoded and encoded by GDI+ (PNG, JPEG, GIF, BMP, TIFF; EXIF orientation applied).</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsImageCodec : IMgImageCodec
{
	public RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation)
	{
		orientation = 1;
		try
		{
			using var stream = new MemoryStream(data.ToArray());
			using var image = new Bitmap(stream);
			if (image.PropertyIdList.Contains(0x0112) && image.GetPropertyItem(0x0112)?.Value is { Length: >= 2 } value)
				orientation = value[0] | value[1] << 8;
			if (applyOrientation)
				image.RotateFlip(orientation switch
				{
					2 => RotateFlipType.RotateNoneFlipX,
					3 => RotateFlipType.Rotate180FlipNone,
					4 => RotateFlipType.Rotate180FlipX,
					5 => RotateFlipType.Rotate90FlipX,
					6 => RotateFlipType.Rotate90FlipNone,
					7 => RotateFlipType.Rotate270FlipX,
					8 => RotateFlipType.Rotate270FlipNone,
					_ => RotateFlipType.RotateNoneFlipNone,
				});
			var width = image.Width;
			var height = image.Height;
			var bitmap = new RenderBitmap(width, height);
			var locked = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
			try
			{
				var row = new byte[width * 4];
				for (var y = 0; y < height; y++)
				{
					System.Runtime.InteropServices.Marshal.Copy(locked.Scan0 + y * locked.Stride, row, 0, row.Length);
					for (var x = 0; x < width; x++)
					{
						var d = (y * width + x) * 4;
						bitmap.Pixels[d] = row[x * 4 + 2];
						bitmap.Pixels[d + 1] = row[x * 4 + 1];
						bitmap.Pixels[d + 2] = row[x * 4];
						bitmap.Pixels[d + 3] = row[x * 4 + 3];
					}
				}
			}
			finally
			{
				image.UnlockBits(locked);
			}
			return bitmap;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality)
	{
		if (format == RenderImageFormat.Png)
			return bitmap.EncodePng();
		using var image = new Rendering.GdiImage(bitmap);
		using var stream = new MemoryStream();
		image.Bitmap!.Save(stream, System.Drawing.Imaging.ImageFormat.Jpeg);
		return stream.ToArray();
	}
}
