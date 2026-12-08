using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Skia.Linux;

/// <summary>
/// OpenGL entry points for Skia's GL interface, for the context GTK made current (a GtkGLArea's). GTK 4 uses EGL on
/// Wayland and, by default, on X11 too; older setups use GLX. Whichever is current resolves the functions.
/// </summary>
static unsafe class LinuxGl
{
	const int GL_FRAMEBUFFER_BINDING = 0x8CA6;

	static readonly nint Egl = Load("libEGL.so.1", "libEGL.so");
	static readonly nint Glx = Load("libGLX.so.0", "libGL.so.1");
	static readonly nint Gl = Load("libGL.so.1", "libOpenGL.so.0");
	static readonly nint Gles = Load("libGLESv2.so.2", "libGLESv2.so");

	static readonly delegate* unmanaged<byte*, nint> EglGetProcAddress = (delegate* unmanaged<byte*, nint>)Export(Egl, "eglGetProcAddress");
	static readonly delegate* unmanaged<nint> EglGetCurrentContext = (delegate* unmanaged<nint>)Export(Egl, "eglGetCurrentContext");
	static readonly delegate* unmanaged<byte*, nint> GlxGetProcAddress = (delegate* unmanaged<byte*, nint>)Export(Glx, "glXGetProcAddressARB");

	static nint Load(params string[] names)
	{
		var handle = names.Select(n => NativeLibrary.TryLoad(n, out var h) ? h : 0).FirstOrDefault(h => h != 0);
		return handle;
	}

	static nint Export(nint library, string name) => library != 0 && NativeLibrary.TryGetExport(library, name, out var address) ? address : 0;

	/// <summary>Whether the current context is an EGL one (else GLX).</summary>
	static bool IsEgl => EglGetCurrentContext != null && EglGetCurrentContext() != 0;

	/// <summary>Resolves a GL function for the current context.</summary>
	public static nint GetProcAddress(string name)
	{
		var bytes = System.Text.Encoding.ASCII.GetBytes(name + "\0");
		nint address = 0;
		fixed (byte* p = bytes)
		{
			if (IsEgl && EglGetProcAddress != null)
				address = EglGetProcAddress(p);
			else if (GlxGetProcAddress != null)
				address = GlxGetProcAddress(p);
		}
		// Core functions aren't always returned by the loaders (EGL before 1.5): the libraries export them.
		if (address == 0)
			address = Export(IsEgl ? Gles : Gl, name);
		if (address == 0)
			address = Export(IsEgl ? Gl : Gles, name);
		return address;
	}

	/// <summary>"OpenGL ES 3.2 Mesa 24.0 (llvmpipe ...)": the current context's version and renderer, for the log.</summary>
	public static string Describe()
	{
		var getString = (delegate* unmanaged<int, byte*>)GetProcAddress("glGetString");
		if (getString == null)
			return "unknown";
		var version = Marshal.PtrToStringUTF8((nint)getString(0x1F02)) ?? "";
		var renderer = Marshal.PtrToStringUTF8((nint)getString(0x1F01)) ?? "";
		return $"{version} ({renderer}, {(IsEgl ? "EGL" : "GLX")})";
	}

	static delegate* unmanaged<int, int*, void> _getIntegerv;

	/// <summary>The framebuffer GTK bound for the GLArea to draw into.</summary>
	public static int CurrentFramebuffer()
	{
		if (_getIntegerv == null)
			_getIntegerv = (delegate* unmanaged<int, int*, void>)GetProcAddress("glGetIntegerv");
		if (_getIntegerv == null)
			return 0;
		int value = 0;
		_getIntegerv(GL_FRAMEBUFFER_BINDING, &value);
		return value;
	}
}
