using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Media;

/// <summary>Pixel helpers the hosts' cameras share: luminance for analyzers and upright JPEG stills.</summary>
public static class SkiaCameraFrames
{
	/// <summary>The integer step that brings a <paramref name="width"/> × <paramref name="height"/> frame's longer side to at most <paramref name="maxSide"/>.</summary>
	public static int Step(int width, int height, int maxSide)
	{
		var longer = Math.Max(width, height);
		if (maxSide <= 0 || longer <= maxSide)
			return 1;
		return (longer + maxSide - 1) / maxSide;
	}

	/// <summary>
	/// A grey plane from an 8-bit plane (a camera's Y plane): every <paramref name="step"/>th row and column, each
	/// output byte the average of its <paramref name="step"/> × <paramref name="step"/> block (so fine bars don't alias).
	/// </summary>
	public static byte[] DownscalePlane(ReadOnlySpan<byte> plane, int width, int height, int rowStride, int pixelStride, int step, out int outWidth, out int outHeight)
	{
		step = Math.Max(1, step);
		outWidth = width / step;
		outHeight = height / step;
		var result = new byte[outWidth * outHeight];
		var area = step * step;
		for (var y = 0; y < outHeight; y++)
		{
			var row = y * outWidth;
			for (var x = 0; x < outWidth; x++)
			{
				var sum = 0;
				for (var dy = 0; dy < step; dy++)
				{
					var offset = (y * step + dy) * rowStride + x * step * pixelStride;
					for (var dx = 0; dx < step; dx++)
						sum += plane[offset + dx * pixelStride];
				}
				result[row + x] = (byte)(sum / area);
			}
		}
		return result;
	}

	/// <summary>A grey plane from BGRA (or RGBA with <paramref name="bgra"/> false) pixels, downscaled by <paramref name="step"/> (block averages).</summary>
	public static byte[] LuminanceFromColor(ReadOnlySpan<byte> pixels, int width, int height, int rowStride, bool bgra, int step, out int outWidth, out int outHeight)
	{
		step = Math.Max(1, step);
		outWidth = width / step;
		outHeight = height / step;
		var result = new byte[outWidth * outHeight];
		var area = step * step;
		var r = bgra ? 2 : 0;
		var b = bgra ? 0 : 2;
		for (var y = 0; y < outHeight; y++)
		{
			var row = y * outWidth;
			for (var x = 0; x < outWidth; x++)
			{
				var sum = 0;
				for (var dy = 0; dy < step; dy++)
				{
					var offset = (y * step + dy) * rowStride + x * step * 4;
					for (var dx = 0; dx < step; dx++)
					{
						var p = offset + dx * 4;
						// BT.601 luma in fixed point: (77 R + 150 G + 29 B) / 256.
						sum += (77 * pixels[p + r] + 150 * pixels[p + 1] + 29 * pixels[p + b]) >> 8;
					}
				}
				result[row + x] = (byte)(sum / area);
			}
		}
		return result;
	}

	/// <summary>A JPEG the right way up: an EXIF orientation (phone cameras write one) is applied to the pixels.</summary>
	public static SkiaPhoto UprightJpeg(byte[] jpeg, double quality)
	{
		using var codec = SKCodec.Create(new SKMemoryStream(jpeg));
		if (codec is null)
			return new SkiaPhoto(jpeg, 0, 0);
		var info = codec.Info;
		var origin = codec.EncodedOrigin;
		if (origin == SKEncodedOrigin.TopLeft)
			return new SkiaPhoto(jpeg, info.Width, info.Height);

		using var bitmap = SKBitmap.Decode(codec);
		if (bitmap is null)
			return new SkiaPhoto(jpeg, info.Width, info.Height);
		var sideways = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
		var width = sideways ? bitmap.Height : bitmap.Width;
		var height = sideways ? bitmap.Width : bitmap.Height;
		using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
		if (surface is null)
			return new SkiaPhoto(jpeg, info.Width, info.Height);
		var canvas = surface.Canvas;
		canvas.Translate(width / 2f, height / 2f);
		var degrees = origin switch
		{
			SKEncodedOrigin.BottomRight or SKEncodedOrigin.BottomLeft => 180,
			SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftTop => 90,
			SKEncodedOrigin.LeftBottom or SKEncodedOrigin.RightBottom => 270,
			_ => 0,
		};
		canvas.RotateDegrees(degrees);
		// The mirrored origins flip as well (front cameras can write them).
		if (origin is SKEncodedOrigin.TopRight or SKEncodedOrigin.BottomLeft or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom)
			canvas.Scale(-1, 1);
		using (var source = SKImage.FromBitmap(bitmap))
			canvas.DrawImage(source, -bitmap.Width / 2f, -bitmap.Height / 2f, new SKSamplingOptions(SKFilterMode.Linear));
		using var image = surface.Snapshot();
		using var data = image.Encode(SKEncodedImageFormat.Jpeg, (int)Math.Round(quality * 100));
		return data is null ? new SkiaPhoto(jpeg, info.Width, info.Height) : new SkiaPhoto(data.ToArray(), width, height);
	}

	/// <summary>Rotates a JPEG's pixels clockwise by <paramref name="degrees"/> (0, 90, 180, 270), after any EXIF orientation.</summary>
	public static SkiaPhoto RotateJpeg(byte[] jpeg, int degrees, double quality)
	{
		var upright = UprightJpeg(jpeg, quality);
		degrees = ((degrees % 360) + 360) % 360;
		if (degrees == 0)
			return upright;
		using var bitmap = SKBitmap.Decode(upright.Data);
		if (bitmap is null)
			return upright;
		var sideways = degrees is 90 or 270;
		var width = sideways ? bitmap.Height : bitmap.Width;
		var height = sideways ? bitmap.Width : bitmap.Height;
		using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
		if (surface is null)
			return upright;
		surface.Canvas.Translate(width / 2f, height / 2f);
		surface.Canvas.RotateDegrees(degrees);
		using (var source = SKImage.FromBitmap(bitmap))
			surface.Canvas.DrawImage(source, -bitmap.Width / 2f, -bitmap.Height / 2f, new SKSamplingOptions(SKFilterMode.Linear));
		using var image = surface.Snapshot();
		using var data = image.Encode(SKEncodedImageFormat.Jpeg, (int)Math.Round(quality * 100));
		return data is null ? upright : new SkiaPhoto(data.ToArray(), width, height);
	}
}
