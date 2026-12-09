using System;
using System.Threading.Tasks;
using Microsoft.Maui.Essentials.Impeller.Web;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Impeller.Web;

namespace SampleImpeller.Web;

public class SampleApp : WebImpellerApplication
{
	protected override MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiAppImpellerWeb(_ => new App())
			.UseImpellerWebEssentials()
			.ConfigureSampleImpeller();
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
