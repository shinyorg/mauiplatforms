using System.Runtime.InteropServices;
using Android.Opengl;
using Microsoft.Maui.Platform.Impeller.Interop;
using static Microsoft.Maui.Platform.Impeller.Interop.ImpellerApi;

namespace Microsoft.Maui.Platform.Impeller.Android;

/// <summary>
/// The process's OpenGL ES context and the Impeller context on it, shared by every window: one EGL context (ES 3, ES 2
/// as a fallback) that each window's EGL window surface is made current with while it draws, and a 1×1 pbuffer that
/// keeps it current when no window surface exists (snapshots). The EGL side (display, config, context, pbuffer, the
/// GLES library) is made on a background thread from the activity's start (<see cref="Prepare"/>) while MAUI builds.
/// Impeller's context is made there too, when the native library can hand it to another thread
/// (ImpellerContextGLESAdoptCurrentThread): making it compiles every shader pipeline (200 to 400 ms on an emulator),
/// which then overlaps MAUI's startup instead of delaying the first frame. The UI thread adopts it the first time
/// something needs GL (<see cref="EnsureContext"/>: the first window surface, a snapshot); with an older library
/// Impeller's context is made there instead, since its GLES reactor runs GL work only on the thread that owns it.
/// Everything after that runs on the UI thread, where MAUI and the scene live.
/// </summary>
internal static unsafe partial class AndroidGl
{
	/// <summary>What the background thread made: EGL objects, not current on any thread.</summary>
	sealed record EglSetup(EGLDisplay Display, EGLConfig Config, EGLContext Context, EGLSurface Pbuffer, bool IsEs3, nint Gles)
	{
		/// <summary>Impeller's context, made on the background thread (null when the library can't hand it over).</summary>
		public ImpellerContext Impeller { get; set; }
	}

	static Thread? s_preparing;
	static EglSetup? s_prepared;
	static System.Runtime.ExceptionServices.ExceptionDispatchInfo? s_prepareError;

	static EGLSurface? s_pbuffer;
	static ImpellerContext s_impeller;
	static nint s_gles;

	public static EGLDisplay? Display { get; private set; }

	public static EGLConfig? Config { get; private set; }

	public static EGLContext? Context { get; private set; }

	/// <summary>Whether the context is ES 3 (it has vertex array objects).</summary>
	public static bool IsEs3 { get; private set; }

	/// <summary>
	/// Starts making the EGL context on a background thread (once), so it's ready by the time the first window surface
	/// needs it. UI thread only, like <see cref="EnsureContext"/>.
	/// </summary>
	public static void Prepare()
	{
		if (Context is not null || s_preparing is not null)
			return;
		var thread = new Thread(PrepareOnWorker) { IsBackground = true, Name = "maui-impeller-egl" };
		s_preparing = thread;
		thread.Start();
	}

	static void PrepareOnWorker()
	{
		try
		{
			var setup = CreateEgl(releaseFromThread: false);
			if (CanAdoptContext())
			{
				// Compiles Impeller's pipelines here, while MAUI builds on the UI thread.
				s_gles = setup.Gles;
				setup.Impeller = ImpellerContextCreateOpenGLESNew(ImpellerApi.Version, (nint)(delegate* unmanaged<byte*, void*, nint>)&GetProcAddress, 0);
			}
			// Released: the UI thread makes the context current (it's current on one thread at a time).
			EGL14.EglMakeCurrent(setup.Display, EGL14.EglNoSurface, EGL14.EglNoSurface, EGL14.EglNoContext);
			EGL14.EglReleaseThread();
			s_prepared = setup;
		}
		catch (Exception ex)
		{
			s_prepareError = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex);
		}
	}

	/// <summary>
	/// Makes the EGL context and Impeller's GLES context on it, once; current on the pbuffer afterwards. Waits for
	/// <see cref="Prepare"/>'s thread when one runs (or makes the EGL side here when none was started).
	/// </summary>
	public static void EnsureContext()
	{
		if (Context is not null)
			return;
		var setup = JoinPrepared() ?? CreateEgl(releaseFromThread: false);
		// Current here before Impeller is made: its proc table reads the GL version and extensions, and its reactor
		// belongs to this thread from now on (ReactorWorkerGLES compares thread ids).
		if (!EGL14.EglMakeCurrent(setup.Display, setup.Pbuffer, setup.Pbuffer, setup.Context))
			throw new PlatformNotSupportedException("OpenGL ES could not make its context current.");

		IsEs3 = setup.IsEs3;
		s_gles = setup.Gles;
		var impeller = setup.Impeller;
		if (!impeller.IsNull && !ImpellerContextGLESAdoptCurrentThread(impeller))
		{
			ImpellerContextRelease(impeller);
			impeller = default;
		}
		if (impeller.IsNull)
			impeller = ImpellerContextCreateOpenGLESNew(ImpellerApi.Version, (nint)(delegate* unmanaged<byte*, void*, nint>)&GetProcAddress, 0);
		if (impeller.IsNull)
			throw new PlatformNotSupportedException("Impeller couldn't create an OpenGL ES context.");

		Display = setup.Display;
		Config = setup.Config;
		Context = setup.Context;
		s_pbuffer = setup.Pbuffer;
		s_impeller = impeller;
		ImpellerGraphics.SetContext(impeller);
	}

	/// <summary>The background thread's EGL objects once it's done (its failure rethrown here), or null when none ran.</summary>
	static EglSetup? JoinPrepared()
	{
		if (s_preparing is not { } thread)
			return null;
		thread.Join();
		s_preparing = null;
		s_prepareError?.Throw();
		var setup = s_prepared;
		s_prepared = null;
		return setup;
	}

	/// <summary>
	/// The EGL display, config, context and pbuffer, and the GLES library and libimpeller loaded. The context is made
	/// current once (drivers finish setting it up then); with <paramref name="releaseFromThread"/> it's released again so
	/// the UI thread can take it (a context is current on one thread at a time).
	/// </summary>
	static EglSetup CreateEgl(bool releaseFromThread)
	{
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
		var config = configs[0]!;

		var context = EGL14.EglCreateContext(display, config, EGL14.EglNoContext, [EGL14.EglContextClientVersion, 3, EGL14.EglNone], 0);
		var isEs3 = context is not null && context != EGL14.EglNoContext;
		if (!isEs3)
			context = EGL14.EglCreateContext(display, config, EGL14.EglNoContext, [EGL14.EglContextClientVersion, 2, EGL14.EglNone], 0);
		if (context is null || context == EGL14.EglNoContext)
			throw new PlatformNotSupportedException("OpenGL ES could not create a context.");

		var pbuffer = EGL14.EglCreatePbufferSurface(display, config, [EGL14.EglWidth, 1, EGL14.EglHeight, 1, EGL14.EglNone], 0);
		if (pbuffer is null || !EGL14.EglMakeCurrent(display, pbuffer, pbuffer, context))
			throw new PlatformNotSupportedException("OpenGL ES could not make its context current.");
		if (releaseFromThread)
		{
			EGL14.EglMakeCurrent(display, EGL14.EglNoSurface, EGL14.EglNoSurface, EGL14.EglNoContext);
			EGL14.EglReleaseThread();
		}

		ImpellerGraphics.EnsureCompatibleLibrary();
		var gles = NativeLibrary.TryLoad(isEs3 ? "libGLESv3.so" : "libGLESv2.so", out var library) ? library : NativeLibrary.Load("libGLESv2.so");
		return new EglSetup(display, config, context, pbuffer, isEs3, gles);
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

	/// <summary>
	/// Whether the native library can hand a GLES context to another thread (ImpellerContextGLESAdoptCurrentThread, in
	/// impeller-natives' patch 0003): looked up before it's called, so an older library keeps the old path.
	/// </summary>
	static bool CanAdoptContext()
		=> NativeLibrary.TryLoad("libimpeller.so", out var library) && NativeLibrary.TryGetExport(library, "ImpellerContextGLESAdoptCurrentThread", out _);

	/// <summary>Makes the calling thread the one the GLES context does its GL work on (see <see cref="CanAdoptContext"/>).</summary>
	static bool ImpellerContextGLESAdoptCurrentThread(ImpellerContext context) => ImpellerContextGLESAdoptCurrentThread_Native(context.Handle) != 0;

	[LibraryImport(ImpellerLibrary.Name, EntryPoint = "ImpellerContextGLESAdoptCurrentThread")]
	private static partial byte ImpellerContextGLESAdoptCurrentThread_Native(nint context);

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
