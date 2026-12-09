using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HbFont = HarfBuzzSharp.Font;

namespace Microsoft.Maui.Platform.MauiGraphics.Text;

/// <summary>
/// Glyph outlines through HarfBuzz's draw API (hb_font_draw_glyph), which HarfBuzzSharp doesn't wrap: the fallback for
/// platforms that can't draw a glyph run themselves. Callbacks are static unmanaged functions, no reflection.
/// </summary>
static unsafe partial class GlyphOutlines
{
	const string Library = "libHarfBuzzSharp";

	static nint s_funcs;

	// HarfBuzz's draw functions, bound from the loaded library (NativeLibrary) where it can be loaded by name, which
	// covers iOS's framework path; WebAssembly links it statically, so the LibraryImports below are used there.
	static delegate* unmanaged[Cdecl]<nint> s_create;
	static delegate* unmanaged[Cdecl]<nint, void> s_makeImmutable;
	static delegate* unmanaged[Cdecl]<nint, nint, nint, nint, void> s_setMoveTo, s_setLineTo, s_setQuadTo, s_setCubicTo, s_setClose;
	static delegate* unmanaged[Cdecl]<nint, uint, nint, nint, void> s_drawGlyph;

	static IEnumerable<string> LibraryNames()
	{
		yield return "libHarfBuzzSharp";
		// iOS, tvOS and Mac Catalyst bundle it as a framework (Frameworks/, or Contents/Frameworks/ in a Mac app).
		var bundle = AppContext.BaseDirectory;
		yield return Path.Combine(bundle, "Frameworks", "libHarfBuzzSharp.framework", "libHarfBuzzSharp");
		yield return Path.GetFullPath(Path.Combine(bundle, "..", "Frameworks", "libHarfBuzzSharp.framework", "libHarfBuzzSharp"));
		yield return "libHarfBuzzSharp.so";
		yield return "libHarfBuzzSharp.dylib";
	}

	static bool BindExports()
	{
		foreach (var name in LibraryNames())
		{
			if (!NativeLibrary.TryLoad(name, out var library))
				continue;
			if (NativeLibrary.TryGetExport(library, "hb_draw_funcs_create", out var create)
				&& NativeLibrary.TryGetExport(library, "hb_draw_funcs_make_immutable", out var immutable)
				&& NativeLibrary.TryGetExport(library, "hb_draw_funcs_set_move_to_func", out var moveTo)
				&& NativeLibrary.TryGetExport(library, "hb_draw_funcs_set_line_to_func", out var lineTo)
				&& NativeLibrary.TryGetExport(library, "hb_draw_funcs_set_quadratic_to_func", out var quadTo)
				&& NativeLibrary.TryGetExport(library, "hb_draw_funcs_set_cubic_to_func", out var cubicTo)
				&& NativeLibrary.TryGetExport(library, "hb_draw_funcs_set_close_path_func", out var close)
				&& NativeLibrary.TryGetExport(library, "hb_font_draw_glyph", out var draw))
			{
				s_create = (delegate* unmanaged[Cdecl]<nint>)create;
				s_makeImmutable = (delegate* unmanaged[Cdecl]<nint, void>)immutable;
				s_setMoveTo = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, void>)moveTo;
				s_setLineTo = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, void>)lineTo;
				s_setQuadTo = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, void>)quadTo;
				s_setCubicTo = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, void>)cubicTo;
				s_setClose = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, void>)close;
				s_drawGlyph = (delegate* unmanaged[Cdecl]<nint, uint, nint, nint, void>)draw;
				return true;
			}
		}
		return false;
	}

	/// <summary>The glyph's outline in the font's units (y up), or null when it has none.</summary>
	public static PathF? Read(HbFont font, ushort glyph)
	{
		var funcs = Funcs();
		if (funcs == 0)
			return null;
		var path = new PathF();
		var handle = GCHandle.Alloc(path);
		try
		{
			if (s_drawGlyph != null)
				s_drawGlyph(font.Handle, glyph, funcs, GCHandle.ToIntPtr(handle));
			else
				hb_font_draw_glyph(font.Handle, glyph, funcs, GCHandle.ToIntPtr(handle));
		}
		catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
		{
			s_funcs = -1;
			return null;
		}
		finally
		{
			handle.Free();
		}
		return path.Count == 0 ? null : path;
	}

	static nint Funcs()
	{
		if (s_funcs != 0)
			return s_funcs;
		try
		{
			if (BindExports())
			{
				var funcs = s_create();
				s_setMoveTo(funcs, (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, float, float, nint, void>)&MoveTo, 0, 0);
				s_setLineTo(funcs, (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, float, float, nint, void>)&LineTo, 0, 0);
				s_setQuadTo(funcs, (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, float, float, float, float, nint, void>)&QuadTo, 0, 0);
				s_setCubicTo(funcs, (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, float, float, float, float, float, float, nint, void>)&CubicTo, 0, 0);
				s_setClose(funcs, (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, nint, void>)&ClosePath, 0, 0);
				s_makeImmutable(funcs);
				s_funcs = funcs;
			}
			else
			{
				var funcs = hb_draw_funcs_create();
				hb_draw_funcs_set_move_to_func(funcs, &MoveTo, 0, 0);
				hb_draw_funcs_set_line_to_func(funcs, &LineTo, 0, 0);
				hb_draw_funcs_set_quadratic_to_func(funcs, &QuadTo, 0, 0);
				hb_draw_funcs_set_cubic_to_func(funcs, &CubicTo, 0, 0);
				hb_draw_funcs_set_close_path_func(funcs, &ClosePath, 0, 0);
				hb_draw_funcs_make_immutable(funcs);
				s_funcs = funcs;
			}
		}
		catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
		{
			Console.Error.WriteLine($"[maui-graphics] HarfBuzz has no draw API, glyph outlines aren't available: {ex.Message}");
			s_funcs = -1;
		}
		return s_funcs == -1 ? 0 : s_funcs;
	}

	static PathF PathOf(nint data) => (PathF)GCHandle.FromIntPtr(data).Target!;

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	static void MoveTo(nint funcs, nint data, nint state, float x, float y, nint user) => PathOf(data).MoveTo(x, y);

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	static void LineTo(nint funcs, nint data, nint state, float x, float y, nint user) => PathOf(data).LineTo(x, y);

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	static void QuadTo(nint funcs, nint data, nint state, float cx, float cy, float x, float y, nint user) => PathOf(data).QuadTo(cx, cy, x, y);

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	static void CubicTo(nint funcs, nint data, nint state, float c1x, float c1y, float c2x, float c2y, float x, float y, nint user)
		=> PathOf(data).CurveTo(c1x, c1y, c2x, c2y, x, y);

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	static void ClosePath(nint funcs, nint data, nint state, nint user) => PathOf(data).Close();

	[LibraryImport(Library)]
	private static partial nint hb_draw_funcs_create();

	[LibraryImport(Library)]
	private static partial void hb_draw_funcs_make_immutable(nint funcs);

	[LibraryImport(Library)]
	private static partial void hb_draw_funcs_set_move_to_func(nint funcs, delegate* unmanaged[Cdecl]<nint, nint, nint, float, float, nint, void> func, nint user, nint destroy);

	[LibraryImport(Library)]
	private static partial void hb_draw_funcs_set_line_to_func(nint funcs, delegate* unmanaged[Cdecl]<nint, nint, nint, float, float, nint, void> func, nint user, nint destroy);

	[LibraryImport(Library)]
	private static partial void hb_draw_funcs_set_quadratic_to_func(nint funcs, delegate* unmanaged[Cdecl]<nint, nint, nint, float, float, float, float, nint, void> func, nint user, nint destroy);

	[LibraryImport(Library)]
	private static partial void hb_draw_funcs_set_cubic_to_func(nint funcs, delegate* unmanaged[Cdecl]<nint, nint, nint, float, float, float, float, float, float, nint, void> func, nint user, nint destroy);

	[LibraryImport(Library)]
	private static partial void hb_draw_funcs_set_close_path_func(nint funcs, delegate* unmanaged[Cdecl]<nint, nint, nint, nint, void> func, nint user, nint destroy);

	[LibraryImport(Library)]
	private static partial void hb_font_draw_glyph(nint font, uint glyph, nint funcs, nint data);
}
