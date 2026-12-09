using System.Buffers.Binary;
using System.IO.Compression;
using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;

namespace Microsoft.Maui.Platform.Impeller;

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

/// <summary>How an encoded image is stored, for <see cref="IImpellerImageCodec.Encode"/>.</summary>
public enum RenderImageFormat
{
	Png,
	Jpeg,
}

/// <summary>The platform's image codecs (ImageIO, BitmapFactory, WIC, gdk-pixbuf), set by the host.</summary>
public interface IImpellerImageCodec
{
	/// <summary>
	/// Decodes PNG, JPEG, GIF (first frame), WebP, HEIC... to premultiplied RGBA, upright (EXIF orientation applied
	/// unless <paramref name="applyOrientation"/> is false), or null when it can't. <paramref name="orientation"/> is
	/// the EXIF orientation the data carried (1 = upright).
	/// </summary>
	RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation);

	/// <summary>Encodes a bitmap, or null when the platform can't write the format.</summary>
	byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality);
}

/// <summary>Image decoding entry point (the host sets <see cref="Codec"/>).</summary>
public static class ImpellerImaging
{
	public static IImpellerImageCodec? Codec { get; set; }

	public static RenderBitmap? Decode(ReadOnlySpan<byte> data) => Codec?.Decode(data, true, out _);

	/// <summary>
	/// An asynchronous decoder, for hosts whose platform decodes only asynchronously (the browser's createImageBitmap):
	/// image loading, which is asynchronous anyway, uses it when <see cref="Codec"/> can't read the data.
	/// </summary>
	public static Func<byte[], Task<RenderBitmap?>>? AsyncDecoder { get; set; }

	/// <summary>Decodes with <see cref="Codec"/>, else <see cref="AsyncDecoder"/>; null when neither reads the data.</summary>
	public static async Task<RenderBitmap?> DecodeAsync(byte[] data)
	{
		var bitmap = Decode(data);
		if (bitmap is null && AsyncDecoder is { } decoder)
			bitmap = await decoder(data);
		return bitmap;
	}
}

/// <summary>
/// An image the scene draws: decoded pixels uploaded to a GPU texture on first draw, or a texture a host made
/// (a video or camera frame).
/// </summary>
public sealed class RenderImage : IDisposable
{
	RenderBitmap? _bitmap;
	ImpellerTexture _texture;
	ImpellerContext _textureContext;
	readonly bool _ownsTexture;

	RenderImage(RenderBitmap bitmap)
	{
		_bitmap = bitmap;
		Width = bitmap.Width;
		Height = bitmap.Height;
		_ownsTexture = true;
	}

	RenderImage(RenderPicture picture, int width, int height)
	{
		Picture = picture;
		Width = width;
		Height = height;
	}

	RenderImage(ImpellerTexture texture, int width, int height, bool owns)
	{
		_texture = texture;
		_textureContext = ImpellerGraphics.Context;
		Width = width;
		Height = height;
		_ownsTexture = owns;
	}

	public int Width { get; }

	public int Height { get; }

	public RenderSizeI Size => new(Width, Height);

	/// <summary>
	/// The vector drawing of an image made from one (an SVG, a font glyph), drawn scaled into each destination at full
	/// resolution; its cull rect maps to the image's <see cref="Width"/> × <see cref="Height"/>.
	/// </summary>
	public RenderPicture? Picture { get; }

	/// <summary>The CPU pixels, when the image came from them (null for host textures and pictures).</summary>
	public RenderBitmap? Bitmap => _bitmap;

	public static RenderImage FromBitmap(RenderBitmap bitmap) => new(bitmap);

	/// <summary>An image drawn from a picture, <paramref name="width"/> × <paramref name="height"/> image pixels over its cull rect.</summary>
	public static RenderImage FromPicture(RenderPicture picture, int width, int height) => new(picture, Math.Max(1, width), Math.Max(1, height));

	public static RenderImage FromPixels(int width, int height, byte[] premultipliedRgba) => new(new RenderBitmap(width, height, premultipliedRgba));

	/// <summary>Decodes with the host's codec; null when the data isn't an image it reads.</summary>
	public static RenderImage? FromEncodedData(ReadOnlySpan<byte> data)
	{
		var bitmap = ImpellerImaging.Decode(data);
		return bitmap is null ? null : new RenderImage(bitmap);
	}

	public static RenderImage? FromEncodedData(byte[] data) => FromEncodedData(data.AsSpan());

	/// <summary>Wraps a texture the host made; with <paramref name="takeOwnership"/>, it's released with the image.</summary>
	public static RenderImage FromTexture(ImpellerTexture texture, int width, int height, bool takeOwnership)
		=> new(texture, width, height, takeOwnership);

	/// <summary>The GPU texture on the current context, uploading the pixels on first use. Null when there's no context.</summary>
	internal unsafe ImpellerTexture GetTexture()
	{
		var context = ImpellerGraphics.Context;
		if (!_texture.IsNull && (_textureContext == context || _bitmap is null))
			return _texture;
		if (context.IsNull || _bitmap is null)
			return default;
		ReleaseTexture();
		var descriptor = new ImpellerTextureDescriptor
		{
			pixel_format = ImpellerPixelFormat.RGBA8888,
			size = new ImpellerISize { width = Width, height = Height },
			mip_count = 1,
		};
		fixed (byte* pixels = _bitmap.Pixels)
		{
			// Impeller copies the pixels when there is no release callback to wait for.
			var mapping = new ImpellerMapping { data = pixels, length = (ulong)(Width * Height * 4) };
			_texture = ImpellerTextureCreateWithContentsNew(context, &descriptor, &mapping, 0);
		}
		_textureContext = context;
		return _texture;
	}

	void ReleaseTexture()
	{
		if (!_texture.IsNull && _ownsTexture)
			ImpellerTextureRelease(_texture);
		_texture = default;
	}

	public void Dispose()
	{
		ReleaseTexture();
		Picture?.Dispose();
		GC.SuppressFinalize(this);
	}

	~RenderImage() => ReleaseTexture();
}

/// <summary>Recorded drawing (an Impeller display list), replayed with <see cref="ImpellerCanvas.DrawPicture(RenderPicture, RenderPaint?)"/>.</summary>
public sealed class RenderPicture : IDisposable
{
	ImpellerDisplayList _displayList;

	internal RenderPicture(ImpellerDisplayList displayList, RenderRect cullRect)
	{
		_displayList = displayList;
		CullRect = cullRect;
	}

	public RenderRect CullRect { get; }

	internal ImpellerDisplayList DisplayList => _displayList;

	public void Dispose()
	{
		Release();
		GC.SuppressFinalize(this);
	}

	void Release()
	{
		if (!_displayList.IsNull)
			ImpellerDisplayListRelease(_displayList);
		_displayList = default;
	}

	~RenderPicture() => Release();
}
