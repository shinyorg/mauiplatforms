using CoreGraphics;
using Foundation;
using ImageIO;
using Microsoft.Maui.Platform.Impeller.Interop;

namespace Microsoft.Maui.Platform.Impeller.Apple;

/// <summary>
/// Image decoding and encoding through ImageIO (macOS and iOS): every format the system reads (PNG, JPEG, GIF, HEIC,
/// WebP, TIFF...), decoded into premultiplied RGBA by drawing into a CoreGraphics bitmap context.
/// </summary>
public sealed unsafe class AppleImageCodec : IImpellerImageCodec
{
	public RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation)
	{
		orientation = 1;
		if (data.Length == 0)
			return null;
		using var nsData = NSData.FromArray(data.ToArray());
		using var source = CGImageSource.FromData(nsData);
		if (source is null || source.ImageCount == 0)
			return null;

		var properties = source.CopyProperties(new CGImageOptions(), 0);
		if (properties?.ValueForKey(ImageIO.CGImageProperties.Orientation) is NSNumber number)
			orientation = number.Int32Value;

		CGImage? image;
		if (applyOrientation && orientation > 1)
		{
			// The thumbnail API applies the EXIF transform; at the image's own size it's the whole image, upright.
			var width = (properties?.ValueForKey(ImageIO.CGImageProperties.PixelWidth) as NSNumber)?.Int32Value ?? 0;
			var height = (properties?.ValueForKey(ImageIO.CGImageProperties.PixelHeight) as NSNumber)?.Int32Value ?? 0;
			image = source.CreateThumbnail(0, new CGImageThumbnailOptions
			{
				CreateThumbnailFromImageAlways = true,
				CreateThumbnailWithTransform = true,
				MaxPixelSize = Math.Max(width, height),
			});
		}
		else
		{
			image = source.CreateImage(0, new CGImageOptions());
		}
		if (image is null)
			return null;
		using (image)
			return ToBitmap(image);
	}

	/// <summary>A CGImage's pixels as premultiplied RGBA.</summary>
	public static RenderBitmap? ToBitmap(CGImage image)
	{
		var width = (int)image.Width;
		var height = (int)image.Height;
		if (width <= 0 || height <= 0)
			return null;
		var bitmap = new RenderBitmap(width, height);
		fixed (byte* pixels = bitmap.Pixels)
		{
			using var colorSpace = CGColorSpace.CreateSrgb();
			using var context = new CGBitmapContext((nint)pixels, width, height, 8, width * 4, colorSpace, CGBitmapFlags.PremultipliedLast | CGBitmapFlags.ByteOrder32Big);
			context.DrawImage(new CGRect(0, 0, width, height), image);
		}
		return bitmap;
	}

	public byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality)
	{
		using var image = ToCGImage(bitmap);
		if (image is null)
			return null;
		using var output = new NSMutableData();
		var type = format == RenderImageFormat.Png ? "public.png" : "public.jpeg";
		using var destination = CGImageDestination.Create(output, type, 1);
		if (destination is null)
			return null;
		destination.AddImage(image, new CGImageDestinationOptions { LossyCompressionQuality = Math.Clamp(quality, 0, 100) / 100f });
		return destination.Close() ? output.ToArray() : null;
	}

	static CGImage? ToCGImage(RenderBitmap bitmap)
	{
		fixed (byte* pixels = bitmap.Pixels)
		{
			using var colorSpace = CGColorSpace.CreateSrgb();
			using var context = new CGBitmapContext((nint)pixels, bitmap.Width, bitmap.Height, 8, bitmap.RowBytes, colorSpace, CGBitmapFlags.PremultipliedLast | CGBitmapFlags.ByteOrder32Big);
			return context.ToImage();
		}
	}
}

/// <summary>The process's Impeller Metal context, shared by every window (macOS and iOS).</summary>
public static class AppleImpellerGraphics
{
	static readonly object Gate = new();
	static ImpellerContext s_context;

	/// <summary>The context on the system default Metal device, made on first use and set as <see cref="ImpellerGraphics.Context"/>.</summary>
	public static ImpellerContext Context
	{
		get
		{
			lock (Gate)
			{
				if (!s_context.IsNull)
					return s_context;
				ImpellerGraphics.EnsureCompatibleLibrary();
				var context = ImpellerApi.ImpellerContextCreateMetalNew(ImpellerApi.Version);
				if (context.IsNull)
					throw new PlatformNotSupportedException("Impeller couldn't create a Metal context.");
				ImpellerGraphics.SetContext(context);
				s_context = context;
				return s_context;
			}
		}
	}

	/// <summary>Sets up what the Impeller core asks of an Apple host: the GPU context, CoreText fonts and ImageIO codecs.</summary>
	public static void Configure()
	{
		_ = Context;
		ImpellerFonts.Provider ??= new AppleFontProvider();
		ImpellerImaging.Codec ??= new AppleImageCodec();
		// Color emoji through CoreText, as images: Impeller can't load Apple Color Emoji's bitmaps.
		ImpellerFonts.GlyphRasterizer ??= AppleGlyphRasterizer.Rasterize;
	}
}
