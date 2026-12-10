using System;
using System.Threading.Tasks;
using Microsoft.Maui.Essentials.Impeller.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Web;
using Shiny;

namespace SampleImpeller.Web;

public class SampleApp : WebImpellerApplication
{
	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppImpellerWeb(_ => new App())
			.UseImpellerWebEssentials()
			.ConfigureSampleImpeller()
			// The Shiny Controls tab's browser piece: window file drop.
			.UseShinyControlsImpellerWeb();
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
