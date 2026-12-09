namespace Microsoft.Maui.Platform.Impeller.Interop;

/// <summary>Where the native Impeller library is loaded from.</summary>
public static class ImpellerLibrary
{
	/// <summary>
	/// The library name for P/Invoke: libimpeller.dylib / libimpeller.so / impeller.dll next to the app, and on iOS the
	/// binary of the impeller.framework the host bundles (the runtime doesn't look inside frameworks by name), and in the
	/// browser the static archive linked into dotnet.native.wasm.
	/// </summary>
#if IOS
	public const string Name = "@rpath/impeller.framework/impeller";
#elif BROWSER
	// libimpeller.a, statically linked into dotnet.native.wasm: the module name is the archive's.
	public const string Name = "libimpeller";
#else
	public const string Name = "impeller";
#endif

	/// <summary>The native build's IMPELLER_VERSION.</summary>
	public static uint NativeVersion => ImpellerApi.ImpellerGetVersion();

	/// <summary>True when the loaded library is the build this binding was generated from (contexts fail otherwise).</summary>
	public static bool IsCompatible => NativeVersion == ImpellerApi.Version;

	/// <summary>"variant.major.minor.patch" of an IMPELLER_VERSION value.</summary>
	public static string FormatVersion(uint version)
		=> $"{version >> 29}.{(version >> 22) & 0x7F}.{(version >> 12) & 0x3FF}.{version & 0xFFF}";
}
