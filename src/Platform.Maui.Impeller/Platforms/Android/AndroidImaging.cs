using Android.Graphics;
using Android.Runtime;
using Microsoft.Maui.Platform.Impeller.Text;
using AndroidTypeface = Android.Graphics.Typeface;
using Paint = Android.Graphics.Paint;

namespace Microsoft.Maui.Platform.Impeller.Android;

/// <summary>Copies between Android bitmaps (ARGB_8888: premultiplied RGBA bytes in memory) and <see cref="RenderBitmap"/>s.</summary>
internal static class AndroidBitmaps
{
	public static RenderBitmap? ToRenderBitmap(Bitmap bitmap)
	{
		var source = bitmap;
		if (bitmap.GetConfig() != Bitmap.Config.Argb8888)
			source = bitmap.Copy(Bitmap.Config.Argb8888!, false);
		if (source is null || source.Width <= 0 || source.Height <= 0)
			return null;
		try
		{
			var result = new RenderBitmap(source.Width, source.Height);
			using var buffer = Java.Nio.ByteBuffer.AllocateDirect(result.Pixels.Length);
			source.CopyPixelsToBuffer(buffer);
			System.Runtime.InteropServices.Marshal.Copy(JNIEnv.GetDirectBufferAddress(buffer.Handle), result.Pixels, 0, result.Pixels.Length);
			return result;
		}
		finally
		{
			if (!ReferenceEquals(source, bitmap))
				source.Dispose();
		}
	}

	public static Bitmap ToBitmap(RenderBitmap bitmap)
	{
		var result = Bitmap.CreateBitmap(bitmap.Width, bitmap.Height, Bitmap.Config.Argb8888!)!;
		using var buffer = Java.Nio.ByteBuffer.AllocateDirect(bitmap.Pixels.Length);
		System.Runtime.InteropServices.Marshal.Copy(bitmap.Pixels, 0, JNIEnv.GetDirectBufferAddress(buffer.Handle), bitmap.Pixels.Length);
		result.CopyPixelsFromBuffer(buffer);
		return result;
	}
}

/// <summary>
/// Image decoding and encoding with Android's codecs (BitmapFactory: PNG, JPEG, GIF, WebP, HEIF...), EXIF orientation
/// read with ExifInterface and applied with a matrix, encoding with Bitmap.compress.
/// </summary>
public sealed class AndroidImageCodec : IImpellerImageCodec
{
	public RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation)
	{
		orientation = 1;
		if (data.Length == 0)
			return null;
		var bytes = data.ToArray();
		try
		{
			using var exif = new global::Android.Media.ExifInterface(new MemoryStream(bytes));
			orientation = exif.GetAttributeInt(global::Android.Media.ExifInterface.TagOrientation, 1);
		}
		catch (Exception)
		{
			// Not a format with EXIF (PNG, GIF): upright.
		}

		using var options = new BitmapFactory.Options { InPreferredConfig = Bitmap.Config.Argb8888, InPremultiplied = true };
		using var decoded = BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, options);
		if (decoded is null)
			return null;
		if (!applyOrientation || orientation <= 1 || orientation > 8)
			return AndroidBitmaps.ToRenderBitmap(decoded);
		using var matrix = new Matrix();
		switch (orientation)
		{
			case 2: matrix.SetScale(-1, 1); break;
			case 3: matrix.SetRotate(180); break;
			case 4: matrix.SetScale(1, -1); break;
			case 5: matrix.SetRotate(90); matrix.PostScale(-1, 1); break;
			case 6: matrix.SetRotate(90); break;
			case 7: matrix.SetRotate(-90); matrix.PostScale(-1, 1); break;
			case 8: matrix.SetRotate(-90); break;
		}
		using var upright = Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, matrix, true);
		return upright is null ? null : AndroidBitmaps.ToRenderBitmap(upright);
	}

	public byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality)
	{
		using var image = AndroidBitmaps.ToBitmap(bitmap);
		using var output = new MemoryStream();
		var compress = format == RenderImageFormat.Png ? Bitmap.CompressFormat.Png! : Bitmap.CompressFormat.Jpeg!;
		return image.Compress(compress, Math.Clamp(quality, 0, 100), output) ? output.ToArray() : null;
	}
}

/// <summary>
/// Draws graphemes no drawable typeface covers with Android's text stack, as images (<see cref="ImpellerFonts.GlyphRasterizer"/>):
/// color emoji (Noto Color Emoji's bitmaps and COLR layers), with the system's fallback, so emoji sequences (flags, skin
/// tones, ZWJ families) look as they do in native apps.
/// </summary>
public static class AndroidGlyphRasterizer
{
	/// <summary>Pixels per unit of the images (sharp on high density screens, and when scaled up a little).</summary>
	const float Scale = 3;

	public static ImpellerRasterGlyph? Rasterize(string text, TextStyle style)
	{
		if (string.IsNullOrEmpty(text))
			return null;
		var color = style.Color;
		using var paint = new Paint(PaintFlags.AntiAlias)
		{
			TextSize = Math.Max(1, style.FontSize) * Scale,
			Color = global::Android.Graphics.Color.Argb(color.Alpha, color.Red, color.Green, color.Blue),
		};
		if (OperatingSystem.IsAndroidVersionAtLeast(28))
			paint.SetTypeface(AndroidTypeface.Create(AndroidTypeface.Default, Math.Clamp(style.FontWeight, 1, 1000), style.Italic));
		var advance = paint.MeasureText(text);
		var metrics = paint.GetFontMetrics()!;
		var bounds = new global::Android.Graphics.Rect();
		paint.GetTextBounds(text, 0, text.Length, bounds);
		// The emoji font's glyphs can reach past the base font's ascent and descent.
		var ascent = Math.Max(-metrics.Ascent, -bounds.Top);
		var descent = Math.Max(metrics.Descent, bounds.Bottom);
		var width = (int)Math.Ceiling(Math.Max(advance, bounds.Right));
		var height = (int)Math.Ceiling(ascent + descent);
		if (width <= 0 || height <= 0)
			return null;
		using var bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
		using (var canvas = new Canvas(bitmap))
			canvas.DrawText(text, 0, ascent, paint);
		var pixels = AndroidBitmaps.ToRenderBitmap(bitmap);
		return pixels is null ? null : new ImpellerRasterGlyph(RenderImage.FromBitmap(pixels), advance / Scale, ascent / Scale, Scale);
	}
}
