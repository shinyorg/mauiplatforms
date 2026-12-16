global using BackendPopupManager = SampleGallery.Pages.ShinyShellDemo.ImpellerPopupManager;
global using BackendHotReload = Microsoft.Maui.Platform.Impeller.ImpellerHotReload;
namespace SampleGallery;

/// <summary>
/// What differs between the backends in the shared gallery (samples/SampleGallery): its names and the sentences that
/// describe how the backend draws. The Impeller-drawn backend (Platform.Maui.Impeller).
/// </summary>
static class Backend
{
	public const string Name = "Impeller";
	public const string Prefix = "Impeller";
	public const string Product = "MAUI Impeller";
	public const string GalleryTitle = "MAUI Impeller Gallery";
	public const string EnvironmentPrefix = "IMPELLER";
	public const string Package = "Platform.Maui.Impeller";
	/// <summary>The backend package's version and commit, as built (shown in the menu's header).</summary>
	public static string Version => Microsoft.Maui.Platform.Impeller.PackageInfo.Commit.Length == 0
		? Microsoft.Maui.Platform.Impeller.PackageInfo.Version
		: $"{Microsoft.Maui.Platform.Impeller.PackageInfo.Version} ({Microsoft.Maui.Platform.Impeller.PackageInfo.Commit})";
	public const string UnhandledExceptionEvent = "ImpellerDiagnostics.UnhandledException";
	public const string Headline = "A .NET MAUI app, drawn entirely by Impeller.";
	public const string Intro = "Every control in this gallery is a MAUI view drawn by Impeller into one GPU surface: WebGL2 in the browser, Metal on Apple devices, OpenGL ES on Android and Linux. Same pages, same layout engine, same C#, the same pixels on every platform. The pages are ported from the maui-labs Linux GTK4 sample.";
	public const string MapsSummary = "MAUI's own Map control, drawn by Impeller from OpenStreetMap tiles; no API key, no SkiaSharp. Drag or pinch to move and zoom; right click (or long press) drops a pin.";
	public const string MediaOptionsSummary = "Each of these maps straight onto the host's player.";
}
