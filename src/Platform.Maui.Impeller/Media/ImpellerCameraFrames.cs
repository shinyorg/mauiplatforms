
namespace Microsoft.Maui.Platform.Impeller.Media;

/// <summary>Pixel helpers the hosts' cameras share: luminance for analyzers and upright JPEG stills.</summary>
public static class ImpellerCameraFrames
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
	public static ImpellerPhoto UprightJpeg(byte[] jpeg, double quality)
	{
		if (ImpellerImaging.Codec is not { } codec || codec.Decode(jpeg, applyOrientation: false, out var orientation) is not { } bitmap)
			return new ImpellerPhoto(jpeg, 0, 0);
		if (orientation <= 1)
			return new ImpellerPhoto(jpeg, bitmap.Width, bitmap.Height);
		// EXIF orientations: 2 mirror, 3 180°, 4 180° + mirror, 5 90° + mirror, 6 90°, 7 270° + mirror, 8 270°.
		var (degrees, mirror) = orientation switch
		{
			2 => (0, true),
			3 => (180, false),
			4 => (180, true),
			5 => (90, true),
			6 => (90, false),
			7 => (270, true),
			8 => (270, false),
			_ => (0, false),
		};
		var upright = bitmap.Transformed(degrees, mirror);
		var data = codec.Encode(upright, RenderImageFormat.Jpeg, (int)Math.Round(quality * 100));
		return data is null ? new ImpellerPhoto(jpeg, bitmap.Width, bitmap.Height) : new ImpellerPhoto(data, upright.Width, upright.Height);
	}

	/// <summary>Rotates a JPEG's pixels clockwise by <paramref name="degrees"/> (0, 90, 180, 270), after any EXIF orientation.</summary>
	public static ImpellerPhoto RotateJpeg(byte[] jpeg, int degrees, double quality)
	{
		var upright = UprightJpeg(jpeg, quality);
		degrees = ((degrees % 360) + 360) % 360;
		if (degrees == 0 || ImpellerImaging.Codec is not { } codec || codec.Decode(upright.Data, applyOrientation: false, out _) is not { } bitmap)
			return upright;
		var rotated = bitmap.Transformed(degrees);
		var data = codec.Encode(rotated, RenderImageFormat.Jpeg, (int)Math.Round(quality * 100));
		return data is null ? upright : new ImpellerPhoto(data, rotated.Width, rotated.Height);
	}
}
