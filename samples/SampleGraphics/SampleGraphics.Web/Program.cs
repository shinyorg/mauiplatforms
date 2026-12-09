using System;
using System.Threading.Tasks;
using Microsoft.Maui.Essentials.MauiGraphics.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.MauiGraphics.Web;
using Shiny;

namespace SampleGraphics.Web;

public class SampleApp : WebMgApplication
{
	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppMgWeb(_ => new App())
			.UseMgWebEssentials()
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
