using System;
using System.Threading.Tasks;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web;
using SampleGallery;

namespace SampleWeb;

public class SampleWebApp : WebMauiApplication
{
	protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

	// ?maui-gallery-page=Title, ?maui-gallery-tour=1 and ?maui-gallery-essentials=1 (see GalleryTour).
	protected override void OnStarted()
	{
		base.OnStarted();
		GalleryTour.StartFromQuery(System.Runtime.InteropServices.JavaScript.JSHost.GlobalThis.GetPropertyAsJSObject("location")?.GetPropertyAsString("search"));
	}
}

public static class Program
{
	public static async Task Main()
	{
		try
		{
			await new SampleWebApp().RunAsync();
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine(ex);
		}
	}
}
