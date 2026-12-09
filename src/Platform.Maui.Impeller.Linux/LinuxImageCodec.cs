using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Impeller.Linux;

/// <summary>
/// Image decoding and encoding with GdkPixbuf (GTK's image library: PNG, JPEG, GIF, WebP, SVG, TIFF... through its
/// loaders), EXIF orientation applied by gdk_pixbuf_apply_embedded_orientation, encoding with gdk_pixbuf_save_to_bufferv.
/// </summary>
public sealed unsafe partial class LinuxImageCodec : IImpellerImageCodec
{
	const string PixbufLib = "libgdk_pixbuf-2.0.so.0";
	const string GObjectLib = "libgobject-2.0.so.0";
	const string GLibLib = "libglib-2.0.so.0";

	public RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation)
	{
		orientation = 1;
		if (data.Length == 0)
			return null;
		var loader = gdk_pixbuf_loader_new();
		if (loader == 0)
			return null;
		try
		{
			nint error = 0;
			bool written;
			fixed (byte* bytes = data)
				written = gdk_pixbuf_loader_write(loader, bytes, (nuint)data.Length, &error) != 0;
			FreeError(error);
			error = 0;
			var closed = gdk_pixbuf_loader_close(loader, &error) != 0;
			FreeError(error);
			if (!written || !closed)
				return null;
			var pixbuf = gdk_pixbuf_loader_get_pixbuf(loader);
			if (pixbuf == 0)
				return null;
			var option = Marshal.PtrToStringUTF8(gdk_pixbuf_get_option(pixbuf, "orientation"));
			if (int.TryParse(option, out var exif) && exif is >= 1 and <= 8)
				orientation = exif;
			if (!applyOrientation || orientation == 1)
				return ToBitmap(pixbuf);
			var upright = gdk_pixbuf_apply_embedded_orientation(pixbuf);
			try
			{
				return upright == 0 ? ToBitmap(pixbuf) : ToBitmap(upright);
			}
			finally
			{
				if (upright != 0)
					g_object_unref(upright);
			}
		}
		finally
		{
			g_object_unref(loader);
		}
	}

	/// <summary>A pixbuf's pixels (RGB or unpremultiplied RGBA rows with padding) as premultiplied RGBA.</summary>
	static RenderBitmap? ToBitmap(nint pixbuf)
	{
		var width = gdk_pixbuf_get_width(pixbuf);
		var height = gdk_pixbuf_get_height(pixbuf);
		var stride = gdk_pixbuf_get_rowstride(pixbuf);
		var channels = gdk_pixbuf_get_n_channels(pixbuf);
		var pixels = gdk_pixbuf_read_pixels(pixbuf);
		if (width <= 0 || height <= 0 || pixels == null || channels is not (3 or 4))
			return null;
		var bitmap = new RenderBitmap(width, height);
		var output = bitmap.Pixels;
		for (var y = 0; y < height; y++)
		{
			var row = pixels + (long)y * stride;
			var o = y * width * 4;
			for (var x = 0; x < width; x++)
			{
				var p = row + x * channels;
				output[o] = p[0];
				output[o + 1] = p[1];
				output[o + 2] = p[2];
				output[o + 3] = channels == 4 ? p[3] : (byte)255;
				o += 4;
			}
		}
		if (channels == 4)
			RenderBitmap.Premultiply(output);
		return bitmap;
	}

	public byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality)
	{
		var png = format == RenderImageFormat.Png;
		// GdkPixbuf holds unpremultiplied RGBA (JPEG drops the alpha: RGB rows).
		var channels = png ? 4 : 3;
		var stride = bitmap.Width * channels;
		var data = new byte[stride * bitmap.Height];
		var source = bitmap.Pixels;
		for (int i = 0, o = 0; i + 3 < bitmap.Width * bitmap.Height * 4; i += 4, o += channels)
		{
			var a = source[i + 3];
			for (var c = 0; c < 3; c++)
				data[o + c] = a is 0 or 255 ? source[i + c] : (byte)Math.Min(255, (source[i + c] * 255 + a / 2) / a);
			if (png)
				data[o + 3] = a;
		}
		fixed (byte* pixels = data)
		{
			var pixbuf = gdk_pixbuf_new_from_data(pixels, 0, png ? 1 : 0, 8, bitmap.Width, bitmap.Height, stride, 0, 0);
			if (pixbuf == 0)
				return null;
			try
			{
				var quality100 = Math.Clamp(quality, 0, 100).ToString(System.Globalization.CultureInfo.InvariantCulture);
				var keys = png ? Array.Empty<string?>() : new string?[] { "quality" };
				var values = png ? Array.Empty<string?>() : new string?[] { quality100 };
				byte* buffer;
				nuint size;
				nint error = 0;
				var saved = gdk_pixbuf_save_to_bufferv(pixbuf, &buffer, &size, png ? "png" : "jpeg", [.. keys, null], [.. values, null], &error) != 0;
				FreeError(error);
				if (!saved)
					return null;
				try
				{
					return new ReadOnlySpan<byte>(buffer, (int)size).ToArray();
				}
				finally
				{
					g_free(buffer);
				}
			}
			finally
			{
				g_object_unref(pixbuf);
			}
		}
	}

	static void FreeError(nint error)
	{
		if (error != 0)
			g_error_free(error);
	}

	[LibraryImport(PixbufLib)]
	private static partial nint gdk_pixbuf_loader_new();

	[LibraryImport(PixbufLib)]
	private static partial int gdk_pixbuf_loader_write(nint loader, byte* buffer, nuint count, nint* error);

	[LibraryImport(PixbufLib)]
	private static partial int gdk_pixbuf_loader_close(nint loader, nint* error);

	[LibraryImport(PixbufLib)]
	private static partial nint gdk_pixbuf_loader_get_pixbuf(nint loader);

	[LibraryImport(PixbufLib, StringMarshalling = StringMarshalling.Utf8)]
	private static partial nint gdk_pixbuf_get_option(nint pixbuf, string key);

	[LibraryImport(PixbufLib)]
	private static partial nint gdk_pixbuf_apply_embedded_orientation(nint pixbuf);

	[LibraryImport(PixbufLib)]
	private static partial int gdk_pixbuf_get_width(nint pixbuf);

	[LibraryImport(PixbufLib)]
	private static partial int gdk_pixbuf_get_height(nint pixbuf);

	[LibraryImport(PixbufLib)]
	private static partial int gdk_pixbuf_get_rowstride(nint pixbuf);

	[LibraryImport(PixbufLib)]
	private static partial int gdk_pixbuf_get_n_channels(nint pixbuf);

	[LibraryImport(PixbufLib)]
	private static partial byte* gdk_pixbuf_read_pixels(nint pixbuf);

	[LibraryImport(PixbufLib)]
	private static partial nint gdk_pixbuf_new_from_data(byte* data, int colorspace, int hasAlpha, int bitsPerSample, int width, int height, int rowstride, nint destroy, nint destroyData);

	[LibraryImport(PixbufLib, StringMarshalling = StringMarshalling.Utf8)]
	private static partial int gdk_pixbuf_save_to_bufferv(nint pixbuf, byte** buffer, nuint* size, string type, string?[] keys, string?[] values, nint* error);

	[LibraryImport(GObjectLib)]
	private static partial void g_object_unref(nint obj);

	[LibraryImport(GLibLib)]
	private static partial void g_free(void* memory);

	[LibraryImport(GLibLib)]
	private static partial void g_error_free(nint error);
}
