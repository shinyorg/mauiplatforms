using System;
using System.Threading.Tasks;
using Microsoft.Maui.Essentials.Skia.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Skia.Web;
using Shiny;

namespace SampleSkia.Web;

public class SampleApp : WebSkiaApplication
{
	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppSkiaWeb(_ => new App())
			.UseSkiaWebEssentials()
			.ConfigureSampleSkia()
			// The Shiny Controls tab's browser pieces: window file drop and the Office editors' File menu.
			.UseShinyControlsSkiaWeb();
		return builder.Build();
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
