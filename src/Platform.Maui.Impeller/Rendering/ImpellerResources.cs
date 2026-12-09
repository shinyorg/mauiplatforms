using System.Runtime.CompilerServices;
using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// The process's Impeller context, made by the host from its GPU API (Metal on Apple, OpenGL ES on Android and Linux,
/// Vulkan on Windows) before the first frame. Textures (images, glyph rasterizations) are made on it.
/// </summary>
public static class ImpellerGraphics
{
	static ImpellerContext s_context;

	/// <summary>The context the host made, or null before it did.</summary>
	public static ImpellerContext Context => s_context;

	static Func<RenderPicture, int, int, RenderBitmap?>? s_rasterizer;

	/// <summary>
	/// Draws a picture into a bitmap of the given pixel size, off screen: what <see cref="ImpellerRoot.Snapshot"/>
	/// uses. By default an offscreen Impeller surface read back to the CPU (<see cref="RasterizeOffscreen"/>), once a
	/// host has set the context; hosts may replace it.
	/// </summary>
	public static Func<RenderPicture, int, int, RenderBitmap?>? Rasterizer
	{
		get => s_rasterizer ?? (HasContext ? RasterizeOffscreen : null);
		set => s_rasterizer = value;
	}

	/// <summary>Draws <paramref name="picture"/> into an offscreen surface and reads it back (premultiplied RGBA).</summary>
	public static unsafe RenderBitmap? RasterizeOffscreen(RenderPicture picture, int width, int height)
	{
		if (!HasContext || width <= 0 || height <= 0 || picture.DisplayList.IsNull)
			return null;
		var size = new ImpellerISize { width = width, height = height };
		var surface = ImpellerSurfaceCreateOffscreenNew(s_context, &size, false);
		if (surface.IsNull)
			return null;
		try
		{
			if (!ImpellerSurfaceDrawDisplayList(surface, picture.DisplayList))
				return null;
			var bitmap = new RenderBitmap(width, height);
			fixed (byte* pixels = bitmap.Pixels)
			{
				if (!ImpellerSurfaceReadPixels(surface, pixels, (ulong)bitmap.Pixels.Length))
					return null;
			}
			return bitmap;
		}
		finally
		{
			ImpellerSurfaceRelease(surface);
		}
	}

	/// <summary>True once a host set the context.</summary>
	public static bool HasContext => !s_context.IsNull;

	/// <summary>
	/// Hosts: sets the context (the backend keeps a reference). Checks that the loaded native library is the build
	/// the binding was generated from: Impeller's ABI changes between builds.
	/// </summary>
	public static void SetContext(ImpellerContext context)
	{
		if (context.IsNull)
			throw new ArgumentException("The Impeller context is null.", nameof(context));
		if (!s_context.IsNull)
			ImpellerContextRelease(s_context);
		ImpellerContextRetain(context);
		s_context = context;
	}

	/// <summary>Throws a clear error when libimpeller isn't the pinned build (Impeller refuses contexts then).</summary>
	public static void EnsureCompatibleLibrary()
	{
		if (!ImpellerLibrary.IsCompatible)
		{
			throw new InvalidOperationException(
				$"libimpeller is version {ImpellerLibrary.FormatVersion(ImpellerLibrary.NativeVersion)} but Platform.Maui.Impeller was built for "
				+ $"{ImpellerLibrary.FormatVersion(ImpellerApi.Version)}: use the native build from eng/impeller/impeller.lock.json.");
		}
	}
}

/// <summary>Native Impeller paths for <see cref="RenderPath"/>s, made on first draw and kept while the path is unchanged.</summary>
static class NativePaths
{
	sealed class Entry
	{
		public int Version = -1;
		public ImpellerPath Path;

		~Entry()
		{
			if (!Path.IsNull)
				ImpellerPathRelease(Path);
		}
	}

	static readonly ConditionalWeakTable<RenderPath, Entry> Cache = new();

	/// <summary>The native path for <paramref name="path"/> (owned by the cache: don't release it).</summary>
	public static ImpellerPath Get(RenderPath path)
	{
		var entry = Cache.GetOrCreateValue(path);
		if (entry.Version == path.Version && !entry.Path.IsNull)
			return entry.Path;
		if (!entry.Path.IsNull)
			ImpellerPathRelease(entry.Path);
		entry.Path = Build(path);
		entry.Version = path.Version;
		return entry.Path;
	}

	/// <summary>Builds a new native path (the caller releases it). Conics become cubics: Impeller has none.</summary>
	public static unsafe ImpellerPath Build(RenderPath path)
	{
		var builder = ImpellerPathBuilderNew();
		foreach (var s in path.Segments())
		{
			switch (s.Verb)
			{
				case RenderPathVerb.Move:
				{
					var p = s.P0.ToImpeller();
					ImpellerPathBuilderMoveTo(builder, &p);
					break;
				}
				case RenderPathVerb.Line:
				{
					var p = s.P1.ToImpeller();
					ImpellerPathBuilderLineTo(builder, &p);
					break;
				}
				case RenderPathVerb.Quad:
				{
					var c = s.P1.ToImpeller();
					var e = s.P2.ToImpeller();
					ImpellerPathBuilderQuadraticCurveTo(builder, &c, &e);
					break;
				}
				case RenderPathVerb.Conic:
				{
					var (c1, c2) = RenderPath.ConicToCubic(s.P0, s.P1, s.P2, s.Weight);
					var a = c1.ToImpeller();
					var b = c2.ToImpeller();
					var e = s.P2.ToImpeller();
					ImpellerPathBuilderCubicCurveTo(builder, &a, &b, &e);
					break;
				}
				case RenderPathVerb.Cubic:
				{
					var a = s.P1.ToImpeller();
					var b = s.P2.ToImpeller();
					var e = s.P3.ToImpeller();
					ImpellerPathBuilderCubicCurveTo(builder, &a, &b, &e);
					break;
				}
				case RenderPathVerb.Close:
					ImpellerPathBuilderClose(builder);
					break;
			}
		}
		var result = ImpellerPathBuilderTakePathNew(builder, path.FillType.ToImpeller());
		ImpellerPathBuilderRelease(builder);
		return result;
	}
}

/// <summary>Native glyph runs for a laid-out run of text, kept with the run (text layouts are reused frame to frame).</summary>
sealed class NativeGlyphRun
{
	ImpellerGlyphRun _run;

	public unsafe NativeGlyphRun(TextFont font, ushort[] glyphs, RenderPoint[] positions)
	{
		var options = new ImpellerGlyphRunOptions
		{
			skew_x = font.SkewX,
			edging = ImpellerFontEdging.AntiAlias,
			hinting = ImpellerFontHinting.Slight,
			embolden = font.Embolden,
		};
		var typeface = font.Typeface.NativeTypeface;
		if (typeface.IsNull || glyphs.Length == 0)
			return;
		var points = new ImpellerPoint[positions.Length];
		for (var i = 0; i < positions.Length; i++)
			points[i] = positions[i].ToImpeller();
		fixed (ushort* g = glyphs)
		fixed (ImpellerPoint* p = points)
			_run = ImpellerGlyphRunNew(typeface, font.Size, &options, (uint)glyphs.Length, g, p);
	}

	public ImpellerGlyphRun Handle => _run;

	~NativeGlyphRun()
	{
		if (!_run.IsNull)
			ImpellerGlyphRunRelease(_run);
	}
}
