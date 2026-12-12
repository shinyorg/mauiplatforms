using System;
using System.Threading.Tasks;
using Microsoft.Maui.Essentials.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Web;
using Shiny;

using SampleGallery;

namespace SampleImpeller.Web;

public class SampleApp : WebImpellerApplication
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
			.UseMauiAppImpellerWeb(_ => new App())
			.UseWebEssentials()
			.ConfigureSampleImpeller()
			// The Shiny Controls tab's browser piece: window file drop.
			.UseShinyControlsImpellerWeb();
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
			// ?maui-impeller-page=Page title (IMPELLER_PAGE): opens that gallery page, as on the native heads.
			if (Environment.GetEnvironmentVariable("IMPELLER_PAGE") is { Length: > 0 } page)
			{
				await Task.Delay(TimeSpan.FromSeconds(1));
				MainShell.Current?.Navigate(page);
			}
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine(ex);
		}
	}
}
