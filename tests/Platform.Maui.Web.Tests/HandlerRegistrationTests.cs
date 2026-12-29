using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.Web.Hosting;

namespace Microsoft.Maui.Platform.Web.Tests;

// Building a MAUI app writes to its shared static mappers, so the registration tests never run in parallel.
[Collection("MAUI app")]
public class HandlerRegistrationTests
{
	sealed class TestApp : Application;

	/// <summary>
	/// Controls registers its own handlers per concrete type, and in a build without a platform of its own (net11.0-browser) those are stubs
	/// that throw NotImplementedException. Every registration must resolve to a web handler.
	/// </summary>
	[Fact]
	public void EveryRegisteredControlResolvesToAWebHandler()
	{
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiAppWeb(static _ => new TestApp());
		using var app = builder.Build();
		var factory = app.Services.GetRequiredService<IMauiHandlersFactory>();

		// The backend registers its handlers with factories, which name no handler type: resolve each one and look at
		// what it built (a type MAUI's own registration names is a throwing stub in this build).
		var webAssembly = typeof(Microsoft.Maui.Platform.Web.Handlers.LayoutHandler).Assembly;
		var stubs = factory.GetCollection()
			.Select(d => d.ServiceType)
			.Where(type => typeof(IElement).IsAssignableFrom(type))
			.Distinct()
			.Select(type => (Type: type, Handler: Resolve(factory, type)))
			.Where(r => r.Handler is null || r.Handler.Assembly != webAssembly)
			.Select(r => $"{r.Type.FullName} -> {r.Handler?.FullName ?? "(nothing)"}")
			.OrderBy(s => s)
			.ToList();

		Assert.True(stubs.Count == 0, "Not handled by the web backend:\n" + string.Join("\n", stubs));
	}

	static Type? Resolve(IMauiHandlersFactory factory, Type type)
	{
		try
		{
			return factory.GetHandler(type)?.GetType();
		}
		catch (Exception)
		{
			return null;
		}
	}
}
