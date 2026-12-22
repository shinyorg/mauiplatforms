using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.MauiGraphics.Linux;

/// <summary>
/// Glyph runs drawn by Cairo from FreeType faces (cairo_show_glyphs on a cairo-ft font face), as GTK and Pango draw
/// text: hinted to the pixel grid, antialiased and gamma-corrected by FreeType's rasterizer, instead of the glyphs'
/// outlines filled as paths. The face is made from the same bytes HarfBuzz shaped (so the glyph IDs are the same), at
/// the same variation coordinates (cairo's font options).
/// </summary>
static unsafe partial class CairoGlyphRuns
{
	const string CairoLib = "libcairo.so.2";
	const string FreeType = "libfreetype.so.6";

	// FT_LOAD_DEFAULT: the font's own hinting (or FreeType's auto-hinter), with the hint style below choosing how much.
	const int FtLoadDefault = 0;
	const int HintStyleSlight = 2;
	const int HintMetricsOff = 1;
	const int AntialiasGray = 2;

	/// <summary>A typeface's Cairo font face (null when FreeType can't read it), and its variations as cairo's string.</summary>
	sealed class Face
	{
		public nint FontFace;
		public string? Variations;
	}

	static readonly object Gate = new();
	static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Typeface, Face> Faces = new();
	static nint s_library;
	static bool s_unavailable;
	static nint s_options;

	/// <summary>
	/// Draws a run with the context's current transform, clip and operator, in <paramref name="color"/> times
	/// <paramref name="alpha"/>; a shadow (offset, color), when given, under it. False when FreeType or cairo-ft isn't
	/// there or can't read the font: the player then fills the glyphs' outlines.
	/// </summary>
	public static bool Draw(global::Cairo.Context context, in MgGlyphRunDraw run, double alpha, SizeF shadowOffset, Color? shadow)
	{
		if (run.Glyphs.Length == 0)
			return true;
		var face = GetFace(run.Typeface);
		if (face is null)
			return false;

		var glyphs = new CairoGlyph[run.Glyphs.Length];
		for (var i = 0; i < glyphs.Length; i++)
			glyphs[i] = new CairoGlyph { Index = run.Glyphs[i], X = run.X + run.Positions[i].X, Y = run.Y + run.Positions[i].Y };

		var cr = context.Handle.DangerousGetHandle();
		cairo_save(cr);
		try
		{
			cairo_set_font_face(cr, face.FontFace);
			// The font matrix: the size, leaning right for a synthetic oblique (Skia's negative skew; y is down).
			var matrix = new CairoMatrix { XX = run.Size, YX = 0, XY = run.SkewX * run.Size, YY = run.Size };
			cairo_set_font_matrix(cr, &matrix);
			var options = Options(face.Variations);
			cairo_set_font_options(cr, options);
			if (face.Variations is not null)
				cairo_font_options_destroy(options);

			fixed (CairoGlyph* pointer = glyphs)
			{
				if (shadow is { } s)
				{
					cairo_save(cr);
					cairo_translate(cr, shadowOffset.Width, shadowOffset.Height);
					cairo_set_source_rgba(cr, s.Red, s.Green, s.Blue, s.Alpha * 0.5 * alpha);
					Show(cr, pointer, glyphs.Length, run);
					cairo_restore(cr);
				}
				var c = run.Color;
				cairo_set_source_rgba(cr, c.Red / 255.0, c.Green / 255.0, c.Blue / 255.0, c.Alpha / 255.0 * alpha);
				Show(cr, pointer, glyphs.Length, run);
			}
		}
		finally
		{
			cairo_restore(cr);
		}
		return true;
	}

	static void Show(nint cr, CairoGlyph* glyphs, int count, in MgGlyphRunDraw run)
	{
		if (!run.Embolden)
		{
			cairo_show_glyphs(cr, glyphs, count);
			return;
		}
		// Synthetic bold: the glyphs' outlines filled and stroked a little wider, as the other hosts do.
		cairo_new_path(cr);
		cairo_glyph_path(cr, glyphs, count);
		cairo_fill_preserve(cr);
		cairo_set_line_width(cr, run.Size / 24.0);
		cairo_stroke(cr);
	}

	/// <summary>Hinted to the pixel grid lightly (as GNOME's default), grayscale antialiasing, positions as HarfBuzz shaped them.</summary>
	static nint Options(string? variations)
	{
		if (variations is null && s_options != 0)
			return s_options;
		var options = cairo_font_options_create();
		cairo_font_options_set_hint_style(options, HintStyleSlight);
		cairo_font_options_set_hint_metrics(options, HintMetricsOff);
		cairo_font_options_set_antialias(options, AntialiasGray);
		if (variations is not null)
		{
			cairo_font_options_set_variations(options, variations);
			return options;
		}
		s_options = options;
		return options;
	}

	static Face? GetFace(Typeface typeface)
	{
		lock (Gate)
		{
			if (s_unavailable)
				return null;
			if (Faces.TryGetValue(typeface, out var cached))
				return cached.FontFace == 0 ? null : cached;
			var face = new Face { FontFace = Create(typeface), Variations = Variations(typeface) };
			Faces.Add(typeface, face);
			return face.FontFace == 0 ? null : face;
		}
	}

	static nint Create(Typeface typeface)
	{
		try
		{
			if (s_library == 0 && FT_Init_FreeType(out s_library) != 0)
			{
				s_unavailable = true;
				return 0;
			}
			// The bytes live as long as the app (mapped from the font file, or native memory): FreeType reads them in
			// place, and the face is kept for as long.
			var data = typeface.Data;
			nint ftFace;
			fixed (byte* pointer = data)
			{
				if (FT_New_Memory_Face(s_library, pointer, data.Length, typeface.FaceIndex, out ftFace) != 0)
					return 0;
			}
			var fontFace = cairo_ft_font_face_create_for_ft_face(ftFace, FtLoadDefault);
			if (cairo_font_face_status(fontFace) != 0)
			{
				cairo_font_face_destroy(fontFace);
				FT_Done_Face(ftFace);
				return 0;
			}
			return fontFace;
		}
		catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
		{
			Console.Error.WriteLine($"[maui-graphics] FreeType or cairo-ft isn't available, text is filled from glyph outlines: {ex.Message}");
			s_unavailable = true;
			return 0;
		}
	}

	/// <summary>A variable font instance's coordinates as cairo's variations string ("wght=600,opsz=20"), or null.</summary>
	static string? Variations(Typeface typeface)
	{
		var position = typeface.VariationDesignPosition;
		if (position.Count == 0)
			return null;
		return string.Join(",", position.Select(c => $"{Tag(c.Axis)}={c.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}"));
	}

	static string Tag(uint tag) => new([(char)(tag >> 24), (char)((tag >> 16) & 0xFF), (char)((tag >> 8) & 0xFF), (char)(tag & 0xFF)]);

	[StructLayout(LayoutKind.Sequential)]
	struct CairoGlyph
	{
		public nuint Index;
		public double X;
		public double Y;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct CairoMatrix
	{
		public double XX;
		public double YX;
		public double XY;
		public double YY;
		public double X0;
		public double Y0;
	}

	[LibraryImport(FreeType)]
	private static partial int FT_Init_FreeType(out nint library);

	[LibraryImport(FreeType)]
	private static partial int FT_New_Memory_Face(nint library, byte* data, nint size, nint faceIndex, out nint face);

	[LibraryImport(FreeType)]
	private static partial int FT_Done_Face(nint face);

	[LibraryImport(CairoLib)]
	private static partial nint cairo_ft_font_face_create_for_ft_face(nint face, int loadFlags);

	[LibraryImport(CairoLib)]
	private static partial int cairo_font_face_status(nint fontFace);

	[LibraryImport(CairoLib)]
	private static partial void cairo_font_face_destroy(nint fontFace);

	[LibraryImport(CairoLib)]
	private static partial void cairo_set_font_face(nint cr, nint fontFace);

	[LibraryImport(CairoLib)]
	private static partial void cairo_set_font_matrix(nint cr, CairoMatrix* matrix);

	[LibraryImport(CairoLib)]
	private static partial nint cairo_font_options_create();

	[LibraryImport(CairoLib)]
	private static partial void cairo_font_options_destroy(nint options);

	[LibraryImport(CairoLib)]
	private static partial void cairo_font_options_set_hint_style(nint options, int style);

	[LibraryImport(CairoLib)]
	private static partial void cairo_font_options_set_hint_metrics(nint options, int metrics);

	[LibraryImport(CairoLib)]
	private static partial void cairo_font_options_set_antialias(nint options, int antialias);

	[LibraryImport(CairoLib, StringMarshalling = StringMarshalling.Utf8)]
	private static partial void cairo_font_options_set_variations(nint options, string variations);

	[LibraryImport(CairoLib)]
	private static partial void cairo_set_font_options(nint cr, nint options);

	[LibraryImport(CairoLib)]
	private static partial void cairo_show_glyphs(nint cr, CairoGlyph* glyphs, int count);

	[LibraryImport(CairoLib)]
	private static partial void cairo_glyph_path(nint cr, CairoGlyph* glyphs, int count);

	[LibraryImport(CairoLib)]
	private static partial void cairo_save(nint cr);

	[LibraryImport(CairoLib)]
	private static partial void cairo_restore(nint cr);

	[LibraryImport(CairoLib)]
	private static partial void cairo_translate(nint cr, double x, double y);

	[LibraryImport(CairoLib)]
	private static partial void cairo_set_source_rgba(nint cr, double red, double green, double blue, double alpha);

	[LibraryImport(CairoLib)]
	private static partial void cairo_new_path(nint cr);

	[LibraryImport(CairoLib)]
	private static partial void cairo_fill_preserve(nint cr);

	[LibraryImport(CairoLib)]
	private static partial void cairo_set_line_width(nint cr, double width);

	[LibraryImport(CairoLib)]
	private static partial void cairo_stroke(nint cr);
}
