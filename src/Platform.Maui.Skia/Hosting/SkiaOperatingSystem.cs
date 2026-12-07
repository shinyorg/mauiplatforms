namespace System;

/// <summary>
/// <c>OperatingSystem.IsSkia()</c>, alongside <c>OperatingSystem.IsMacOS()</c>, <c>IsBrowser()</c> and the rest.
/// It's in the System namespace so it shows up wherever <see cref="OperatingSystem"/> does.
/// </summary>
public static class SkiaOperatingSystemExtensions
{
	extension(OperatingSystem)
	{
		/// <summary>
		/// True once the app is set up for the Skia-drawn MAUI backend (any host's <c>UseMauiAppSkia...</c>), so the
		/// UI is drawn by Skia rather than made of native controls. The platform checks still say which OS it runs on:
		/// <c>OperatingSystem.IsSkia() &amp;&amp; OperatingSystem.IsBrowser()</c> is the Skia web host.
		/// A library that references Platform.Maui.Skia but runs in an app on another backend gets false.
		/// </summary>
		public static bool IsSkia() => SkiaRuntime.IsActive;
	}
}

static class SkiaRuntime
{
	/// <summary>Set by <c>ConfigureSkiaBackend</c>, which every Skia host's <c>UseMauiAppSkia...</c> calls.</summary>
	internal static bool IsActive { get; set; }
}
