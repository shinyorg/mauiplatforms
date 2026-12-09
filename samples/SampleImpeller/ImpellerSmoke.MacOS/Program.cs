using System.Runtime.InteropServices;
using AppKit;
using CoreGraphics;
using Foundation;
using HarfBuzzSharp;
using Metal;
using MetalKit;
using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;

namespace ImpellerSmoke;

static class Program
{
	static void Main()
	{
		NSApplication.Init();
		var app = NSApplication.SharedApplication;
		app.ActivationPolicy = NSApplicationActivationPolicy.Regular;
		Console.WriteLine($"libimpeller {ImpellerLibrary.FormatVersion(ImpellerLibrary.NativeVersion)}, binding {ImpellerLibrary.FormatVersion(ImpellerApi.Version)}");

		var window = new NSWindow(new CGRect(200, 200, 640, 420), NSWindowStyle.Titled | NSWindowStyle.Closable | NSWindowStyle.Resizable, NSBackingStore.Buffered, false)
		{
			Title = "Impeller Smoke",
		};
		var device = MTLDevice.SystemDefault ?? throw new InvalidOperationException("No Metal device");
		var view = new MTKView(window.ContentView!.Bounds, device)
		{
			ColorPixelFormat = MTLPixelFormat.BGRA8Unorm,
			AutoresizingMask = NSViewResizingMask.WidthSizable | NSViewResizingMask.HeightSizable,
		};
		var renderer = new SmokeRenderer();
		view.Delegate = renderer;
		window.ContentView!.AddSubview(view);
		window.MakeKeyAndOrderFront(null);
		app.ActivateIgnoringOtherApps(true);

		if (Environment.GetEnvironmentVariable("SMOKE_SHOT") is { Length: > 0 } shot)
		{
			NSTimer.CreateScheduledTimer(2.5, false, _ =>
			{
				WindowCapture.Save(window, shot);
				Console.WriteLine($"frames={renderer.Frames} shot={shot}");
				app.Terminate(null);
			});
		}
		app.Run();
	}
}

/// <summary>Draws a fixed scene with Impeller into the MTKView's drawables.</summary>
sealed unsafe class SmokeRenderer : MTKViewDelegate
{
	readonly ImpellerContext _context;
	readonly ImpellerTexture _texture;
	readonly ImpellerTexture _metalTexture;
	readonly ImpellerTypeface _typeface;
	readonly GCHandle _fontBytes;
	readonly GCHandle _pixels;
	readonly ushort[] _glyphs;
	readonly ImpellerPoint[] _positions;
	public int Frames;

	public SmokeRenderer()
	{
		_context = ImpellerContextCreateMetalNew(ImpellerApi.Version);
		if (_context.IsNull)
			throw new InvalidOperationException("ImpellerContextCreateMetalNew failed (library/binding version mismatch?)");

		// A 64×64 checkerboard as a texture (RGBA8888, unpremultiplied alpha is opaque here).
		const int size = 64;
		var rgba = GC.AllocateArray<byte>(size * size * 4, pinned: true);
		for (var y = 0; y < size; y++)
		{
			for (var x = 0; x < size; x++)
			{
				var light = ((x / 8) + (y / 8)) % 2 == 0;
				var i = (y * size + x) * 4;
				rgba[i] = light ? (byte)250 : (byte)40;
				rgba[i + 1] = light ? (byte)200 : (byte)90;
				rgba[i + 2] = light ? (byte)60 : (byte)160;
				rgba[i + 3] = 255;
			}
		}
		_pixels = GCHandle.Alloc(rgba, GCHandleType.Pinned);
		var descriptor = new ImpellerTextureDescriptor { pixel_format = ImpellerPixelFormat.RGBA8888, size = new ImpellerISize { width = size, height = size }, mip_count = 1 };
		var mapping = new ImpellerMapping { data = (byte*)_pixels.AddrOfPinnedObject(), length = (ulong)rgba.Length };
		_texture = ImpellerTextureCreateWithContentsNew(_context, &descriptor, &mapping, 0);

		// A BGRA MTLTexture (as video frames arrive) imported without a copy: a teal square with an orange stripe.
		var device = MTLDevice.SystemDefault!;
		var metal = device.CreateTexture(MTLTextureDescriptor.CreateTexture2DDescriptor(MTLPixelFormat.BGRA8Unorm, 64, 64, false))!;
		var bgra = new byte[64 * 64 * 4];
		for (var i = 0; i < 64 * 64; i++)
		{
			var stripe = (i / 64) is >= 28 and < 36;
			bgra[i * 4] = stripe ? (byte)30 : (byte)160;      // B
			bgra[i * 4 + 1] = stripe ? (byte)140 : (byte)170; // G
			bgra[i * 4 + 2] = stripe ? (byte)250 : (byte)20;  // R
			bgra[i * 4 + 3] = 255;
		}
		fixed (byte* data = bgra)
			metal.ReplaceRegion(new MTLRegion(new MTLOrigin(0, 0, 0), new MTLSize(64, 64, 1)), 0, (nint)data, 64 * 4);
		var metalDescriptor = new ImpellerTextureDescriptor { pixel_format = ImpellerPixelFormat.BGRA8888, size = new ImpellerISize { width = 64, height = 64 }, mip_count = 1 };
		_metalTexture = ImpellerTextureCreateWithMetalTextureNew(_context, &metalDescriptor, metal.Handle);
		Console.WriteLine($"metal texture import: {(_metalTexture.IsNull ? "failed" : "ok")}");

		// Text: HarfBuzz shapes, Impeller draws the positioned glyphs (the Avalonia fork's glyph runs).
		var fontData = File.ReadAllBytes("/System/Library/Fonts/Supplemental/Arial.ttf");
		_fontBytes = GCHandle.Alloc(fontData, GCHandleType.Pinned);
		var fontMapping = new ImpellerMapping { data = (byte*)_fontBytes.AddrOfPinnedObject(), length = (ulong)fontData.Length };
		_typeface = ImpellerTypefaceNew(&fontMapping, 0, 0);
		(_glyphs, _positions) = Shape(fontData, "Impeller draws MAUI. ffi ✓ AVATAR", 28);
	}

	static (ushort[] Glyphs, ImpellerPoint[] Positions) Shape(byte[] fontData, string text, float size)
	{
		using var blob = new Blob(Marshal.UnsafeAddrOfPinnedArrayElement(fontData, 0), fontData.Length, MemoryMode.ReadOnly);
		using var face = new Face(blob, 0);
		using var font = new HarfBuzzSharp.Font(face);
		var upem = face.UnitsPerEm;
		using var buffer = new HarfBuzzSharp.Buffer();
		buffer.AddUtf16(text);
		buffer.GuessSegmentProperties();
		font.Shape(buffer);
		var infos = buffer.GlyphInfos;
		var positions = buffer.GlyphPositions;
		var glyphs = new ushort[infos.Length];
		var points = new ImpellerPoint[infos.Length];
		var scale = size / upem;
		var x = 0f;
		for (var i = 0; i < infos.Length; i++)
		{
			glyphs[i] = (ushort)infos[i].Codepoint;
			points[i] = new ImpellerPoint { x = x + positions[i].XOffset * scale, y = -positions[i].YOffset * scale };
			x += positions[i].XAdvance * scale;
		}
		return (glyphs, points);
	}

	public override void DrawableSizeWillChange(MTKView view, CGSize size)
	{
	}

	public override void Draw(MTKView view)
	{
		var drawable = view.CurrentDrawable;
		if (drawable is null)
			return;
		var surface = ImpellerSurfaceCreateWrappedMetalDrawableNew(_context, drawable.Handle);
		if (surface.IsNull)
			return;
		var scale = (float)(view.Window?.BackingScaleFactor ?? 2);
		var builder = ImpellerDisplayListBuilderNew(null);
		ImpellerDisplayListBuilderScale(builder, scale, scale);

		var paint = ImpellerPaintNew();
		SetColor(paint, 0.96f, 0.96f, 0.98f, 1);
		ImpellerDisplayListBuilderDrawPaint(builder, paint);

		// A shadowed, gradient-filled card.
		var card = new ImpellerRect { x = 40, y = 40, width = 300, height = 160 };
		var radii = Radii(18);
		var cardPathBuilder = ImpellerPathBuilderNew();
		ImpellerPathBuilderAddRoundedRect(cardPathBuilder, &card, &radii);
		var cardPath = ImpellerPathBuilderTakePathNew(cardPathBuilder, ImpellerFillType.NonZero);
		var shadow = new ImpellerColor { red = 0, green = 0, blue = 0, alpha = 0.6f };
		ImpellerDisplayListBuilderDrawShadow(builder, cardPath, &shadow, 8, false, scale);
		var start = new ImpellerPoint { x = 40, y = 40 };
		var end = new ImpellerPoint { x = 340, y = 200 };
		var colors = stackalloc ImpellerColor[2];
		colors[0] = new ImpellerColor { red = 0.38f, green = 0.2f, blue = 0.93f, alpha = 1 };
		colors[1] = new ImpellerColor { red = 0.05f, green = 0.65f, blue = 0.9f, alpha = 1 };
		var stops = stackalloc float[2] { 0, 1 };
		var gradient = ImpellerColorSourceCreateLinearGradientNew(&start, &end, 2, colors, stops, ImpellerTileMode.Clamp, null);
		var fill = ImpellerPaintNew();
		ImpellerPaintSetColorSource(fill, gradient);
		ImpellerDisplayListBuilderDrawRoundedRect(builder, &card, &radii, fill);

		// A stroked arc and a texture.
		var stroke = ImpellerPaintNew();
		SetColor(stroke, 0.95f, 0.3f, 0.35f, 1);
		ImpellerPaintSetDrawStyle(stroke, ImpellerDrawStyle.Stroke);
		ImpellerPaintSetStrokeWidth(stroke, 10);
		ImpellerPaintSetStrokeCap(stroke, ImpellerStrokeCap.Round);
		var arcBuilder = ImpellerPathBuilderNew();
		var oval = new ImpellerRect { x = 400, y = 50, width = 140, height = 140 };
		ImpellerPathBuilderAddArc(arcBuilder, &oval, -90, 200);
		var arc = ImpellerPathBuilderTakePathNew(arcBuilder, ImpellerFillType.NonZero);
		ImpellerDisplayListBuilderDrawPath(builder, arc, stroke);
		var src = new ImpellerRect { x = 0, y = 0, width = 64, height = 64 };
		var dst = new ImpellerRect { x = 440, y = 90, width = 64, height = 64 };
		ImpellerDisplayListBuilderDrawTextureRect(builder, _texture, &src, &dst, ImpellerTextureSampling.Linear, ImpellerPaint.Null);
		var metalDst = new ImpellerRect { x = 560, y = 90, width = 64, height = 64 };
		ImpellerDisplayListBuilderDrawTextureRect(builder, _metalTexture, &src, &metalDst, ImpellerTextureSampling.Linear, ImpellerPaint.Null);

		// HarfBuzz-shaped text as a glyph run.
		var options = new ImpellerGlyphRunOptions { edging = ImpellerFontEdging.AntiAlias, hinting = ImpellerFontHinting.Slight };
		fixed (ushort* glyphs = _glyphs)
		fixed (ImpellerPoint* positions = _positions)
		{
			var run = ImpellerGlyphRunNew(_typeface, 28, &options, (uint)_glyphs.Length, glyphs, positions);
			var origin = new ImpellerPoint { x = 40, y = 270 };
			var text = ImpellerPaintNew();
			SetColor(text, 0.1f, 0.1f, 0.15f, 1);
			ImpellerDisplayListBuilderDrawGlyphRun(builder, run, &origin, text);
			ImpellerPaintRelease(text);
			ImpellerGlyphRunRelease(run);
		}

		var displayList = ImpellerDisplayListBuilderCreateDisplayListNew(builder);
		ImpellerSurfaceDrawDisplayList(surface, displayList);
		ImpellerSurfacePresent(surface);
		Frames++;

		ImpellerDisplayListRelease(displayList);
		ImpellerPathRelease(arc);
		ImpellerPathBuilderRelease(arcBuilder);
		ImpellerPathRelease(cardPath);
		ImpellerPathBuilderRelease(cardPathBuilder);
		ImpellerColorSourceRelease(gradient);
		ImpellerPaintRelease(fill);
		ImpellerPaintRelease(stroke);
		ImpellerPaintRelease(paint);
		ImpellerDisplayListBuilderRelease(builder);
		ImpellerSurfaceRelease(surface);
	}

	static void SetColor(ImpellerPaint paint, float r, float g, float b, float a)
	{
		var color = new ImpellerColor { red = r, green = g, blue = b, alpha = a, color_space = ImpellerColorSpace.SRGB };
		ImpellerPaintSetColor(paint, &color);
	}

	static ImpellerRoundingRadii Radii(float r)
	{
		var p = new ImpellerPoint { x = r, y = r };
		return new ImpellerRoundingRadii { top_left = p, top_right = p, bottom_left = p, bottom_right = p };
	}
}

/// <summary>Writes the window's pixels (this window only) to a PNG.</summary>
static class WindowCapture
{
	[DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
	static extern nint CGWindowListCreateImage(CGRect bounds, uint listOption, uint windowId, uint imageOption);

	public static void Save(NSWindow window, string path)
	{
		// kCGWindowListOptionIncludingWindow, kCGWindowImageBoundsIgnoreFraming.
		var handle = CGWindowListCreateImage(CGRect.Null, 1 << 3, (uint)window.WindowNumber, 1 << 0);
		if (handle == 0)
		{
			Console.Error.WriteLine("capture failed");
			return;
		}
		using var image = ObjCRuntime.Runtime.GetINativeObject<CGImage>(handle, true)!;
		using var rep = new NSBitmapImageRep(image);
		var data = rep.RepresentationUsingTypeProperties(NSBitmapImageFileType.Png, new NSDictionary());
		data.Save(path, true);
	}
}
