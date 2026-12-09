using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>
/// Image decoding and encoding with GDI+ (in every Windows: PNG, JPEG, GIF, BMP, TIFF, ICO), through its flat API over
/// in-memory COM streams: pixels are read as premultiplied BGRA (PixelFormat32bppPARGB) and swapped to RGBA, EXIF
/// orientation is applied with GdipImageRotateFlip, and PNG / JPEG are written with GDI+'s encoders.
/// </summary>
public sealed unsafe partial class WindowsImageCodec : IImpellerImageCodec
{
	const int PixelFormat32bppPARGB = 0x000E200B;
	const int ImageLockModeRead = 1;
	const int PropertyTagOrientation = 0x0112;

	static readonly Guid PngEncoder = new("557cf406-1a04-11d3-9a73-0000f81ef32e");
	static readonly Guid JpegEncoder = new("557cf401-1a04-11d3-9a73-0000f81ef32e");
	static readonly Guid EncoderQuality = new("1d5be4b5-fa4a-452d-9cdd-5db35105e7eb");

	static readonly object Gate = new();
	static bool s_started;

	static void EnsureStarted()
	{
		lock (Gate)
		{
			if (s_started)
				return;
			var input = new GdiplusStartupInput { GdiplusVersion = 1 };
			nuint token;
			s_started = GdiplusStartup(&token, &input, 0) == 0;
		}
	}

	public RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation)
	{
		orientation = 1;
		if (data.Length == 0)
			return null;
		EnsureStarted();
		nint stream;
		fixed (byte* bytes = data)
			stream = SHCreateMemStream(bytes, (uint)data.Length);
		if (stream == 0)
			return null;
		nint bitmap = 0;
		try
		{
			if (GdipCreateBitmapFromStream(stream, &bitmap) != 0 || bitmap == 0)
				return null;
			orientation = Orientation(bitmap);
			if (applyOrientation && orientation > 1)
				GdipImageRotateFlip(bitmap, RotateFlip(orientation));
			return ReadPixels(bitmap);
		}
		finally
		{
			if (bitmap != 0)
				GdipDisposeImage(bitmap);
			Release(stream);
		}
	}

	static int Orientation(nint image)
	{
		uint size;
		if (GdipGetPropertyItemSize(image, PropertyTagOrientation, &size) != 0 || size < (uint)sizeof(PropertyItem))
			return 1;
		var buffer = stackalloc byte[(int)size];
		if (GdipGetPropertyItem(image, PropertyTagOrientation, size, buffer) != 0)
			return 1;
		var item = (PropertyItem*)buffer;
		var value = item->Value == null || item->Length < 2 ? 1 : *(ushort*)item->Value;
		return value is >= 1 and <= 8 ? value : 1;
	}

	/// <summary>GDI+'s RotateFlipType that turns an EXIF orientation upright.</summary>
	static int RotateFlip(int orientation) => orientation switch
	{
		2 => 4, // RotateNoneFlipX
		3 => 2, // Rotate180FlipNone
		4 => 6, // RotateNoneFlipY (Rotate180FlipX)
		5 => 5, // Rotate90FlipX
		6 => 1, // Rotate90FlipNone
		7 => 7, // Rotate270FlipX
		8 => 3, // Rotate270FlipNone
		_ => 0,
	};

	static RenderBitmap? ReadPixels(nint bitmap)
	{
		uint width, height;
		GdipGetImageWidth(bitmap, &width);
		GdipGetImageHeight(bitmap, &height);
		if (width == 0 || height == 0)
			return null;
		var rect = new GpRect { Width = (int)width, Height = (int)height };
		BitmapData locked;
		if (GdipBitmapLockBits(bitmap, &rect, ImageLockModeRead, PixelFormat32bppPARGB, &locked) != 0)
			return null;
		try
		{
			var result = new RenderBitmap((int)width, (int)height);
			var output = result.Pixels;
			for (var y = 0; y < (int)height; y++)
			{
				var row = (byte*)locked.Scan0 + (long)y * locked.Stride;
				var o = y * (int)width * 4;
				for (var x = 0; x < (int)width; x++)
				{
					var p = row + x * 4;
					output[o] = p[2];
					output[o + 1] = p[1];
					output[o + 2] = p[0];
					output[o + 3] = p[3];
					o += 4;
				}
			}
			return result;
		}
		finally
		{
			GdipBitmapUnlockBits(bitmap, &locked);
		}
	}

	public byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality)
	{
		EnsureStarted();
		// Premultiplied RGBA to GDI+'s premultiplied BGRA.
		var bgra = new byte[bitmap.Pixels.Length];
		for (var i = 0; i + 3 < bgra.Length; i += 4)
		{
			bgra[i] = bitmap.Pixels[i + 2];
			bgra[i + 1] = bitmap.Pixels[i + 1];
			bgra[i + 2] = bitmap.Pixels[i];
			bgra[i + 3] = bitmap.Pixels[i + 3];
		}
		var stream = SHCreateMemStream(null, 0);
		if (stream == 0)
			return null;
		nint image = 0;
		try
		{
			fixed (byte* pixels = bgra)
			{
				if (GdipCreateBitmapFromScan0(bitmap.Width, bitmap.Height, bitmap.RowBytes, PixelFormat32bppPARGB, pixels, &image) != 0)
					return null;
				var encoder = format == RenderImageFormat.Png ? PngEncoder : JpegEncoder;
				var level = (uint)Math.Clamp(quality, 0, 100);
				var parameters = new EncoderParameters
				{
					Count = 1,
					Parameter = new EncoderParameter { Guid = EncoderQuality, NumberOfValues = 1, Type = 4, Value = &level },
				};
				if (GdipSaveImageToStream(image, stream, &encoder, format == RenderImageFormat.Png ? null : &parameters) != 0)
					return null;
			}
			return ReadStream(stream);
		}
		finally
		{
			if (image != 0)
				GdipDisposeImage(image);
			Release(stream);
		}
	}

	// ── IStream through its vtable (IUnknown 0-2, ISequentialStream Read 3, IStream Seek 5) ──

	static byte[]? ReadStream(nint stream)
	{
		var vtable = *(nint**)stream;
		var seek = (delegate* unmanaged[Stdcall]<nint, long, uint, ulong*, int>)vtable[5];
		var read = (delegate* unmanaged[Stdcall]<nint, void*, uint, uint*, int>)vtable[3];
		ulong end;
		if (seek(stream, 0, 2, &end) != 0 || seek(stream, 0, 0, null) != 0)
			return null;
		var result = new byte[(int)end];
		uint count;
		fixed (byte* buffer = result)
		{
			if (read(stream, buffer, (uint)result.Length, &count) != 0)
				return null;
		}
		return count == result.Length ? result : result.AsSpan(0, (int)count).ToArray();
	}

	static void Release(nint unknown)
	{
		var vtable = *(nint**)unknown;
		((delegate* unmanaged[Stdcall]<nint, uint>)vtable[2])(unknown);
	}

	[StructLayout(LayoutKind.Sequential)]
	struct GdiplusStartupInput
	{
		public uint GdiplusVersion;
		public nint DebugEventCallback;
		public int SuppressBackgroundThread;
		public int SuppressExternalCodecs;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct GpRect
	{
		public int X, Y, Width, Height;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct BitmapData
	{
		public uint Width, Height;
		public int Stride;
		public int PixelFormat;
		public void* Scan0;
		public nuint Reserved;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct PropertyItem
	{
		public int Id;
		public int Length;
		public short Type;
		public void* Value;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct EncoderParameter
	{
		public Guid Guid;
		public uint NumberOfValues;
		public uint Type;
		public void* Value;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct EncoderParameters
	{
		public uint Count;
		public EncoderParameter Parameter;
	}

	const string GdiPlus = "gdiplus.dll";

	[LibraryImport(GdiPlus)]
	private static partial int GdiplusStartup(nuint* token, GdiplusStartupInput* input, nint output);

	[LibraryImport(GdiPlus)]
	private static partial int GdipCreateBitmapFromStream(nint stream, nint* bitmap);

	[LibraryImport(GdiPlus)]
	private static partial int GdipCreateBitmapFromScan0(int width, int height, int stride, int format, byte* scan0, nint* bitmap);

	[LibraryImport(GdiPlus)]
	private static partial int GdipDisposeImage(nint image);

	[LibraryImport(GdiPlus)]
	private static partial int GdipGetImageWidth(nint image, uint* width);

	[LibraryImport(GdiPlus)]
	private static partial int GdipGetImageHeight(nint image, uint* height);

	[LibraryImport(GdiPlus)]
	private static partial int GdipGetPropertyItemSize(nint image, int propId, uint* size);

	[LibraryImport(GdiPlus)]
	private static partial int GdipGetPropertyItem(nint image, int propId, uint size, byte* buffer);

	[LibraryImport(GdiPlus)]
	private static partial int GdipImageRotateFlip(nint image, int rotateFlip);

	[LibraryImport(GdiPlus)]
	private static partial int GdipBitmapLockBits(nint bitmap, GpRect* rect, int flags, int format, BitmapData* data);

	[LibraryImport(GdiPlus)]
	private static partial int GdipBitmapUnlockBits(nint bitmap, BitmapData* data);

	[LibraryImport(GdiPlus)]
	private static partial int GdipSaveImageToStream(nint image, nint stream, Guid* encoder, EncoderParameters* parameters);

	[LibraryImport("shlwapi.dll")]
	private static partial nint SHCreateMemStream(byte* data, uint size);
}
