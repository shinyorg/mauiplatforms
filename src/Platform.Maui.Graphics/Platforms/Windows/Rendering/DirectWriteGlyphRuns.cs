using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using GdiGraphics = System.Drawing.Graphics;
using MauiColor = Microsoft.Maui.Graphics.Color;
using PixelFormat = System.Drawing.Imaging.PixelFormat;
using SizeF = Microsoft.Maui.Graphics.SizeF;

namespace Microsoft.Maui.Platform.MauiGraphics.Windows.Rendering;

/// <summary>
/// Glyph runs rasterized by DirectWrite, hinted as Windows' own text is, instead of the glyphs' outlines filled by GDI+.
/// The font face is made from the same bytes HarfBuzz shaped (an in-memory font file, read in place), at the same
/// variation coordinates (IDWriteFontResource), so the glyph IDs and the instance match. A run's coverage comes from
/// IDWriteGlyphRunAnalysis under the canvas' current transform (grayscale, grid-fitted), and is composited onto the
/// GDI+ bitmap in device pixels, inside the canvas' clip. Any failure (no DirectWrite, an interface missing on an older
/// Windows, a font it can't read) returns false, and the player fills the outlines as before.
/// </summary>
/// <remarks>
/// DirectWrite is COM: its interfaces are called through their vtables by slot number (dwrite.h, dwrite_2.h,
/// dwrite_3.h), with no runtime marshalling and no reflection.
/// </remarks>
[SupportedOSPlatform("windows")]
static unsafe partial class DirectWriteGlyphRuns
{
	// IDWriteFactory: CreateFontFace 9, RegisterFontFileLoader 13. IDWriteFactory2: CreateGlyphRunAnalysis 30.
	// IDWriteFactory5: CreateInMemoryFontFileLoader 44. IDWriteFactory6: CreateFontResource 49.
	const int FactoryCreateFontFace = 9;
	const int FactoryRegisterFontFileLoader = 13;
	const int Factory2CreateGlyphRunAnalysis = 30;
	const int Factory5CreateInMemoryFontFileLoader = 44;
	const int Factory6CreateFontResource = 49;
	// IDWriteInMemoryFontFileLoader: CreateInMemoryFontFileReference 4. IDWriteFontFile: Analyze 5.
	const int LoaderCreateInMemoryFontFileReference = 4;
	const int FontFileAnalyze = 5;
	// IDWriteFontResource: CreateFontFace 13. IDWriteGlyphRunAnalysis: GetAlphaTextureBounds 3, CreateAlphaTexture 4.
	const int ResourceCreateFontFace = 13;
	const int AnalysisGetAlphaTextureBounds = 3;
	const int AnalysisCreateAlphaTexture = 4;

	const int RenderingModeNaturalSymmetric = 5;
	const int MeasuringModeNatural = 0;
	const int GridFitEnabled = 2;
	const int AntialiasGrayscale = 1;
	// With grayscale antialiasing, the 1x1 texture holds 256 levels of coverage per pixel.
	const int TextureAliased1x1 = 0;
	const uint SimulationBold = 1;

	static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");
	static readonly Guid IID_IDWriteFactory = new("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
	static readonly Guid IID_IDWriteFactory2 = new("0439fc60-ca44-4994-8dee-3a9af7b732ec");
	static readonly Guid IID_IDWriteFactory5 = new("958db99a-be2a-4f09-af7d-65189803d1d3");
	static readonly Guid IID_IDWriteFactory6 = new("f3744d80-21f7-42eb-b35d-995bc72fc223");

	/// <summary>A typeface's font file and its faces by simulation (0 none, 1 bold); 0 where DirectWrite can't make one.</summary>
	sealed class Faces
	{
		public nint File;
		public readonly nint[] BySimulation = new nint[2];
		public readonly bool[] Tried = new bool[2];
	}

	static readonly object Gate = new();
	static readonly ConditionalWeakTable<Typeface, Faces> Typefaces = new();
	static bool s_initialized;
	static bool s_unavailable;
	static nint s_factory;
	static nint s_factory2;
	static nint s_factory6;
	static nint s_loader;
	static nint s_owner;

	/// <summary>
	/// Draws a run through the canvas' current transform and clip, in <paramref name="color"/> times
	/// <paramref name="alpha"/>, with an unblurred shadow under it when given (as <see cref="GdiCanvas"/> draws shapes'
	/// shadows). False when DirectWrite can't: the player fills the outlines instead.
	/// </summary>
	public static bool Draw(GdiGraphics graphics, in MgGlyphRunDraw run, float alpha, bool copy, SizeF shadowOffset, MauiColor? shadow)
	{
		if (run.Glyphs.Length == 0)
			return true;
		var simulations = run.Embolden ? SimulationBold : 0;
		var face = GetFace(run.Typeface, simulations);
		if (face == 0)
			return false;

		float[] elements;
		using (var transform = graphics.Transform)
			elements = transform.Elements;
		var world = new DWRITE_MATRIX { M11 = elements[0], M12 = elements[1], M21 = elements[2], M22 = elements[3], Dx = elements[4], Dy = elements[5] };
		// A synthetic oblique leans the run about its baseline by its own skew (Skia's negative skew leans right, y down):
		// x' = x + skew * (y - baseline), then the canvas' transform.
		var matrix = run.SkewX == 0 ? world : Multiply(new DWRITE_MATRIX { M11 = 1, M21 = run.SkewX, M22 = 1, Dx = -run.SkewX * run.Y }, world);
		if (Coverage(face, run, matrix) is not { } main)
			return false;
		if (main.Width == 0)
			return true;

		var state = graphics.Save();
		try
		{
			// The coverage is in device pixels already: composited without the transform (the clip stays in device space).
			graphics.ResetTransform();
			graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
			graphics.CompositingMode = copy ? CompositingMode.SourceCopy : CompositingMode.SourceOver;
			if (shadow is { } s)
			{
				// The shadow's offset is in the canvas' local space, as GdiCanvas translates its shapes' shadows.
				var offset = matrix with { Dx = matrix.Dx + matrix.M11 * shadowOffset.Width + matrix.M21 * shadowOffset.Height, Dy = matrix.Dy + matrix.M12 * shadowOffset.Width + matrix.M22 * shadowOffset.Height };
				if (Coverage(face, run, offset) is { Width: > 0 } shade)
					Composite(graphics, shade, s.Red, s.Green, s.Blue, s.Alpha * 0.5f * alpha);
			}
			var c = run.Color;
			Composite(graphics, main, c.Red / 255f, c.Green / 255f, c.Blue / 255f, c.Alpha / 255f * alpha);
		}
		finally
		{
			graphics.Restore(state);
		}
		return true;
	}

	/// <summary><paramref name="a"/> then <paramref name="b"/>, in DirectWrite's and GDI+'s row-vector convention.</summary>
	static DWRITE_MATRIX Multiply(DWRITE_MATRIX a, DWRITE_MATRIX b) => new()
	{
		M11 = a.M11 * b.M11 + a.M12 * b.M21,
		M12 = a.M11 * b.M12 + a.M12 * b.M22,
		M21 = a.M21 * b.M11 + a.M22 * b.M21,
		M22 = a.M21 * b.M12 + a.M22 * b.M22,
		Dx = a.Dx * b.M11 + a.Dy * b.M21 + b.Dx,
		Dy = a.Dx * b.M12 + a.Dy * b.M22 + b.Dy,
	};

	readonly record struct Texture(int Left, int Top, int Width, int Height, byte[] Alpha);

	/// <summary>The run's coverage under <paramref name="matrix"/>: bounds in device pixels and a byte per pixel (empty for a run of spaces); null on failure.</summary>
	static Texture? Coverage(nint face, in MgGlyphRunDraw run, DWRITE_MATRIX matrix)
	{
		var count = run.Glyphs.Length;
		var indices = new ushort[count];
		var advances = new float[count];
		var offsets = new DWRITE_GLYPH_OFFSET[count];
		// Every glyph placed by its offset from (0, 0) with no advances: the positions HarfBuzz gave, transformed with the
		// glyphs whether or not DirectWrite transforms the baseline origin itself.
		for (var i = 0; i < count; i++)
		{
			indices[i] = run.Glyphs[i];
			offsets[i] = new DWRITE_GLYPH_OFFSET { AdvanceOffset = run.X + run.Positions[i].X, AscenderOffset = -(run.Y + run.Positions[i].Y) };
		}

		nint analysis = 0;
		try
		{
			fixed (ushort* pIndices = indices)
			fixed (float* pAdvances = advances)
			fixed (DWRITE_GLYPH_OFFSET* pOffsets = offsets)
			{
				var glyphRun = new DWRITE_GLYPH_RUN
				{
					FontFace = face,
					FontEmSize = run.Size,
					GlyphCount = (uint)count,
					GlyphIndices = pIndices,
					GlyphAdvances = pAdvances,
					GlyphOffsets = pOffsets,
				};
				var create = (delegate* unmanaged[Stdcall]<nint, DWRITE_GLYPH_RUN*, DWRITE_MATRIX*, int, int, int, int, float, float, nint*, int>)Slot(s_factory2, Factory2CreateGlyphRunAnalysis);
				if (create(s_factory2, &glyphRun, &matrix, RenderingModeNaturalSymmetric, MeasuringModeNatural, GridFitEnabled, AntialiasGrayscale, 0, 0, &analysis) < 0 || analysis == 0)
					return null;
			}

			RECT bounds;
			var getBounds = (delegate* unmanaged[Stdcall]<nint, int, RECT*, int>)Slot(analysis, AnalysisGetAlphaTextureBounds);
			if (getBounds(analysis, TextureAliased1x1, &bounds) < 0)
				return null;
			var width = bounds.Right - bounds.Left;
			var height = bounds.Bottom - bounds.Top;
			if (width <= 0 || height <= 0)
				return new Texture(0, 0, 0, 0, []);
			var alpha = new byte[width * height];
			var createTexture = (delegate* unmanaged[Stdcall]<nint, int, RECT*, byte*, uint, int>)Slot(analysis, AnalysisCreateAlphaTexture);
			fixed (byte* pAlpha = alpha)
			{
				if (createTexture(analysis, TextureAliased1x1, &bounds, pAlpha, (uint)alpha.Length) < 0)
					return null;
			}
			return new Texture(bounds.Left, bounds.Top, width, height, alpha);
		}
		finally
		{
			Release(analysis);
		}
	}

	/// <summary>Coverage times a color, premultiplied, drawn at its device position.</summary>
	static void Composite(GdiGraphics graphics, Texture texture, float red, float green, float blue, float alpha)
	{
		if (alpha <= 0)
			return;
		using var bitmap = new Bitmap(texture.Width, texture.Height, PixelFormat.Format32bppPArgb);
		var data = bitmap.LockBits(new Rectangle(0, 0, texture.Width, texture.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
		try
		{
			for (var y = 0; y < texture.Height; y++)
			{
				var row = (byte*)data.Scan0 + y * data.Stride;
				for (var x = 0; x < texture.Width; x++)
				{
					var a = texture.Alpha[y * texture.Width + x] / 255f * alpha;
					row[x * 4] = (byte)(blue * a * 255 + 0.5f);
					row[x * 4 + 1] = (byte)(green * a * 255 + 0.5f);
					row[x * 4 + 2] = (byte)(red * a * 255 + 0.5f);
					row[x * 4 + 3] = (byte)(a * 255 + 0.5f);
				}
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
		graphics.DrawImage(bitmap, new Rectangle(texture.Left, texture.Top, texture.Width, texture.Height), 0, 0, texture.Width, texture.Height, GraphicsUnit.Pixel);
	}

	// ── Faces ─────────────────────────────────────────────────────────────

	static nint GetFace(Typeface typeface, uint simulations)
	{
		lock (Gate)
		{
			if (!Initialize())
				return 0;
			if (!Typefaces.TryGetValue(typeface, out var faces))
			{
				faces = new Faces { File = CreateFile(typeface) };
				Typefaces.Add(typeface, faces);
			}
			if (faces.File == 0)
				return 0;
			if (!faces.Tried[simulations])
			{
				faces.Tried[simulations] = true;
				faces.BySimulation[simulations] = CreateFace(faces.File, typeface, simulations);
			}
			return faces.BySimulation[simulations];
		}
	}

	/// <summary>An in-memory font file over the typeface's bytes, which live as long as the app: DirectWrite reads them in place.</summary>
	static nint CreateFile(Typeface typeface)
	{
		var data = typeface.Data;
		nint file = 0;
		var create = (delegate* unmanaged[Stdcall]<nint, nint, void*, uint, nint, nint*, int>)Slot(s_loader, LoaderCreateInMemoryFontFileReference);
		fixed (byte* pointer = data)
		{
			if (create(s_loader, s_factory, pointer, (uint)data.Length, s_owner, &file) < 0)
				return 0;
		}
		return file;
	}

	static nint CreateFace(nint file, Typeface typeface, uint simulations)
	{
		var position = typeface.VariationDesignPosition;
		nint face = 0;
		if (s_factory6 != 0)
		{
			// The instance at the typeface's coordinates (none: the default instance, or a static font).
			nint resource = 0;
			var createResource = (delegate* unmanaged[Stdcall]<nint, nint, uint, nint*, int>)Slot(s_factory6, Factory6CreateFontResource);
			if (createResource(s_factory6, file, (uint)typeface.FaceIndex, &resource) < 0 || resource == 0)
				return 0;
			try
			{
				var axes = position.Select(c => new DWRITE_FONT_AXIS_VALUE { AxisTag = LittleEndianTag(c.Axis), Value = c.Value }).ToArray();
				var createFace = (delegate* unmanaged[Stdcall]<nint, uint, DWRITE_FONT_AXIS_VALUE*, uint, nint*, int>)Slot(resource, ResourceCreateFontFace);
				fixed (DWRITE_FONT_AXIS_VALUE* pAxes = axes)
				{
					if (createFace(resource, simulations, axes.Length == 0 ? null : pAxes, (uint)axes.Length, &face) < 0)
						return 0;
				}
				return face;
			}
			finally
			{
				Release(resource);
			}
		}

		// Before Windows 10 1903 there are no instances to make: a variable font's would draw at the wrong weight.
		if (position.Count > 0)
			return 0;
		int supported, fileType, faceType;
		uint faceCount;
		var analyze = (delegate* unmanaged[Stdcall]<nint, int*, int*, int*, uint*, int>)Slot(file, FontFileAnalyze);
		if (analyze(file, &supported, &fileType, &faceType, &faceCount) < 0 || supported == 0)
			return 0;
		var create = (delegate* unmanaged[Stdcall]<nint, int, uint, nint*, uint, uint, nint*, int>)Slot(s_factory, FactoryCreateFontFace);
		var files = file;
		if (create(s_factory, faceType, 1, &files, (uint)typeface.FaceIndex, simulations, &face) < 0)
			return 0;
		return face;
	}

	/// <summary>DWRITE_MAKE_FONT_AXIS_TAG: the tag's first letter in the low byte (Typeface's tags have it in the high byte).</summary>
	static uint LittleEndianTag(uint tag) => System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(tag);

	static bool Initialize()
	{
		if (s_initialized)
			return !s_unavailable;
		s_initialized = true;
		// MG_DIRECTWRITE=0: the outlines, as before (to compare, or to rule DirectWrite out).
		if (Environment.GetEnvironmentVariable("MG_DIRECTWRITE") == "0")
			return Unavailable("MG_DIRECTWRITE=0");
		try
		{
			var iid = IID_IDWriteFactory;
			nint factory;
			if (DWriteCreateFactory(0, &iid, &factory) < 0 || factory == 0)
				return Unavailable("DWriteCreateFactory failed");
			s_factory = factory;
			s_factory2 = QueryInterface(factory, IID_IDWriteFactory2);
			var factory5 = QueryInterface(factory, IID_IDWriteFactory5);
			s_factory6 = QueryInterface(factory, IID_IDWriteFactory6);
			if (s_factory2 == 0 || factory5 == 0)
				return Unavailable("IDWriteFactory5 (Windows 10 1703) is needed");

			nint loader;
			var createLoader = (delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(factory5, Factory5CreateInMemoryFontFileLoader);
			if (createLoader(factory5, &loader) < 0 || loader == 0)
				return Unavailable("CreateInMemoryFontFileLoader failed");
			var register = (delegate* unmanaged[Stdcall]<nint, nint, int>)Slot(s_factory, FactoryRegisterFontFileLoader);
			if (register(s_factory, loader) < 0)
				return Unavailable("RegisterFontFileLoader failed");
			s_loader = loader;
			s_owner = Owner.Create();
			return true;
		}
		catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
		{
			return Unavailable(ex.Message);
		}
	}

	static bool Unavailable(string reason)
	{
		s_unavailable = true;
		WindowsRenderers.Log($"DirectWrite glyph runs are off ({reason}): text is filled from glyph outlines.");
		return false;
	}

	static nint QueryInterface(nint unknown, Guid iid)
	{
		nint result = 0;
		var query = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(unknown, 0);
		return query(unknown, &iid, &result) < 0 ? 0 : result;
	}

	static void Release(nint unknown)
	{
		if (unknown == 0)
			return;
		var release = (delegate* unmanaged[Stdcall]<nint, uint>)Slot(unknown, 2);
		release(unknown);
	}

	static nint Slot(nint unknown, int index) => (*(nint**)unknown)[index];

	/// <summary>
	/// The owner object of the in-memory font files: an IUnknown that is never freed. Given one, DirectWrite reads a
	/// file's bytes in place instead of copying them (a typeface's bytes already live as long as the app).
	/// </summary>
	static class Owner
	{
		public static nint Create()
		{
			var vtable = (nint*)NativeMemory.Alloc((nuint)(3 * sizeof(nint)));
			vtable[0] = (nint)(delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)&QueryInterface;
			vtable[1] = (nint)(delegate* unmanaged[Stdcall]<nint, uint>)&AddRef;
			vtable[2] = (nint)(delegate* unmanaged[Stdcall]<nint, uint>)&Release;
			var instance = (nint*)NativeMemory.Alloc((nuint)sizeof(nint));
			instance[0] = (nint)vtable;
			return (nint)instance;
		}

		[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
		static int QueryInterface(nint self, Guid* iid, nint* result)
		{
			if (*iid == IID_IUnknown)
			{
				*result = self;
				return 0;
			}
			*result = 0;
			// E_NOINTERFACE
			return unchecked((int)0x80004002);
		}

		[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
		static uint AddRef(nint self) => 1;

		[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
		static uint Release(nint self) => 1;
	}

	[LibraryImport("dwrite.dll")]
	private static partial int DWriteCreateFactory(int factoryType, Guid* iid, nint* factory);

	[StructLayout(LayoutKind.Sequential)]
	struct DWRITE_GLYPH_RUN
	{
		public nint FontFace;
		public float FontEmSize;
		public uint GlyphCount;
		public ushort* GlyphIndices;
		public float* GlyphAdvances;
		public DWRITE_GLYPH_OFFSET* GlyphOffsets;
		public int IsSideways;
		public uint BidiLevel;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct DWRITE_GLYPH_OFFSET
	{
		public float AdvanceOffset;
		public float AscenderOffset;
	}

	[StructLayout(LayoutKind.Sequential)]
	record struct DWRITE_MATRIX
	{
		public float M11;
		public float M12;
		public float M21;
		public float M22;
		public float Dx;
		public float Dy;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct DWRITE_FONT_AXIS_VALUE
	{
		public uint AxisTag;
		public float Value;
	}

	[StructLayout(LayoutKind.Sequential)]
	struct RECT
	{
		public int Left;
		public int Top;
		public int Right;
		public int Bottom;
	}
}
