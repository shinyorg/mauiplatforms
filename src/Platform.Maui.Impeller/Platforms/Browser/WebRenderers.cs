using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Maui.Platform.Impeller.Interop;
using Microsoft.Maui.Platform.Impeller.Media;
using Microsoft.Maui.Platform.Impeller.Web.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;

namespace Microsoft.Maui.Platform.Impeller.Web;

/// <summary>Which GPU path draws the canvas. Impeller on the web is WebGL2 (its OpenGL ES backend), as in Flutter.</summary>
public enum WebRenderBackend
{
	/// <summary>Impeller's OpenGL ES backend over WebGL2.</summary>
	WebGl,
}

/// <summary>
/// Draws a frame onto a canvas whose pixels may still be the last frame's: the bool says whether they are (false: draw
/// everything). Returns what was repainted.
/// </summary>
internal delegate ImpellerFrameDamage WebFrameDraw(ImpellerCanvas canvas, bool contentPreserved);

/// <summary>Draws a window's scene into the page's canvas, one frame at a time.</summary>
[SupportedOSPlatform("browser")]
internal interface IWebRenderer : IDisposable
{
	WebRenderBackend Backend { get; }

	/// <summary>
	/// Draws a frame <paramref name="width"/> by <paramref name="height"/> device pixels with <paramref name="draw"/>,
	/// into a surface that keeps the last frame, then copies it to the canvas. False when the backend failed.
	/// </summary>
	bool Render(WebFrameDraw draw, int width, int height);
}

/// <summary>The native side of the web host, linked into dotnet.native.wasm with libimpeller.a (impeller-web.c).</summary>
[SupportedOSPlatform("browser")]
internal static unsafe partial class ImpellerWebNative
{
	/// <summary>An Impeller OpenGL ES context on the current WebGL2 context (GL functions from Emscripten's GL layer).</summary>
	[LibraryImport(ImpellerLibrary.Name)]
	public static partial nint impeller_web_create_gl_context(uint version);
}

/// <summary>
/// Impeller over WebGL2. The page's canvas has one WebGL2 context, made by Emscripten's GL object (maui-impeller-web.js)
/// and current for the page's lifetime; Impeller's OpenGL ES context draws on it. Frames repaint their damage into a
/// retained offscreen surface (the canvas' drawing buffer isn't preserved), which is copied to the canvas' framebuffer.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed unsafe class WebGlRenderer : IWebRenderer, IImpellerGpuFrame
{
	readonly ImpellerContext _context;
	readonly int _framebuffer;
	readonly ImpellerRetainedSurface _retained = new();

	WebGlRenderer(ImpellerContext context, int framebuffer)
	{
		_context = context;
		_framebuffer = framebuffer;
	}

	public WebRenderBackend Backend => WebRenderBackend.WebGl;

	public static WebGlRenderer? Create()
	{
		using var info = ImpellerWebJs.InitWebGl();
		if (info is null)
			return null;
		ImpellerGraphics.EnsureCompatibleLibrary();
		var context = new ImpellerContext(ImpellerWebNative.impeller_web_create_gl_context(ImpellerApi.Version));
		if (context.IsNull)
		{
			Console.Error.WriteLine("[maui-impeller] Impeller couldn't create an OpenGL ES context on WebGL2.");
			return null;
		}
		ImpellerGraphics.SetContext(context);
		return new WebGlRenderer(context, info.GetPropertyAsInt32("fbo"));
	}

	public bool Render(WebFrameDraw draw, int width, int height)
	{
		ImpellerWebJs.MakeGlCurrent();
		var bounds = RenderRect.Create(width, height);
		var retained = _retained.Acquire(width, height, out var preserved);
		ImpellerFrameDamage damage;
		var displayList = default(ImpellerDisplayList);
		try
		{
			using var canvas = new ImpellerCanvas(bounds);
			using (ImpellerGpuFrame.Enter(this))
				damage = draw(canvas, retained && preserved);
			if (retained)
				_retained.Draw(canvas);
			else
				displayList = canvas.TakeDisplayList();
		}
		catch
		{
			_retained.Invalidate();
			throw;
		}

		// The canvas shows the last frame until something draws into its drawing buffer again.
		if (retained && damage.IsEmpty)
			return true;
		var size = new ImpellerISize { width = width, height = height };
		var surface = ImpellerSurfaceCreateWrappedFBONew(_context, (ulong)_framebuffer, ImpellerPixelFormat.RGBA8888, &size);
		if (surface.IsNull)
		{
			if (!displayList.IsNull)
				ImpellerDisplayListRelease(displayList);
			return false;
		}
		try
		{
			if (retained)
				_retained.Present(surface);
			else
				ImpellerSurfaceDrawDisplayList(surface, displayList);
			ImpellerSurfacePresent(surface);
		}
		finally
		{
			if (!displayList.IsNull)
				ImpellerDisplayListRelease(displayList);
			ImpellerSurfaceRelease(surface);
		}
		return true;
	}

	public ImpellerExternalTextureKind TextureKind => ImpellerExternalTextureKind.Gl;

	/// <summary>
	/// GL textures the media module owns can't be adopted (Impeller would delete them): video frames take the pixel
	/// path instead.
	/// </summary>
	public RenderImage? Wrap(in ImpellerExternalTexture texture) => null;

	public void OnCompleted(Action release) => release();

	public void Dispose()
	{
		// Kept for the page's lifetime: the WebGL2 context lives as long as the page.
	}
}
