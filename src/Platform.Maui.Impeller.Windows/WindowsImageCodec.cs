using Microsoft.Maui.Platform.Impeller.Windows.Interop;

namespace Microsoft.Maui.Platform.Impeller.Windows;

/// <summary>
/// Image decoding and encoding with the Windows Imaging Component (WIC): PNG, JPEG, GIF (first frame), BMP, TIFF, ICO,
/// and WebP / HEIF where their codecs are installed, converted to premultiplied RGBA; the EXIF orientation of JPEGs is
/// read from their metadata and applied here. PNG is written by the core's encoder, JPEG by WIC.
/// </summary>
public sealed unsafe class WindowsImageCodec : IImpellerImageCodec
{
	static readonly Guid CLSID_WICImagingFactory = new("cacaf262-9370-4615-a13b-9f5539da4c0a");
	static readonly Guid IID_IWICImagingFactory = new("ec5ec8a9-c395-4314-9c77-54d7a935ff70");
	static readonly Guid GUID_WICPixelFormat32bppPRGBA = new("3cc4a650-a527-4d37-a916-3142c7ebedba");
	static readonly Guid GUID_WICPixelFormat24bppBGR = new("6fddc324-4e03-4bfe-b185-3d77768dc90c");
	static readonly Guid GUID_ContainerFormatJpeg = new("19e4a5aa-5662-4fc5-a0c0-1758028e1057");

	const int WICDecodeMetadataCacheOnDemand = 0;
	const int WICBitmapDitherTypeNone = 0;
	const int WICBitmapPaletteTypeCustom = 0;
	const int WICBitmapEncoderNoCache = 2;
	const ushort VT_UI2 = 18;
	const ushort VT_R4 = 4;

	readonly object _gate = new();
	nint _factory;

	nint Factory()
	{
		if (_factory != 0)
			return _factory;
		Com.EnsureInitialized();
		var clsid = CLSID_WICImagingFactory;
		var iid = IID_IWICImagingFactory;
		nint factory = 0;
		if (Com.CoCreateInstance(&clsid, 0, Com.CLSCTX_INPROC_SERVER, &iid, &factory) < 0)
			return 0;
		_factory = factory;
		return factory;
	}

	public RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation)
	{
		orientation = 1;
		if (data.IsEmpty)
			return null;
		Com.EnsureInitialized();
		nint factory;
		lock (_gate)
			factory = Factory();
		if (factory == 0)
			return null;
		nint stream = 0, decoder = 0, frame = 0, converter = 0;
		try
		{
			// IWICImagingFactory::CreateStream (slot 14); IWICStream::InitializeFromMemory (slot 16)
			if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Slot(factory, 14))(factory, &stream) < 0)
				return null;
			fixed (byte* bytes = data)
			{
				if (((delegate* unmanaged[Stdcall]<nint, byte*, uint, int>)Com.Slot(stream, 16))(stream, bytes, (uint)data.Length) < 0)
					return null;
				// IWICImagingFactory::CreateDecoderFromStream (slot 4); IWICBitmapDecoder::GetFrame (slot 13)
				if (((delegate* unmanaged[Stdcall]<nint, nint, Guid*, int, nint*, int>)Com.Slot(factory, 4))(factory, stream, null, WICDecodeMetadataCacheOnDemand, &decoder) < 0)
					return null;
				if (((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Com.Slot(decoder, 13))(decoder, 0, &frame) < 0)
					return null;
				orientation = Orientation(frame);

				// IWICImagingFactory::CreateFormatConverter (slot 10); IWICFormatConverter::Initialize (slot 8)
				if (((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Slot(factory, 10))(factory, &converter) < 0)
					return null;
				var format = GUID_WICPixelFormat32bppPRGBA;
				if (((delegate* unmanaged[Stdcall]<nint, nint, Guid*, int, nint, double, int, int>)Com.Slot(converter, 8))(converter, frame, &format, WICBitmapDitherTypeNone, 0, 0, WICBitmapPaletteTypeCustom) < 0)
					return null;
				// IWICBitmapSource::GetSize (slot 3), CopyPixels (slot 7)
				uint width, height;
				if (((delegate* unmanaged[Stdcall]<nint, uint*, uint*, int>)Com.Slot(converter, 3))(converter, &width, &height) < 0 || width == 0 || height == 0)
					return null;
				var bitmap = new RenderBitmap((int)width, (int)height);
				fixed (byte* pixels = bitmap.Pixels)
				{
					if (((delegate* unmanaged[Stdcall]<nint, void*, uint, uint, byte*, int>)Com.Slot(converter, 7))(converter, null, width * 4, (uint)bitmap.Pixels.Length, pixels) < 0)
						return null;
				}
				return applyOrientation && orientation != 1 ? Orient(bitmap, orientation) : bitmap;
			}
		}
		finally
		{
			Com.Release(converter);
			Com.Release(frame);
			Com.Release(decoder);
			Com.Release(stream);
		}
	}

	/// <summary>The EXIF orientation of a frame (1 when it has none): JPEG's App1 IFD, else TIFF's IFD.</summary>
	static int Orientation(nint frame)
	{
		var reader = MetadataReader(frame);
		if (reader == 0)
			return 1;
		try
		{
			return new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" }.Select(query => Query(reader, query)).FirstOrDefault(value => value is >= 1 and <= 8, 1);
		}
		finally
		{
			Com.Release(reader);
		}
	}

	/// <summary>IWICBitmapFrameDecode::GetMetadataQueryReader (slot 8), or 0 when the frame has no metadata.</summary>
	static nint MetadataReader(nint frame)
	{
		nint reader = 0;
		return ((delegate* unmanaged[Stdcall]<nint, nint*, int>)Com.Slot(frame, 8))(frame, &reader) < 0 ? 0 : reader;
	}

	static int Query(nint reader, string query)
	{
		// PROPVARIANT: vt (2 bytes), 6 reserved, then the value.
		var variant = stackalloc byte[24];
		new Span<byte>(variant, 24).Clear();
		int hr;
		fixed (char* name = query)
		{
			// IWICMetadataQueryReader::GetMetadataByName (slot 5)
			hr = ((delegate* unmanaged[Stdcall]<nint, char*, void*, int>)Com.Slot(reader, 5))(reader, name, variant);
		}
		if (hr < 0)
			return 0;
		var value = *(ushort*)variant == VT_UI2 ? *(ushort*)(variant + 8) : 0;
		Com.PropVariantClear(variant);
		return value;
	}

	/// <summary>Turns a bitmap upright for an EXIF orientation (2-8: mirrored and/or rotated).</summary>
	internal static RenderBitmap Orient(RenderBitmap source, int orientation)
	{
		var swap = orientation >= 5;
		var width = swap ? source.Height : source.Width;
		var height = swap ? source.Width : source.Height;
		var result = new RenderBitmap(width, height);
		var input = source.Pixels;
		var output = result.Pixels;
		for (var y = 0; y < source.Height; y++)
		{
			for (var x = 0; x < source.Width; x++)
			{
				var (dx, dy) = orientation switch
				{
					2 => (source.Width - 1 - x, y),
					3 => (source.Width - 1 - x, source.Height - 1 - y),
					4 => (x, source.Height - 1 - y),
					5 => (y, x),
					6 => (source.Height - 1 - y, x),
					7 => (source.Height - 1 - y, source.Width - 1 - x),
					8 => (y, source.Width - 1 - x),
					_ => (x, y),
				};
				var from = (y * source.Width + x) * 4;
				var to = (dy * width + dx) * 4;
				output[to] = input[from];
				output[to + 1] = input[from + 1];
				output[to + 2] = input[from + 2];
				output[to + 3] = input[from + 3];
			}
		}
		return result;
	}

	public byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality)
		=> format == RenderImageFormat.Png ? bitmap.EncodePng() : EncodeJpeg(bitmap, quality);

	byte[]? EncodeJpeg(RenderBitmap bitmap, int quality)
	{
		Com.EnsureInitialized();
		nint factory;
		lock (_gate)
			factory = Factory();
		if (factory == 0)
			return null;
		nint stream = 0, encoder = 0, frame = 0, options = 0;
		try
		{
			if (Com.CreateStreamOnHGlobal(0, 1, &stream) < 0)
				return null;
			var container = GUID_ContainerFormatJpeg;
			// IWICImagingFactory::CreateEncoder (slot 8); IWICBitmapEncoder::Initialize (slot 3), CreateNewFrame (slot 10)
			if (((delegate* unmanaged[Stdcall]<nint, Guid*, Guid*, nint*, int>)Com.Slot(factory, 8))(factory, &container, null, &encoder) < 0)
				return null;
			if (((delegate* unmanaged[Stdcall]<nint, nint, int, int>)Com.Slot(encoder, 3))(encoder, stream, WICBitmapEncoderNoCache) < 0)
				return null;
			if (((delegate* unmanaged[Stdcall]<nint, nint*, nint*, int>)Com.Slot(encoder, 10))(encoder, &frame, &options) < 0)
				return null;
			SetQuality(options, Math.Clamp(quality, 1, 100) / 100f);
			// IWICBitmapFrameEncode::Initialize (3), SetSize (4), SetPixelFormat (6), WritePixels (10), Commit (12)
			if (((delegate* unmanaged[Stdcall]<nint, nint, int>)Com.Slot(frame, 3))(frame, options) < 0)
				return null;
			if (((delegate* unmanaged[Stdcall]<nint, uint, uint, int>)Com.Slot(frame, 4))(frame, (uint)bitmap.Width, (uint)bitmap.Height) < 0)
				return null;
			var pixelFormat = GUID_WICPixelFormat24bppBGR;
			if (((delegate* unmanaged[Stdcall]<nint, Guid*, int>)Com.Slot(frame, 6))(frame, &pixelFormat) < 0 || pixelFormat != GUID_WICPixelFormat24bppBGR)
				return null;
			var stride = bitmap.Width * 3;
			var bgr = Bgr(bitmap);
			fixed (byte* pixels = bgr)
			{
				if (((delegate* unmanaged[Stdcall]<nint, uint, uint, uint, byte*, int>)Com.Slot(frame, 10))(frame, (uint)bitmap.Height, (uint)stride, (uint)bgr.Length, pixels) < 0)
					return null;
			}
			if (((delegate* unmanaged[Stdcall]<nint, int>)Com.Slot(frame, 12))(frame) < 0)
				return null;
			// IWICBitmapEncoder::Commit (slot 11)
			if (((delegate* unmanaged[Stdcall]<nint, int>)Com.Slot(encoder, 11))(encoder) < 0)
				return null;
			return ReadAll(stream);
		}
		finally
		{
			Com.Release(options);
			Com.Release(frame);
			Com.Release(encoder);
			Com.Release(stream);
		}
	}

	/// <summary>Premultiplied RGBA to opaque BGR rows (JPEG has no alpha: transparent pixels come out black).</summary>
	static byte[] Bgr(RenderBitmap bitmap)
	{
		var input = bitmap.Pixels;
		var output = new byte[bitmap.Width * bitmap.Height * 3];
		for (int i = 0, o = 0; o < output.Length; i += 4, o += 3)
		{
			output[o] = input[i + 2];
			output[o + 1] = input[i + 1];
			output[o + 2] = input[i];
		}
		return output;
	}

	/// <summary>The JPEG encoder's "ImageQuality" option (IPropertyBag2::Write, slot 4), 0 to 1.</summary>
	static void SetQuality(nint options, float quality)
	{
		if (options == 0)
			return;
		// PROPBAG2 (x64/ARM64): dwType, vt, cfType, dwHint, pstrName, clsid = 40 bytes; VARIANT = 24 bytes.
		var bag = stackalloc byte[40];
		var variant = stackalloc byte[24];
		new Span<byte>(bag, 40).Clear();
		new Span<byte>(variant, 24).Clear();
		fixed (char* name = "ImageQuality")
		{
			*(ushort*)(bag + 4) = VT_R4;
			*(char**)(bag + 16) = name;
			*(ushort*)variant = VT_R4;
			*(float*)(variant + 8) = quality;
			((delegate* unmanaged[Stdcall]<nint, uint, void*, void*, int>)Com.Slot(options, 4))(options, 1, bag, variant);
		}
	}

	/// <summary>Everything written to an IStream: its length from IStream::Seek (slot 5), then IStream::Read (slot 3).</summary>
	static byte[]? ReadAll(nint stream)
	{
		ulong length;
		var seek = (delegate* unmanaged[Stdcall]<nint, long, uint, ulong*, int>)Com.Slot(stream, 5);
		if (seek(stream, 0, 1 /* STREAM_SEEK_CUR */, &length) < 0 || length == 0 || length > int.MaxValue)
			return null;
		ulong start;
		if (seek(stream, 0, 0 /* STREAM_SEEK_SET */, &start) < 0)
			return null;
		var bytes = new byte[length];
		uint read;
		fixed (byte* p = bytes)
		{
			if (((delegate* unmanaged[Stdcall]<nint, byte*, uint, uint*, int>)Com.Slot(stream, 3))(stream, p, (uint)length, &read) < 0 || read != length)
				return null;
		}
		return bytes;
	}
}
