namespace System;

/// <summary>
/// <c>OperatingSystem.IsMg()</c>, alongside <c>OperatingSystem.IsMacOS()</c>, <c>IsBrowser()</c> and the rest.
/// It's in the System namespace so it shows up wherever <see cref="OperatingSystem"/> does.
/// </summary>
public static class MgOperatingSystemExtensions
{
	extension(OperatingSystem)
	{
		/// <summary>
		/// True once the app is set up for the Mg-drawn MAUI backend (any host's <c>UseMauiAppMg...</c>), so the
		/// UI is drawn by Mg rather than made of native controls. The platform checks still say which OS it runs on:
		/// <c>OperatingSystem.IsMg() &amp;&amp; OperatingSystem.IsBrowser()</c> is the Mg web host.
		/// A library that references Platform.Maui.Graphics but runs in an app on another backend gets false.
		/// </summary>
		public static bool IsMg() => MgRuntime.IsActive;
	}
}

static class MgRuntime
{
	/// <summary>Set by <c>ConfigureMgBackend</c>, which every Mg host's <c>UseMauiAppMg...</c> calls.</summary>
	internal static bool IsActive { get; set; }
}
