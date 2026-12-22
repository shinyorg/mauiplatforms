using System.Buffers.Binary;
using System.IO.Compression;

namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>Decoded pixels: RGBA, 8 bits per channel, premultiplied alpha, rows packed (Width × 4 bytes).</summary>
public sealed class RenderBitmap
{
	public RenderBitmap(int width, int height, byte[]? pixels = null)
	{
		if (width <= 0 || height <= 0)
			throw new ArgumentOutOfRangeException(nameof(width), "A bitmap has a positive size.");
		Width = width;
		Height = height;
		Pixels = pixels ?? new byte[width * height * 4];
		if (Pixels.Length < width * height * 4)
			throw new ArgumentException("Too few pixels for the size.", nameof(pixels));
	}

	public int Width { get; }

	public int Height { get; }

	public byte[] Pixels { get; }

	public int RowBytes => Width * 4;

	/// <summary>Premultiplies unpremultiplied RGBA in place.</summary>
	public static void Premultiply(Span<byte> rgba)
	{
		for (var i = 0; i + 3 < rgba.Length; i += 4)
		{
			var a = rgba[i + 3];
			if (a != 255)
			{
				rgba[i] = (byte)((rgba[i] * a + 127) / 255);
				rgba[i + 1] = (byte)((rgba[i + 1] * a + 127) / 255);
				rgba[i + 2] = (byte)((rgba[i + 2] * a + 127) / 255);
			}
		}
	}

	/// <summary>The bitmap turned clockwise by 90, 180 or 270 degrees, and/or mirrored left to right.</summary>
	public RenderBitmap Transformed(int clockwiseDegrees, bool mirror = false)
	{
		var degrees = ((clockwiseDegrees % 360) + 360) % 360;
		var sideways = degrees is 90 or 270;
		var result = new RenderBitmap(sideways ? Height : Width, sideways ? Width : Height);
		var src = Pixels;
		var dst = result.Pixels;
		for (var y = 0; y < Height; y++)
		{
			for (var x = 0; x < Width; x++)
			{
				var sx = mirror ? Width - 1 - x : x;
				var (dx, dy) = degrees switch
				{
					90 => (Height - 1 - y, x),
					180 => (Width - 1 - x, Height - 1 - y),
					270 => (y, Width - 1 - x),
					_ => (x, y),
				};
				var s = (y * Width + sx) * 4;
				var d = (dy * result.Width + dx) * 4;
				dst[d] = src[s];
				dst[d + 1] = src[s + 1];
				dst[d + 2] = src[s + 2];
				dst[d + 3] = src[s + 3];
			}
		}
		return result;
	}

	/// <summary>A PNG of the bitmap (unpremultiplied RGBA, zlib-compressed): snapshots and test captures.</summary>
	public byte[] EncodePng()
	{
		using var output = new MemoryStream();
		output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
		var header = new byte[13];
		BinaryPrimitives.WriteInt32BigEndian(header, Width);
		BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), Height);
		header[8] = 8; // bit depth
		header[9] = 6; // RGBA
		WriteChunk(output, "IHDR"u8, header);

		using var raw = new MemoryStream();
		using (var zlib = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
		{
			var row = new byte[RowBytes + 1];
			for (var y = 0; y < Height; y++)
			{
				row[0] = 0; // no filter
				Pixels.AsSpan(y * RowBytes, RowBytes).CopyTo(row.AsSpan(1));
				Unpremultiply(row.AsSpan(1));
				zlib.Write(row);
			}
		}
		WriteChunk(output, "IDAT"u8, raw.ToArray());
		WriteChunk(output, "IEND"u8, []);
		return output.ToArray();

		static void Unpremultiply(Span<byte> rgba)
		{
			for (var i = 0; i + 3 < rgba.Length; i += 4)
			{
				var a = rgba[i + 3];
				if (a is not (0 or 255))
				{
					rgba[i] = (byte)Math.Min(255, rgba[i] * 255 / a);
					rgba[i + 1] = (byte)Math.Min(255, rgba[i + 1] * 255 / a);
					rgba[i + 2] = (byte)Math.Min(255, rgba[i + 2] * 255 / a);
				}
			}
		}

		static void WriteChunk(Stream stream, ReadOnlySpan<byte> type, byte[] data)
		{
			Span<byte> word = stackalloc byte[4];
			BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
			stream.Write(word);
			stream.Write(type);
			stream.Write(data);
			var crc = Crc32.Update(Crc32.Update(0xFFFFFFFFu, type), data) ^ 0xFFFFFFFFu;
			BinaryPrimitives.WriteUInt32BigEndian(word, crc);
			stream.Write(word);
		}
	}
}

/// <summary>The CRC-32 PNG chunks carry.</summary>
static class Crc32
{
	static readonly uint[] Table = Build();

	static uint[] Build()
	{
		var table = new uint[256];
		for (uint n = 0; n < 256; n++)
		{
			var c = n;
			for (var k = 0; k < 8; k++)
				c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
			table[n] = c;
		}
		return table;
	}

	public static uint Update(uint crc, ReadOnlySpan<byte> data)
	{
		foreach (var b in data)
			crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
		return crc;
	}
}

/// <summary>How an encoded image is stored, for <see cref="IMgImageCodec.Encode"/>.</summary>
public enum RenderImageFormat
{
	Png,
	Jpeg,
}

/// <summary>The platform's image codecs (ImageIO, BitmapFactory, WIC, gdk-pixbuf), set by the host.</summary>
public interface IMgImageCodec
{
	/// <summary>
	/// Decodes PNG, JPEG, GIF (first frame), WebP, HEIC... to premultiplied RGBA, upright (EXIF orientation applied
	/// unless <paramref name="applyOrientation"/> is false), or null when it can't. <paramref name="orientation"/> is
	/// the EXIF orientation the data carried (1 = upright).
	/// </summary>
	RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation);

	/// <summary>Encodes a bitmap, or null when the platform can't write the format.</summary>
	byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality);

	/// <summary>
	/// <see cref="Decode"/> for platforms that only decode asynchronously (the browser): upright, premultiplied RGBA,
	/// or null.
	/// </summary>
	Task<RenderBitmap?> DecodeAsync(byte[] data) => Task.FromResult(Decode(data, true, out _));
}

/// <summary>Image decoding entry point (the host sets <see cref="Codec"/>).</summary>
public static class MgImaging
{
	public static IMgImageCodec? Codec { get; set; }

	public static RenderBitmap? Decode(ReadOnlySpan<byte> data) => Codec?.Decode(data, true, out _);

	public static Task<RenderBitmap?> DecodeAsync(byte[] data) => Codec?.DecodeAsync(data) ?? Task.FromResult<RenderBitmap?>(null);
}

/// <summary>
/// An image the scene draws: decoded pixels (turned into a platform image on first draw and kept with it), or a vector
/// picture drawn at any size.
/// </summary>
public sealed class RenderImage : IDisposable
{
	readonly RenderBitmap? _bitmap;
	Microsoft.Maui.Graphics.IImage? _platformImage;
	(object Key, Microsoft.Maui.Graphics.IImage? Image)? _filtered;

	RenderImage(RenderBitmap bitmap)
	{
		_bitmap = bitmap;
		Width = bitmap.Width;
		Height = bitmap.Height;
	}

	RenderImage(RenderPicture picture, int width, int height)
	{
		Picture = picture;
		Width = width;
		Height = height;
	}

	public int Width { get; }

	public int Height { get; }

	public RenderSizeI Size => new(Width, Height);

	/// <summary>
	/// The vector drawing of an image made from one (an SVG, a font glyph), drawn scaled into each destination at full
	/// resolution; its cull rect maps to the image's <see cref="Width"/> × <see cref="Height"/>.
	/// </summary>
	public RenderPicture? Picture { get; }

	/// <summary>The CPU pixels, when the image came from them (null for pictures).</summary>
	public RenderBitmap? Bitmap => _bitmap;

	public static RenderImage FromBitmap(RenderBitmap bitmap) => new(bitmap);

	/// <summary>An image drawn from a picture, <paramref name="width"/> × <paramref name="height"/> image pixels over its cull rect.</summary>
	public static RenderImage FromPicture(RenderPicture picture, int width, int height) => new(picture, Math.Max(1, width), Math.Max(1, height));

	public static RenderImage FromPixels(int width, int height, byte[] premultipliedRgba) => new(new RenderBitmap(width, height, premultipliedRgba));

	/// <summary>Decodes with the host's codec; null when the data isn't an image it reads.</summary>
	public static RenderImage? FromEncodedData(ReadOnlySpan<byte> data)
	{
		var bitmap = MgImaging.Decode(data);
		return bitmap is null ? null : new RenderImage(bitmap);
	}

	public static RenderImage? FromEncodedData(byte[] data) => FromEncodedData(data.AsSpan());

	/// <summary>Decodes with the host's codec, asynchronously where it must (the browser); null when the data isn't an image it reads.</summary>
	public static async Task<RenderImage?> FromEncodedDataAsync(byte[] data)
	{
		var bitmap = await MgImaging.DecodeAsync(data);
		return bitmap is null ? null : new RenderImage(bitmap);
	}

	bool _pixelsChanged;
	bool _dynamic;

	/// <summary>
	/// Tells the image its <see cref="Bitmap"/>'s pixels were written (a video source reusing one image for every
	/// frame): the platform image is updated, or remade, on its next draw.
	/// </summary>
	public void PixelsChanged()
	{
		_pixelsChanged = true;
		_dynamic = true;
		_filtered = null;
	}

	/// <summary>The platform image of the pixels, made on first use; null for pictures or without a platform canvas.</summary>
	internal Microsoft.Maui.Graphics.IImage? GetPlatformImage(IMgPlatformCanvas? platform)
	{
		if (_bitmap is null || platform is null)
			return _platformImage;
		if (_platformImage is not null && !_pixelsChanged)
			return _platformImage;
		if (_platformImage is not null && platform.UpdateImage(_platformImage, _bitmap))
		{
			_pixelsChanged = false;
			return _platformImage;
		}
		Release(_platformImage);
		_platformImage = _dynamic ? platform.CreateMutableImage(_bitmap) : platform.CreateImage(_bitmap);
		_pixelsChanged = false;
		return _platformImage;
	}

	/// <summary>
	/// The platform image of the pixels with <paramref name="filter"/> applied (a tinted icon), kept for the last filter
	/// it was drawn with (compared by value).
	/// </summary>
	internal Microsoft.Maui.Graphics.IImage? GetFilteredPlatformImage(IMgPlatformCanvas? platform, RenderColorFilter filter)
	{
		if (_bitmap is null || platform is null)
			return null;
		var key = ColorFilters.Key(filter);
		if (_filtered is { } cached && Equals(cached.Key, key))
			return cached.Image;
		var image = platform.CreateImage(ColorFilters.Apply(_bitmap, filter));
		Release(_filtered?.Image);
		_filtered = (key, image);
		return image;
	}

	public void Dispose()
	{
		Release(_platformImage);
		_platformImage = null;
		Release(_filtered?.Image);
		_filtered = null;
		Picture?.Dispose();
	}

	/// <summary>Through the platform, which may hold the image while kept frames still draw it (see <see cref="IMgPlatformCanvas.ReleaseImage"/>).</summary>
	static void Release(Microsoft.Maui.Graphics.IImage? image)
	{
		if (image is null)
			return;
		if (MgGraphics.Platform is { } platform)
			platform.ReleaseImage(image);
		else
			(image as IDisposable)?.Dispose();
	}
}
