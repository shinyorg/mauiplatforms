using CoreGraphics;
using CoreText;
using Foundation;
using Microsoft.Maui.Graphics.Platform;
#if __IOS__
using UIKit;
#else
using AppKit;
#endif

namespace Microsoft.Maui.Platform.MauiGraphics.Apple;

/// <summary>
/// What Microsoft.Maui.Graphics' CoreGraphics canvas (<see cref="PlatformCanvas"/>) can do beyond <see cref="ICanvas"/>,
/// through the <see cref="CGContext"/> behind it: glyph runs with CoreText (the font made from the same bytes HarfBuzz
/// shaped, at the same variations), transparency layers, and images from pixels. Shared by the macOS and iOS hosts.
/// </summary>
public sealed class AppleCanvas : IMgPlatformCanvas
{
	static readonly CGColorSpace Srgb = CGColorSpace.CreateSrgb();

	/// <summary>The CoreGraphics font of a typeface and its CoreText fonts by size.</summary>
	sealed class FontCache
	{
		public CGFont? Font;
		public CTFontDescriptor? Descriptor;
		public readonly Dictionary<float, CTFont> BySize = new();
	}

	public bool DrawGlyphs(ICanvas canvas, in MgGlyphRunDraw run)
	{
		if (canvas is not PlatformCanvas { Context: { } context } || GetFont(run.Typeface, run.Size) is not { } font)
			return false;
		var count = run.Glyphs.Length;
		var glyphs = run.Glyphs.ToArray();
		var points = new CGPoint[count];
		for (var i = 0; i < count; i++)
			points[i] = new CGPoint(run.Positions[i].X, -run.Positions[i].Y);
		var c = run.Color;
		context.SaveState();
		// CoreText draws in a y-up space: flip about the baseline origin (positions are negated to match).
		context.TranslateCTM(run.X, run.Y);
		context.ScaleCTM(1, -1);
		// Synthetic oblique: Skia's negative skew leans right in y-down space, which is a positive shear in y-up space.
		context.TextMatrix = run.SkewX != 0 ? new CGAffineTransform(1, 0, -run.SkewX, 1, 0, 0) : CGAffineTransform.MakeIdentity();
		context.SetFillColor(c.Red / 255f, c.Green / 255f, c.Blue / 255f, c.Alpha / 255f);
		if (run.Embolden)
		{
			context.SetStrokeColor(c.Red / 255f, c.Green / 255f, c.Blue / 255f, c.Alpha / 255f);
			context.SetLineWidth(run.Size / 24f);
			context.SetTextDrawingMode(CGTextDrawingMode.FillStroke);
		}
		else
		{
			context.SetTextDrawingMode(CGTextDrawingMode.Fill);
		}
		font.DrawGlyphs(context, glyphs, points);
		context.RestoreState();
		return true;
	}

	/// <summary>The CoreText font for a typeface at a size, made from its bytes (null when CoreGraphics can't read them).</summary>
	static unsafe CTFont? GetFont(Typeface typeface, float size)
	{
		if (typeface.PlatformTypeface is not FontCache cache)
		{
			cache = new FontCache();
			typeface.PlatformTypeface = cache;
			var data = typeface.Data;
			// The bytes live as long as the app (mapped from the font file, or native memory): the provider reads them in
			// place. CGDataProvider(IntPtr, int) would copy them, the whole file for each typeface (7.5 MB for San Francisco).
			fixed (byte* pointer = data)
			{
				using var bytes = NSData.FromBytesNoCopy((nint)pointer, (nuint)data.Length, false);
				using var provider = new CGDataProvider(bytes);
				cache.Font = CGFont.CreateFromProvider(provider);
			}
			// CoreGraphics can't read a face copied out of a system collection (PingFang): the system's font of the same
			// name is that face, so its glyph IDs are the ones HarfBuzz shaped.
			cache.Font ??= AppleSystemFonts.CreateCGFont(typeface);
			if (cache.Font is null)
				Console.Error.WriteLine($"[maui-graphics] CoreGraphics can't read the font '{typeface.FamilyName}': its glyphs are drawn as outlines.");
			cache.Descriptor = VariationDescriptor(typeface);
		}
		if (cache.Font is null)
			return null;
		if (cache.BySize.TryGetValue(size, out var font))
			return font;
		var identity = CGAffineTransform.MakeIdentity();
		font = cache.Descriptor is { } descriptor ? new CTFont(cache.Font, size, identity, descriptor) : new CTFont(cache.Font, size, identity);
		cache.BySize[size] = font;
		return font;
	}

	/// <summary>A variable font instance's axis values (kCTFontVariationAttribute, keyed by axis tag), or null at the default instance.</summary>
	static CTFontDescriptor? VariationDescriptor(Typeface typeface)
	{
		var position = typeface.VariationDesignPosition;
		if (position.Count == 0)
			return null;
		var variations = new NSMutableDictionary();
		foreach (var coordinate in position)
			variations[NSNumber.FromUInt32(coordinate.Axis)] = NSNumber.FromFloat(coordinate.Value);
		var attributes = new NSMutableDictionary
		{
			[CTFontDescriptorAttributeKey.Variation] = variations,
		};
		return new CTFontDescriptor(new CTFontDescriptorAttributes(attributes));
	}

	public bool BeginLayer(ICanvas canvas, RenderRect? bounds, float opacity, RenderBlendMode blendMode, RenderDropShadowFilter? shadow)
	{
		if (canvas is not PlatformCanvas { Context: { } context })
			return false;
		// CoreGraphics composites a transparency layer with the alpha, blend mode and shadow set when it begins.
		context.SetAlpha(opacity);
		context.SetBlendMode(ToCG(blendMode));
		if (shadow is not null)
		{
			var c = shadow.Color;
			using var color = new CGColor(Srgb, [c.Red / 255f, c.Green / 255f, c.Blue / 255f, c.Alpha / 255f]);
			var (offset, blur) = ShadowParameters(canvas, shadow.Dx, shadow.Dy, 2 * Math.Max(shadow.SigmaX, shadow.SigmaY));
			context.SetShadow(new CGSize(offset.Width, offset.Height), blur, color);
		}
		if (bounds is { } b)
			context.BeginTransparencyLayer(new CGRect(b.Left, b.Top, b.Width, b.Height), null);
		else
			context.BeginTransparencyLayer((NSDictionary?)null);
		return true;
	}

	public void EndLayer(ICanvas canvas)
	{
		if (canvas is PlatformCanvas { Context: { } context })
			context.EndTransparencyLayer();
	}

	/// <summary>
	/// A shadow in the context's base space, which transforms don't affect: points (device pixels over the canvas'
	/// DisplayScale; 1 in a bitmap context), y up on macOS and y down in UIKit. The drawn scene is y down.
	/// </summary>
	public (SizeF Offset, float Blur) ShadowParameters(ICanvas canvas, float dx, float dy, float blur)
	{
		var scale = canvas.DisplayScale > 0 ? canvas.DisplayScale : 1;
#if __IOS__
		return (new SizeF(dx / scale, dy / scale), blur / scale);
#else
		return (new SizeF(dx / scale, -dy / scale), blur / scale);
#endif
	}

	public Microsoft.Maui.Graphics.IImage? CreateImage(RenderBitmap bitmap)
	{
		using var image = CreateCGImage(bitmap);
		if (image is null)
			return null;
#if __IOS__
		return new PlatformImage(new UIImage(image));
#else
		return new PlatformImage(new NSImage(image, new CGSize(bitmap.Width, bitmap.Height)));
#endif
	}

	/// <summary>A CoreGraphics image over a copy of premultiplied RGBA pixels.</summary>
	internal static CGImage? CreateCGImage(RenderBitmap bitmap)
	{
		using var provider = new CGDataProvider((byte[])bitmap.Pixels.Clone());
		return new CGImage(bitmap.Width, bitmap.Height, 8, 32, bitmap.RowBytes, Srgb,
			CGBitmapFlags.PremultipliedLast | CGBitmapFlags.ByteOrderDefault, provider, null, true, CGColorRenderingIntent.Default);
	}

	/// <summary>
	/// <see cref="MgGraphics.Rasterizer"/>: plays a picture into a CoreGraphics bitmap context through
	/// Maui.Graphics' canvas, off screen (snapshots, MG_SNAPSHOT).
	/// </summary>
	public static unsafe RenderBitmap? Rasterize(RenderPicture picture, int width, int height)
	{
		var bitmap = new RenderBitmap(width, height);
		fixed (byte* pixels = bitmap.Pixels)
		{
			using var context = new CGBitmapContext((nint)pixels, width, height, 8, bitmap.RowBytes, Srgb, CGImageAlphaInfo.PremultipliedLast);
			// The scene is y-down, as in a flipped view.
			context.TranslateCTM(0, height);
			context.ScaleCTM(1, -1);
			var canvas = new PlatformCanvas(() => Srgb) { Context = context };
			new MgCanvasPlayer(canvas, MgGraphics.Platform).Play(picture);
			canvas.Context = null;
			context.Flush();
		}
		return bitmap;
	}

	static CGBlendMode ToCG(RenderBlendMode mode) => mode switch
	{
		RenderBlendMode.Clear => CGBlendMode.Clear,
		RenderBlendMode.Src => CGBlendMode.Copy,
		RenderBlendMode.DstOver => CGBlendMode.DestinationOver,
		RenderBlendMode.SrcIn => CGBlendMode.SourceIn,
		RenderBlendMode.DstIn => CGBlendMode.DestinationIn,
		RenderBlendMode.SrcOut => CGBlendMode.SourceOut,
		RenderBlendMode.DstOut => CGBlendMode.DestinationOut,
		RenderBlendMode.SrcATop => CGBlendMode.SourceAtop,
		RenderBlendMode.DstATop => CGBlendMode.DestinationAtop,
		RenderBlendMode.Xor => CGBlendMode.XOR,
		RenderBlendMode.Plus => CGBlendMode.PlusLighter,
		RenderBlendMode.Modulate or RenderBlendMode.Multiply => CGBlendMode.Multiply,
		RenderBlendMode.Screen => CGBlendMode.Screen,
		RenderBlendMode.Overlay => CGBlendMode.Overlay,
		RenderBlendMode.Darken => CGBlendMode.Darken,
		RenderBlendMode.Lighten => CGBlendMode.Lighten,
		RenderBlendMode.ColorDodge => CGBlendMode.ColorDodge,
		RenderBlendMode.ColorBurn => CGBlendMode.ColorBurn,
		RenderBlendMode.HardLight => CGBlendMode.HardLight,
		RenderBlendMode.SoftLight => CGBlendMode.SoftLight,
		RenderBlendMode.Difference => CGBlendMode.Difference,
		RenderBlendMode.Exclusion => CGBlendMode.Exclusion,
		RenderBlendMode.Hue => CGBlendMode.Hue,
		RenderBlendMode.Saturation => CGBlendMode.Saturation,
		RenderBlendMode.Color => CGBlendMode.Color,
		RenderBlendMode.Luminosity => CGBlendMode.Luminosity,
		_ => CGBlendMode.Normal,
	};
}
