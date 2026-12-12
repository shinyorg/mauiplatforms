using System;
using System.Threading.Tasks;
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Web;
using Shiny;

using SampleGallery;

namespace SampleSkia.Web;

public class SampleApp : WebSkiaApplication
{
	protected override MauiApp CreateMauiApp()
	{
		// The Essentials page's web authentication demo and the tour's ?maui-gallery-auth= hook (GalleryAuth).
		GalleryAuth.Browser = new(
			static () => WebAuthenticatorWeb.CallbackUrl,
			static redirect => WebAuthenticatorWeb.Mode = redirect ? WebAuthenticatorMode.Redirect : WebAuthenticatorMode.Auto,
			static () => WebAuthenticatorWeb.TryGetRedirectResult(out var result) ? result : null);
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppSkiaWeb(_ => new App())
			.UseWebEssentials()
			.ConfigureSampleSkia()
			// The Shiny Controls tab's browser pieces: window file drop and the Office editors' File menu.
			.UseShinyControlsSkiaWeb();
		return builder.Build();
	}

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
			await new SampleApp().RunAsync();
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine(ex);
		}
	}
}
