global using BackendPopupManager = SampleGallery.Pages.ShinyShellDemo.WebPopupManager;
global using BackendHotReload = Microsoft.Maui.Platform.Web.WebHotReload;
namespace SampleGallery;

/// <summary>
/// What differs between the backends in the shared gallery (samples/SampleGallery): its names and the sentences that
/// describe how the backend draws. The DOM backend (Platform.Maui.Web): MAUI views as real HTML elements.
/// </summary>
static class Backend
{
	public const string Name = "web";
	public const string Prefix = "Web";
	public const string Product = "MAUI Web";
	public const string GalleryTitle = "MAUI Web Gallery";
	public const string EnvironmentPrefix = "WEB";
	public const string Package = "Platform.Maui.Web";
	/// <summary>The backend package's version and commit, as built (shown in the menu's header).</summary>
	public static string Version => Microsoft.Maui.Platform.Web.PackageInfo.Commit.Length == 0
		? Microsoft.Maui.Platform.Web.PackageInfo.Version
		: $"{Microsoft.Maui.Platform.Web.PackageInfo.Version} ({Microsoft.Maui.Platform.Web.PackageInfo.Commit})";
	public const string UnhandledExceptionEvent = "WebMauiApplication.UnhandledException";
	public const string Headline = "A .NET MAUI app, running as a web page.";
	public const string Intro = "Every control in this gallery is a MAUI view rendered to real DOM elements from WebAssembly. Same handlers, same layout engine, same C#. No Blazor, no canvas. The pages are ported from the maui-labs Linux GTK4 sample.";
	public const string MapsSummary = "MAUI's own Map control, drawn by Leaflet with OpenStreetMap tiles; no API key. Right click (or long press) drops a pin.";
	public const string MediaOptionsSummary = "Each of these maps straight onto the video element.";
}
