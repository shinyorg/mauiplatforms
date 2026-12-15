using System.Runtime.InteropServices.JavaScript;

namespace Shiny.Maui.Controls.Office.Skia.Browser.Interop;

/// <summary>Imports this library's scripts (static web assets under _content/Shiny.Maui.Controls.Office.Skia/), relative to the page.</summary>
static class WebModules
{
	const string ContentPath = "./_content/Shiny.Maui.Controls.Office.Skia/";

	public static Task ImportAsync(string module, string file)
	{
		var baseUri = JSHost.GlobalThis.GetPropertyAsJSObject("document")?.GetPropertyAsString("baseURI") ?? "/";
		return JSHost.ImportAsync(module, new Uri(new Uri(baseUri), ContentPath + file + WebModuleVersion.Query).ToString());
	}
}
