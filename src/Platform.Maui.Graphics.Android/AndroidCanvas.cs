using System.Runtime.CompilerServices;
using Android.Graphics;
using Android.Graphics.Fonts;
using Android.Media;
using Java.Nio;
using Microsoft.Maui.Graphics.Platform;
using AFont = Android.Graphics.Fonts.Font;
using ACanvas = Android.Graphics.Canvas;
using APaint = Android.Graphics.Paint;
using Math = System.Math;

namespace Microsoft.Maui.Platform.MauiGraphics.Android;

/// <summary>
/// What Microsoft.Maui.Graphics' Android canvas (<see cref="PlatformCanvas"/>) can do beyond <see cref="ICanvas"/>,
/// through the <see cref="ACanvas"/> behind it: glyph runs with Canvas.drawGlyphs (Android 12+, the font made from the
/// same bytes HarfBuzz shaped, at the same variations, color emoji included), layers with saveLayer, and bitmaps.
/// </summary>
public sealed class AndroidCanvas : IMgPlatformCanvas
{
	readonly APaint _glyphPaint = new(PaintFlags.AntiAlias | PaintFlags.SubpixelText);
	readonly ConditionalWeakTable<Typeface, FontHolder> _fonts = new();

	sealed class FontHolder
	{
		public AFont? Font;
		public bool Failed;
	}

	public bool DrawGlyphs(ICanvas canvas, in MgGlyphRunDraw run)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(31) || canvas is not PlatformCanvas { Canvas: { } native } || GetFont(run.Typeface) is not { } font)
			return false;
		var count = run.Glyphs.Length;
		var glyphs = new int[count];
		var positions = new float[count * 2];
		for (var i = 0; i < count; i++)
		{
			glyphs[i] = run.Glyphs[i];
			positions[i * 2] = run.X + run.Positions[i].X;
			positions[i * 2 + 1] = run.Y + run.Positions[i].Y;
		}
		var c = run.Color;
		_glyphPaint.Color = new global::Android.Graphics.Color(c.Red, c.Green, c.Blue, c.Alpha);
		_glyphPaint.TextSize = run.Size;
		_glyphPaint.TextSkewX = run.SkewX;
		_glyphPaint.FakeBoldText = run.Embolden;
		native.DrawGlyphs(glyphs, 0, positions, 0, count, font, _glyphPaint);
		return true;
	}

	/// <summary>An Android font from the typeface's bytes (a direct buffer), at its variation coordinates.</summary>
	AFont? GetFont(Typeface typeface)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29))
			return null;
		var holder = _fonts.GetOrCreateValue(typeface);
		if (holder.Font is not null || holder.Failed)
			return holder.Font;
		try
		{
			var data = typeface.Data;
			var buffer = ByteBuffer.AllocateDirect(data.Length);
			buffer.Put(data.ToArray());
			buffer.Rewind();
			var builder = new AFont.Builder(buffer);
			var position = typeface.VariationDesignPosition;
			if (position.Count > 0)
				builder.SetFontVariationSettings(string.Join(", ", position.Select(p => $"'{TagName(p.Axis)}' {p.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}")));
			holder.Font = builder.Build();
		}
		catch (Exception ex)
		{
			holder.Failed = true;
			Console.Error.WriteLine($"[maui-graphics] Android can't make a font of '{typeface.FamilyName}' ({ex.Message}): its glyphs are drawn as outlines.");
		}
		return holder.Font;
	}

	static string TagName(uint tag) => new([(char)(tag >> 24), (char)((tag >> 16) & 0xFF), (char)((tag >> 8) & 0xFF), (char)(tag & 0xFF)]);

	// Pictures being recorded into nodes: the recording replays the picture, which mustn't turn to its own node.
	readonly List<RenderPicture> _recording = [];

	/// <summary>
	/// A cached picture (an unchanged subtree) as a RenderNode, recorded the first time it's drawn: from then on one
	/// drawRenderNode call a frame instead of one JNI call per draw, and the GPU work recorded once. The node holds the
	/// picture in device pixels, at the scale it's drawn with (recorded again if that changes), and is drawn with the
	/// canvas scaled back to the translation alone. Hardware canvases (Android 10+) only, and not pictures with images:
	/// a bitmap recorded in a node must outlive it.
	/// </summary>
	public bool DrawPicture(ICanvas canvas, RenderPicture picture, RenderMatrix matrix)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(29) || !MgRenderDebug.RenderNodes || picture.CullRect.IsEmpty || _recording.Contains(picture)
			|| canvas is not PlatformCanvas { Canvas: { IsHardwareAccelerated: true } native } platform)
			return false;
		var cached = picture.PlatformCache as PictureNode;
		// Recorded again at a new scale, and when the node has lost its recording: Android's renderer frees a node's
		// display list once no frame draws it (its view scrolled off screen, say), and drawing it then draws nothing.
		if (cached is not null && cached.Node is { } recorded && (cached.ScaleX != matrix.ScaleX || cached.ScaleY != matrix.ScaleY || !recorded.HasDisplayList))
		{
			cached.Dispose();
			cached = null;
		}
		if (cached is null)
		{
			cached = new PictureNode(HasImages(picture.Ops) ? null : Record(picture, matrix.ScaleX, matrix.ScaleY, platform.DisplayScale), matrix.ScaleX, matrix.ScaleY);
			picture.PlatformCache = cached;
		}
		if (cached.Node is not { } node)
			return false;
		var save = native.Save();
		native.Scale(1 / matrix.ScaleX, 1 / matrix.ScaleY);
		native.DrawRenderNode(node);
		native.RestoreToCount(save);
		return true;
	}

	[System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
	RenderNode Record(RenderPicture picture, float scaleX, float scaleY, float displayScale)
	{
		// At the picture's origin, as large as what it paints right and down; drawing isn't clipped to it (shadows reach
		// out on every side).
		var cull = picture.CullRect;
		var node = new RenderNode("maui-graphics-picture");
		var width = Math.Max(1, (int)Math.Ceiling(cull.Right * scaleX));
		var height = Math.Max(1, (int)Math.Ceiling(cull.Bottom * scaleY));
		node.SetPosition(0, 0, width, height);
		node.SetClipToBounds(false);
		// The scale goes through the player, as it was when the picture was drawn (its shadows are in device pixels).
		RenderPicture scaled;
		using (var wrapper = new MgCanvas(cull))
		{
			wrapper.Scale(scaleX, scaleY);
			wrapper.DrawPicture(picture);
			scaled = wrapper.EndRecording();
		}
		var recording = node.BeginRecording(width, height);
		var platform = new PlatformCanvas(global::Android.App.Application.Context) { Canvas = recording, DisplayScale = displayScale };
		_recording.Add(picture);
		try
		{
			new MgCanvasPlayer(platform, this).Play(scaled);
		}
		finally
		{
			_recording.Remove(picture);
			platform.Canvas = null;
			platform.Dispose();
			node.EndRecording();
		}
		return node;
	}

	static bool HasImages(DrawOp[] ops)
		=> ops.Any(op => op is ImageOp || (op is PictureOp nested && HasImages(nested.Picture.Ops)));

	/// <summary>
	/// A picture's RenderNode at a scale (null: the picture is replayed draw by draw), released with the picture: once no
	/// retained frame draws it any more (see <see cref="AndroidFrameRetention"/>).
	/// </summary>
	sealed class PictureNode(RenderNode? node, float scaleX, float scaleY) : IDisposable
	{
		public RenderNode? Node { get; private set; } = node;

		public float ScaleX { get; } = scaleX;

		public float ScaleY { get; } = scaleY;

		public void Dispose()
		{
			if (Node is { } node)
				AndroidFrameRetention.Retire(new NodeRelease(node));
			Node = null;
		}
	}

	/// <summary>Discards a RenderNode's display list and lets the node go.</summary>
	internal sealed class NodeRelease(RenderNode node) : IDisposable
	{
		public void Dispose()
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(29))
				node.DiscardDisplayList();
			node.Dispose();
		}
	}

	/// <summary>An image's bitmap is recycled once no retained frame draws it (see <see cref="AndroidFrameRetention"/>).</summary>
	public void ReleaseImage(Microsoft.Maui.Graphics.IImage image) => AndroidFrameRetention.Retire(image as IDisposable);

	/// <summary>Maui.Graphics' Android canvas post-concatenates and sets the matrix outright: concatenated here instead, in local coordinates.</summary>
	public bool ConcatenateTransform(ICanvas canvas, System.Numerics.Matrix3x2 m)
	{
		if (canvas is not PlatformCanvas { Canvas: { } native })
			return false;
		using var matrix = new global::Android.Graphics.Matrix();
		matrix.SetValues([m.M11, m.M21, m.M31, m.M12, m.M22, m.M32, 0, 0, 1]);
		native.Concat(matrix);
		return true;
	}

	public bool BeginLayer(ICanvas canvas, RenderRect? bounds, float opacity, RenderBlendMode blendMode, RenderDropShadowFilter? shadow)
	{
		// Android layers take no shadow: the player then shadows each draw in the layer instead.
		if (shadow is not null || canvas is not PlatformCanvas { Canvas: { } native })
			return false;
		using var paint = new APaint { Alpha = (int)Math.Round(Math.Clamp(opacity, 0, 1) * 255) };
		if (blendMode != RenderBlendMode.SrcOver && OperatingSystem.IsAndroidVersionAtLeast(29))
			paint.BlendMode = ToAndroid(blendMode);
		if (bounds is { } b)
			native.SaveLayer(b.Left, b.Top, b.Right, b.Bottom, paint);
		else
			native.SaveLayer(null, paint);
		return true;
	}

	public void EndLayer(ICanvas canvas)
	{
		if (canvas is PlatformCanvas { Canvas: { } native })
			native.Restore();
	}

	public bool UpdateImage(Microsoft.Maui.Graphics.IImage image, RenderBitmap bitmap)
	{
		if (image is not PlatformImage { PlatformRepresentation: { IsMutable: true } native } || native.Width != bitmap.Width || native.Height != bitmap.Height)
			return false;
		PixelBuffers.FromManaged(bitmap.Pixels, native);
		return true;
	}

	/// <summary>A hardware bitmap (GPU memory, not the Java heap, which images would soon fill), drawn by the hardware canvas.</summary>
	public Microsoft.Maui.Graphics.IImage? CreateImage(RenderBitmap bitmap)
	{
		using var software = CreateBitmap(bitmap);
		if (software is null)
			return null;
		var hardware = software.Copy(Bitmap.Config.Hardware!, false);
		software.Recycle();
		return hardware is null ? null : new PlatformImage(hardware);
	}

	/// <summary>A mutable software bitmap whose pixels <see cref="UpdateImage"/> rewrites (video frames).</summary>
	public Microsoft.Maui.Graphics.IImage? CreateMutableImage(RenderBitmap bitmap)
		=> CreateBitmap(bitmap) is { } native ? new PlatformImage(native) : null;

	/// <summary>An ARGB_8888 bitmap (premultiplied RGBA in memory, as the backend's) over a copy of the pixels.</summary>
	internal static Bitmap? CreateBitmap(RenderBitmap bitmap)
	{
		var native = Bitmap.CreateBitmap(bitmap.Width, bitmap.Height, Bitmap.Config.Argb8888!);
		if (native is not null)
			PixelBuffers.FromManaged(bitmap.Pixels, native);
		return native;
	}

	/// <summary>
	/// <see cref="MgGraphics.Rasterizer"/>: plays a picture through Maui.Graphics' canvas off screen. Images are hardware
	/// bitmaps, which only the GPU renderer draws: the frame is recorded into an Android Picture, rendered as a hardware
	/// bitmap and copied back.
	/// </summary>
	public static RenderBitmap? Rasterize(RenderPicture picture, int width, int height)
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(28))
			return null;
		using var recording = new global::Android.Graphics.Picture();
		var native = recording.BeginRecording(width, height);
		var canvas = new PlatformCanvas { Canvas = native };
		new MgCanvasPlayer(canvas, MgGraphics.Platform).Play(picture);
		canvas.Canvas = null;
		recording.EndRecording();
		using var hardware = Bitmap.CreateBitmap(recording, width, height, Bitmap.Config.Hardware!);
		using var software = hardware?.Copy(Bitmap.Config.Argb8888!, false);
		hardware?.Recycle();
		if (software is null)
			return null;
		var result = new RenderBitmap(width, height);
		PixelBuffers.ToManaged(software, result.Pixels);
		software.Recycle();
		return result;
	}

	static global::Android.Graphics.BlendMode ToAndroid(RenderBlendMode mode) => mode switch
	{
		RenderBlendMode.Clear => global::Android.Graphics.BlendMode.Clear!,
		RenderBlendMode.Src => global::Android.Graphics.BlendMode.Src!,
		RenderBlendMode.Dst => global::Android.Graphics.BlendMode.Dst!,
		RenderBlendMode.DstOver => global::Android.Graphics.BlendMode.DstOver!,
		RenderBlendMode.SrcIn => global::Android.Graphics.BlendMode.SrcIn!,
		RenderBlendMode.DstIn => global::Android.Graphics.BlendMode.DstIn!,
		RenderBlendMode.SrcOut => global::Android.Graphics.BlendMode.SrcOut!,
		RenderBlendMode.DstOut => global::Android.Graphics.BlendMode.DstOut!,
		RenderBlendMode.SrcATop => global::Android.Graphics.BlendMode.SrcAtop!,
		RenderBlendMode.DstATop => global::Android.Graphics.BlendMode.DstAtop!,
		RenderBlendMode.Xor => global::Android.Graphics.BlendMode.Xor!,
		RenderBlendMode.Plus => global::Android.Graphics.BlendMode.Plus!,
		RenderBlendMode.Modulate => global::Android.Graphics.BlendMode.Modulate!,
		RenderBlendMode.Screen => global::Android.Graphics.BlendMode.Screen!,
		RenderBlendMode.Overlay => global::Android.Graphics.BlendMode.Overlay!,
		RenderBlendMode.Darken => global::Android.Graphics.BlendMode.Darken!,
		RenderBlendMode.Lighten => global::Android.Graphics.BlendMode.Lighten!,
		RenderBlendMode.ColorDodge => global::Android.Graphics.BlendMode.ColorDodge!,
		RenderBlendMode.ColorBurn => global::Android.Graphics.BlendMode.ColorBurn!,
		RenderBlendMode.HardLight => global::Android.Graphics.BlendMode.HardLight!,
		RenderBlendMode.SoftLight => global::Android.Graphics.BlendMode.SoftLight!,
		RenderBlendMode.Difference => global::Android.Graphics.BlendMode.Difference!,
		RenderBlendMode.Exclusion => global::Android.Graphics.BlendMode.Exclusion!,
		RenderBlendMode.Multiply => global::Android.Graphics.BlendMode.Multiply!,
		RenderBlendMode.Hue => global::Android.Graphics.BlendMode.Hue!,
		RenderBlendMode.Saturation => global::Android.Graphics.BlendMode.Saturation!,
		RenderBlendMode.Color => global::Android.Graphics.BlendMode.Color!,
		RenderBlendMode.Luminosity => global::Android.Graphics.BlendMode.Luminosity!,
		_ => global::Android.Graphics.BlendMode.SrcOver!,
	};
}

/// <summary>
/// Pixel copies between managed arrays and Android bitmaps through one reused direct buffer (native memory):
/// ByteBuffer.Wrap(byte[]) would copy each array into the Java heap, which video frames fill in a moment.
/// </summary>
static class PixelBuffers
{
	[ThreadStatic]
	static ByteBuffer? t_buffer;

	static ByteBuffer Get(int size)
	{
		if (t_buffer is null || t_buffer.Capacity() < size)
		{
			t_buffer?.Dispose();
			t_buffer = ByteBuffer.AllocateDirect(size);
		}
		t_buffer.Clear();
		return t_buffer;
	}

	/// <summary>The bitmap's pixels (ARGB_8888: premultiplied RGBA in memory) into <paramref name="destination"/>.</summary>
	public static void ToManaged(Bitmap bitmap, byte[] destination)
	{
		var buffer = Get(bitmap.ByteCount);
		bitmap.CopyPixelsToBuffer(buffer);
		var address = global::Android.Runtime.JNIEnv.GetDirectBufferAddress(buffer.Handle);
		System.Runtime.InteropServices.Marshal.Copy(address, destination, 0, Math.Min(destination.Length, bitmap.ByteCount));
	}

	/// <summary><paramref name="source"/>'s pixels into the bitmap (which must be mutable and the same size).</summary>
	public static void FromManaged(byte[] source, Bitmap bitmap)
	{
		var buffer = Get(bitmap.ByteCount);
		var address = global::Android.Runtime.JNIEnv.GetDirectBufferAddress(buffer.Handle);
		System.Runtime.InteropServices.Marshal.Copy(source, 0, address, Math.Min(source.Length, bitmap.ByteCount));
		buffer.Rewind();
		bitmap.CopyPixelsFromBuffer(buffer);
	}
}

/// <summary>Images decoded and encoded by Android (BitmapFactory, EXIF orientation from ExifInterface, Bitmap.compress).</summary>
public sealed class AndroidImageCodec : IMgImageCodec
{
	public RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation)
	{
		orientation = 1;
		var bytes = data.ToArray();
		var options = new BitmapFactory.Options { InPreferredConfig = Bitmap.Config.Argb8888, InPremultiplied = true };
		using var decoded = BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, options);
		if (decoded is null)
			return null;
		try
		{
			using var stream = new MemoryStream(bytes);
			orientation = new ExifInterface(stream).GetAttributeInt(ExifInterface.TagOrientation, 1);
		}
		catch (Exception)
		{
			orientation = 1;
		}
		using var argb = decoded.GetConfig() == Bitmap.Config.Argb8888 ? null : decoded.Copy(Bitmap.Config.Argb8888!, false);
		var source = argb ?? decoded;
		var bitmap = new RenderBitmap(source.Width, source.Height);
		PixelBuffers.ToManaged(source, bitmap.Pixels);
		if (!applyOrientation || orientation <= 1)
			return bitmap;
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
		return bitmap.Transformed(degrees, mirror);
	}

	public byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality)
	{
		using var native = AndroidCanvas.CreateBitmap(bitmap);
		if (native is null)
			return null;
		using var stream = new MemoryStream();
		var compressFormat = format == RenderImageFormat.Jpeg ? Bitmap.CompressFormat.Jpeg! : Bitmap.CompressFormat.Png!;
		return native.Compress(compressFormat, Math.Clamp(quality, 1, 100), stream) ? stream.ToArray() : null;
	}
}
