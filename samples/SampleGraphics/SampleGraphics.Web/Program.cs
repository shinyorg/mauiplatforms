using System;
using System.Threading.Tasks;
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Web;
using Shiny;

using SampleGallery;

namespace SampleGraphics.Web;

public class SampleApp : WebMgApplication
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
			.UseMauiAppMgWeb(_ => new App())
			.UseWebEssentials()
			.ConfigureSampleGraphics()
			// The Shiny Controls tab's browser pieces: window file drop and the Office editors' File menu.
			.UseShinyControlsMgWeb();
		return builder.Build();
	}

	// ?maui-mg-page=Title and ?maui-mg-tour=1 (see MgVerification).
	protected override void OnStarted()
	{
		base.OnStarted();
		MgVerification.Run(this, static () => { });
		// ?maui-gallery-page, ?maui-gallery-tour and ?maui-gallery-essentials, as on every web head (see GalleryTour).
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
