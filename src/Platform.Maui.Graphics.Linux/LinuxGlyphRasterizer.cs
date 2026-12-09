namespace Microsoft.Maui.Platform.MauiGraphics.Linux;

/// <summary>
/// Emoji (and scripts the fonts the backend reads lack) drawn by Pango with Cairo, as images: colour emoji fonts
/// (Noto Color Emoji's bitmaps) have no outlines for the backend to fill. The same role CoreText plays on Apple and the
/// browser on the web.
/// </summary>
static class LinuxGlyphRasterizer
{
	/// <summary>Pixels per unit of the images (sharp at the window's scale, and when scaled up a little).</summary>
	const float Scale = 3;

	public static MgRasterGlyph? Rasterize(string text, Text.TextStyle style)
	{
		if (string.IsNullOrEmpty(text))
			return null;
		var px = Math.Max(1, style.FontSize * Scale);
		var description = Pango.FontDescription.FromString("sans");
		description.SetAbsoluteSize(px * Pango.Constants.SCALE);
		description.SetWeight(style.FontWeight >= 600 ? Pango.Weight.Bold : Pango.Weight.Normal);
		description.SetStyle(style.Italic ? Pango.Style.Italic : Pango.Style.Normal);

		// Measured on a scratch surface, then drawn on one of the text's size.
		int width, height, baseline;
		using (var scratch = new Cairo.ImageSurface(Cairo.Format.Argb32, 1, 1))
		using (var measure = new Cairo.Context(scratch))
		{
			var layout = PangoCairo.Functions.CreateLayout(measure);
			layout.SetFontDescription(description);
			layout.SetText(text, -1);
			layout.GetPixelExtents(out _, out var logical);
			width = Math.Max(1, logical.Width);
			height = Math.Max(1, logical.Height);
			baseline = layout.GetBaseline() / Pango.Constants.SCALE;
		}

		using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, width, height);
		using (var context = new Cairo.Context(surface))
		{
			var c = style.Color;
			context.SetSourceRgba(c.Red / 255.0, c.Green / 255.0, c.Blue / 255.0, c.Alpha / 255.0);
			var layout = PangoCairo.Functions.CreateLayout(context);
			layout.SetFontDescription(description);
			layout.SetText(text, -1);
			PangoCairo.Functions.ShowLayout(context, layout);
		}
		surface.Flush();
		var data = surface.GetData();
		var stride = surface.Stride;
		var bitmap = new RenderBitmap(width, height);
		var visible = false;
		for (var y = 0; y < height; y++)
		{
			for (var x = 0; x < width; x++)
			{
				var s = y * stride + x * 4;
				var d = (y * width + x) * 4;
				bitmap.Pixels[d] = data[s + 2];
				bitmap.Pixels[d + 1] = data[s + 1];
				bitmap.Pixels[d + 2] = data[s];
				bitmap.Pixels[d + 3] = data[s + 3];
				visible |= data[s + 3] != 0;
			}
		}
		if (!visible)
			return null;
		return new MgRasterGlyph(RenderImage.FromBitmap(bitmap), width / Scale, baseline / Scale, Scale);
	}
}
