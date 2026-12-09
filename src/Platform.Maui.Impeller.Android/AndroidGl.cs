using System.Runtime.InteropServices;
using Android.Opengl;
using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;

namespace Microsoft.Maui.Platform.Impeller.Android;

/// <summary>
/// The process's OpenGL ES context and the Impeller context on it, shared by every window: one EGL context (ES 3, ES 2
/// as a fallback) that each window's EGL window surface is made current with while it draws, and a 1×1 pbuffer that
/// keeps it current when no window surface exists (snapshots, textures made before the first frame). Everything runs
/// on the UI thread, where MAUI and the scene live.
/// </summary>
internal static unsafe partial class AndroidGl
{
	static EGLSurface? s_pbuffer;
	static ImpellerContext s_impeller;
	static nint s_gles;

	public static EGLDisplay? Display { get; private set; }

	public static EGLConfig? Config { get; private set; }

	public static EGLContext? Context { get; private set; }

	/// <summary>Whether the context is ES 3 (it has vertex array objects).</summary>
	public static bool IsEs3 { get; private set; }

	/// <summary>Makes the EGL context and Impeller's GLES context on it, once; current on the pbuffer afterwards.</summary>
	public static void EnsureContext()
	{
		if (Context is not null)
			return;
		var display = EGL14.EglGetDisplay(EGL14.EglDefaultDisplay);
		var version = new int[2];
		if (display is null || !EGL14.EglInitialize(display, version, 0, version, 1))
			throw new PlatformNotSupportedException("EGL could not be initialized.");

		const int EglOpenGlEs3Bit = 0x40;
		int[] attributes =
		[
			EGL14.EglRenderableType, EglOpenGlEs3Bit | EGL14.EglOpenglEs2Bit,
			EGL14.EglRedSize, 8, EGL14.EglGreenSize, 8, EGL14.EglBlueSize, 8, EGL14.EglAlphaSize, 8,
			EGL14.EglDepthSize, 0, EGL14.EglStencilSize, 8,
			EGL14.EglSurfaceType, EGL14.EglWindowBit | EGL14.EglPbufferBit,
			EGL14.EglNone,
		];
		var configs = new EGLConfig[1];
		var count = new int[1];
		if (!EGL14.EglChooseConfig(display, attributes, 0, configs, 0, 1, count, 0) || count[0] == 0)
			throw new PlatformNotSupportedException("No EGL configuration for an RGBA8888 window surface.");
		var config = configs[0];

		var context = EGL14.EglCreateContext(display, config, EGL14.EglNoContext, [EGL14.EglContextClientVersion, 3, EGL14.EglNone], 0);
		IsEs3 = context is not null && context != EGL14.EglNoContext;
		if (!IsEs3)
			context = EGL14.EglCreateContext(display, config, EGL14.EglNoContext, [EGL14.EglContextClientVersion, 2, EGL14.EglNone], 0);
		if (context is null || context == EGL14.EglNoContext)
			throw new PlatformNotSupportedException("OpenGL ES could not create a context.");

		var pbuffer = EGL14.EglCreatePbufferSurface(display, config, [EGL14.EglWidth, 1, EGL14.EglHeight, 1, EGL14.EglNone], 0);
		if (pbuffer is null || !EGL14.EglMakeCurrent(display, pbuffer, pbuffer, context))
			throw new PlatformNotSupportedException("OpenGL ES could not make its context current.");

		ImpellerGraphics.EnsureCompatibleLibrary();
		s_gles = NativeLibrary.TryLoad(IsEs3 ? "libGLESv3.so" : "libGLESv2.so", out var gles) ? gles : NativeLibrary.Load("libGLESv2.so");
		var impeller = ImpellerContextCreateOpenGLESNew(ImpellerApi.Version, (nint)(delegate* unmanaged<byte*, void*, nint>)&GetProcAddress, 0);
		if (impeller.IsNull)
			throw new PlatformNotSupportedException("Impeller couldn't create an OpenGL ES context.");

		Display = display;
		Config = config;
		Context = context;
		s_pbuffer = pbuffer;
		s_impeller = impeller;
		ImpellerGraphics.SetContext(impeller);
	}

	/// <summary>Makes the context current on <paramref name="surface"/> (a window's), false when EGL refuses.</summary>
	public static bool MakeCurrent(EGLSurface surface) => EGL14.EglMakeCurrent(Display, surface, surface, Context);

	/// <summary>A window surface is going away: the context stays current, on the pbuffer.</summary>
	public static void MakePbufferCurrent()
	{
		if (Display is not null && s_pbuffer is not null)
			EGL14.EglMakeCurrent(Display, s_pbuffer, s_pbuffer, Context);
	}

	public static ImpellerContext Impeller => s_impeller;

	/// <summary>GL functions for Impeller: the GLES library's exports, else eglGetProcAddress (extensions).</summary>
	[UnmanagedCallersOnly]
	static nint GetProcAddress(byte* name, void* userData)
	{
		var symbol = Marshal.PtrToStringUTF8((nint)name);
		if (symbol is null)
			return 0;
		return NativeLibrary.TryGetExport(s_gles, symbol, out var address) ? address : eglGetProcAddress(name);
	}

	[LibraryImport("libEGL.so")]
	private static partial nint eglGetProcAddress(byte* name);
}

/// <summary>
/// Copies a GL_TEXTURE_EXTERNAL_OES texture (a SurfaceTexture fed by a decoder or camera, which Impeller can't sample)
/// into a GL_TEXTURE_2D texture Impeller has adopted, texel for texel (the source's rotation and mirror are applied by
/// the node that draws it). Runs while the scene records, before Impeller draws, and leaves the GL state Impeller
/// relies on as it found it (framebuffer, program, buffers, vertex array, viewport).
/// </summary>
internal sealed unsafe class AndroidExternalTextureCopy : IDisposable
{
	// GL enums whose GLES20 constant names are taken by the functions of the same name.
	const int GlActiveTextureBinding = 0x84E0;
	const int GlBlendCap = 0x0BE2;
	const int GlCullFaceCap = 0x0B44;

	const string VertexShader = """
		attribute vec2 aPos;
		varying vec2 vUv;
		void main() { vUv = aPos * 0.5 + 0.5; gl_Position = vec4(aPos, 0.0, 1.0); }
		""";

	const string FragmentShader = """
		#extension GL_OES_EGL_image_external : require
		precision mediump float;
		uniform samplerExternalOES uTex;
		varying vec2 vUv;
		void main() { gl_FragColor = texture2D(uTex, vUv); }
		""";

	static int s_program;
	static int s_position;
	static int s_sampler;
	static int s_quad;

	int _framebuffer;
	int _texture;
	int _width, _height;

	/// <summary>The adopted texture as an image (the same one each frame: its contents change), or null before the first copy.</summary>
	public RenderImage? Image { get; private set; }

	/// <summary>Copies <paramref name="external"/> (<paramref name="width"/> by <paramref name="height"/>) into the 2D texture.</summary>
	public bool Copy(int external, int width, int height)
	{
		if (external == 0 || width <= 0 || height <= 0 || !ImpellerGraphics.HasContext || !EnsureProgram())
			return false;
		if (!EnsureTarget(width, height))
			return false;

		var saved = new int[6];
		GLES20.GlGetIntegerv(GLES20.GlFramebufferBinding, saved, 0);
		GLES20.GlGetIntegerv(GLES20.GlCurrentProgram, saved, 1);
		GLES20.GlGetIntegerv(GLES20.GlArrayBufferBinding, saved, 2);
		GLES20.GlGetIntegerv(GlActiveTextureBinding, saved, 3);
		if (AndroidGl.IsEs3)
			GLES20.GlGetIntegerv(GLES30.GlVertexArrayBinding, saved, 4);
		var viewport = new int[4];
		GLES20.GlGetIntegerv(0x0BA2 /* GL_VIEWPORT */, viewport, 0);

		if (AndroidGl.IsEs3)
			GLES30.GlBindVertexArray(0);
		GLES20.GlBindFramebuffer(GLES20.GlFramebuffer, _framebuffer);
		GLES20.GlViewport(0, 0, width, height);
		GLES20.GlDisable(GlBlendCap);
		GLES20.GlDisable(GLES20.GlScissorTest);
		GLES20.GlDisable(GLES20.GlStencilTest);
		GLES20.GlDisable(GLES20.GlDepthTest);
		GLES20.GlDisable(GlCullFaceCap);
		GLES20.GlColorMask(true, true, true, true);
		GLES20.GlUseProgram(s_program);
		GLES20.GlActiveTexture(GLES20.GlTexture0);
		GLES20.GlBindTexture(GLES11Ext.GlTextureExternalOes, external);
		GLES20.GlUniform1i(s_sampler, 0);
		GLES20.GlBindBuffer(GLES20.GlArrayBuffer, s_quad);
		GLES20.GlEnableVertexAttribArray(s_position);
		GLES20.GlVertexAttribPointer(s_position, 2, GLES20.GlFloat, false, 0, 0);
		GLES20.GlDrawArrays(GLES20.GlTriangleStrip, 0, 4);
		GLES20.GlDisableVertexAttribArray(s_position);
		GLES20.GlBindTexture(GLES11Ext.GlTextureExternalOes, 0);

		GLES20.GlBindFramebuffer(GLES20.GlFramebuffer, saved[0]);
		GLES20.GlUseProgram(saved[1]);
		GLES20.GlBindBuffer(GLES20.GlArrayBuffer, saved[2]);
		GLES20.GlActiveTexture(saved[3]);
		if (AndroidGl.IsEs3)
			GLES30.GlBindVertexArray(saved[4]);
		GLES20.GlViewport(viewport[0], viewport[1], viewport[2], viewport[3]);
		return true;
	}

	/// <summary>The 2D texture and its framebuffer at this size (new ones when the size changed), adopted by Impeller.</summary>
	bool EnsureTarget(int width, int height)
	{
		if (Image is not null && _width == width && _height == height)
			return true;
		Release();
		var names = new int[1];
		GLES20.GlGenTextures(1, names, 0);
		_texture = names[0];
		if (_texture == 0)
			return false;
		var savedTexture = new int[1];
		GLES20.GlGetIntegerv(GLES20.GlTextureBinding2d, savedTexture, 0);
		GLES20.GlBindTexture(GLES20.GlTexture2d, _texture);
		GLES20.GlTexImage2D(GLES20.GlTexture2d, 0, GLES20.GlRgba, width, height, 0, GLES20.GlRgba, GLES20.GlUnsignedByte, null);
		GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureMinFilter, GLES20.GlLinear);
		GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureMagFilter, GLES20.GlLinear);
		GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureWrapS, GLES20.GlClampToEdge);
		GLES20.GlTexParameteri(GLES20.GlTexture2d, GLES20.GlTextureWrapT, GLES20.GlClampToEdge);
		GLES20.GlBindTexture(GLES20.GlTexture2d, savedTexture[0]);

		var savedFramebuffer = new int[1];
		GLES20.GlGetIntegerv(GLES20.GlFramebufferBinding, savedFramebuffer, 0);
		GLES20.GlGenFramebuffers(1, names, 0);
		_framebuffer = names[0];
		GLES20.GlBindFramebuffer(GLES20.GlFramebuffer, _framebuffer);
		GLES20.GlFramebufferTexture2D(GLES20.GlFramebuffer, GLES20.GlColorAttachment0, GLES20.GlTexture2d, _texture, 0);
		var complete = GLES20.GlCheckFramebufferStatus(GLES20.GlFramebuffer) == GLES20.GlFramebufferComplete;
		GLES20.GlBindFramebuffer(GLES20.GlFramebuffer, savedFramebuffer[0]);
		if (!complete)
		{
			Release();
			return false;
		}

		// Impeller adopts the texture: releasing the image deletes it.
		var descriptor = new ImpellerTextureDescriptor
		{
			pixel_format = ImpellerPixelFormat.RGBA8888,
			size = new ImpellerISize { width = width, height = height },
			mip_count = 1,
		};
		var adopted = ImpellerApi.ImpellerTextureCreateWithOpenGLTextureHandleNew(ImpellerGraphics.Context, &descriptor, (ulong)_texture);
		if (adopted.IsNull)
		{
			Release();
			return false;
		}
		Image = RenderImage.FromTexture(adopted, width, height, takeOwnership: true);
		_width = width;
		_height = height;
		return true;
	}

	static bool EnsureProgram()
	{
		if (s_program != 0)
			return true;
		var vertex = Compile(GLES20.GlVertexShader, VertexShader);
		var fragment = Compile(GLES20.GlFragmentShader, FragmentShader);
		if (vertex == 0 || fragment == 0)
			return false;
		var program = GLES20.GlCreateProgram();
		GLES20.GlAttachShader(program, vertex);
		GLES20.GlAttachShader(program, fragment);
		GLES20.GlLinkProgram(program);
		GLES20.GlDeleteShader(vertex);
		GLES20.GlDeleteShader(fragment);
		var linked = new int[1];
		GLES20.GlGetProgramiv(program, GLES20.GlLinkStatus, linked, 0);
		if (linked[0] == 0)
		{
			Console.Error.WriteLine($"[maui-impeller] The video copy program didn't link: {GLES20.GlGetProgramInfoLog(program)}");
			GLES20.GlDeleteProgram(program);
			return false;
		}
		s_position = GLES20.GlGetAttribLocation(program, "aPos");
		s_sampler = GLES20.GlGetUniformLocation(program, "uTex");

		var buffers = new int[1];
		GLES20.GlGenBuffers(1, buffers, 0);
		s_quad = buffers[0];
		var saved = new int[1];
		GLES20.GlGetIntegerv(GLES20.GlArrayBufferBinding, saved, 0);
		GLES20.GlBindBuffer(GLES20.GlArrayBuffer, s_quad);
		float[] quad = [-1, -1, 1, -1, -1, 1, 1, 1];
		using (var data = Java.Nio.ByteBuffer.AllocateDirect(quad.Length * 4).Order(Java.Nio.ByteOrder.NativeOrder()!)!)
		{
			data.AsFloatBuffer()!.Put(quad);
			GLES20.GlBufferData(GLES20.GlArrayBuffer, quad.Length * 4, data, GLES20.GlStaticDraw);
		}
		GLES20.GlBindBuffer(GLES20.GlArrayBuffer, saved[0]);
		s_program = program;
		return true;
	}

	static int Compile(int type, string source)
	{
		var shader = GLES20.GlCreateShader(type);
		GLES20.GlShaderSource(shader, source);
		GLES20.GlCompileShader(shader);
		var compiled = new int[1];
		GLES20.GlGetShaderiv(shader, GLES20.GlCompileStatus, compiled, 0);
		if (compiled[0] != 0)
			return shader;
		Console.Error.WriteLine($"[maui-impeller] A video copy shader didn't compile: {GLES20.GlGetShaderInfoLog(shader)}");
		GLES20.GlDeleteShader(shader);
		return 0;
	}

	void Release()
	{
		if (_framebuffer != 0)
			GLES20.GlDeleteFramebuffers(1, [_framebuffer], 0);
		if (Image is not null)
			Image.Dispose();
		else if (_texture != 0)
			GLES20.GlDeleteTextures(1, [_texture], 0);
		Image = null;
		_framebuffer = 0;
		_texture = 0;
		_width = _height = 0;
	}

	public void Dispose() => Release();
}
