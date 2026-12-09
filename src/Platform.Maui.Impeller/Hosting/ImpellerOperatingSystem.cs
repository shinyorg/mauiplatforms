namespace System;

/// <summary>
/// <c>OperatingSystem.IsImpeller()</c>, alongside <c>OperatingSystem.IsMacOS()</c>, <c>IsBrowser()</c> and the rest.
/// It's in the System namespace so it shows up wherever <see cref="OperatingSystem"/> does.
/// </summary>
public static class ImpellerOperatingSystemExtensions
{
	extension(OperatingSystem)
	{
		/// <summary>
		/// True once the app is set up for the Impeller-drawn MAUI backend (any host's <c>UseMauiAppImpeller...</c>), so the
		/// UI is drawn by Impeller rather than made of native controls. The platform checks still say which OS it runs on:
		/// <c>OperatingSystem.IsImpeller() &amp;&amp; OperatingSystem.IsBrowser()</c> is the Impeller web host.
		/// A library that references Platform.Maui.Impeller but runs in an app on another backend gets false.
		/// </summary>
		public static bool IsImpeller() => ImpellerRuntime.IsActive;
	}
}

static class ImpellerRuntime
{
	/// <summary>Set by <c>ConfigureImpellerBackend</c>, which every Impeller host's <c>UseMauiAppImpeller...</c> calls.</summary>
	internal static bool IsActive { get; set; }
}
