global using BackendPopupManager = SampleGallery.Pages.ShinyShellDemo.SkiaPopupManager;
global using BackendHotReload = Microsoft.Maui.Platform.Skia.SkiaHotReload;
namespace SampleGallery;

/// <summary>
/// What differs between the backends in the shared gallery (samples/SampleGallery): its names and the sentences that
/// describe how the backend draws. The Skia-drawn backend (Platform.Maui.Skia).
/// </summary>
static class Backend
{
	public const string Name = "Skia";
	public const string Prefix = "Skia";
	public const string Product = "MAUI Skia";
	public const string GalleryTitle = "MAUI Skia Gallery";
	public const string EnvironmentPrefix = "SKIA";
	public const string Package = "Platform.Maui.Skia";
	/// <summary>The backend package's version and commit, as built (shown in the menu's header).</summary>
	public static string Version => Microsoft.Maui.Platform.Skia.PackageInfo.Commit.Length == 0
		? Microsoft.Maui.Platform.Skia.PackageInfo.Version
		: $"{Microsoft.Maui.Platform.Skia.PackageInfo.Version} ({Microsoft.Maui.Platform.Skia.PackageInfo.Commit})";
	public const string UnhandledExceptionEvent = "SkiaDiagnostics.UnhandledException";
	public const string Headline = "A .NET MAUI app, drawn entirely by Skia.";
	public const string Intro = "Every control in this gallery is a MAUI view drawn by Skia into one GPU surface: WebGPU in the browser, Metal on the Mac. Same pages, same layout engine, same C#, the same pixels on every platform. The pages are ported from the maui-labs Linux GTK4 sample.";
	public const string MapsSummary = "MAUI's own Map control, drawn by Skia from OpenStreetMap tiles; no API key. Right click (or long press) drops a pin.";
	public const string MediaOptionsSummary = "Each of these maps straight onto the host's player.";
}
