global using BackendPopupManager = SampleGallery.Pages.ShinyShellDemo.MgPopupManager;
global using BackendHotReload = Microsoft.Maui.Platform.MauiGraphics.MgHotReload;
namespace SampleGallery;

/// <summary>
/// What differs between the backends in the shared gallery (samples/SampleGallery): its names and the sentences that
/// describe how the backend draws. The Microsoft.Maui.Graphics-drawn backend (Platform.Maui.Graphics).
/// </summary>
static class Backend
{
	public const string Name = "Maui.Graphics";
	public const string Prefix = "Mg";
	public const string Product = "MAUI Graphics";
	public const string GalleryTitle = "MAUI Graphics Gallery";
	public const string EnvironmentPrefix = "MG";
	public const string Package = "Platform.Maui.Graphics";
	/// <summary>The backend package's version and commit, as built (shown in the menu's header).</summary>
	public static string Version => Microsoft.Maui.Platform.MauiGraphics.PackageInfo.Commit.Length == 0
		? Microsoft.Maui.Platform.MauiGraphics.PackageInfo.Version
		: $"{Microsoft.Maui.Platform.MauiGraphics.PackageInfo.Version} ({Microsoft.Maui.Platform.MauiGraphics.PackageInfo.Commit})";
	public const string UnhandledExceptionEvent = "MgDiagnostics.UnhandledException";
	public const string Headline = "A .NET MAUI app, drawn entirely by Microsoft.Maui.Graphics.";
	public const string Intro = "Every control in this gallery is a MAUI view drawn by Microsoft.Maui.Graphics on the platform's own 2D API: Canvas 2D in the browser, CoreGraphics on Apple, Android's canvas, Cairo on Linux and GDI+ on Windows. Same pages, same layout engine, same C# as the Skia backend. The pages are ported from the maui-labs Linux GTK4 sample.";
	public const string MapsSummary = "MAUI's own Map control, drawn by Microsoft.Maui.Graphics from OpenStreetMap tiles; no API key. Right click (or long press) drops a pin.";
	public const string MediaOptionsSummary = "Each of these maps straight onto the host's player.";
}
