using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Web;

/// <summary>
/// Builds the app's service provider, first pointing Essentials registrations that hold .NET MAUI's platform-neutral
/// implementation at the browser one. An app captures that implementation when it reads a facade before the app is
/// built (<c>builder.Services.AddSingleton(Preferences.Default)</c>): on the native platforms it's the real one, but
/// on plain net11.0 every member throws <c>NotImplementedInReferenceAssemblyException</c>.
/// </summary>
internal sealed class WebEssentialsServiceProviderFactory : IServiceProviderFactory<IServiceCollection>
{
	static readonly System.Reflection.Assembly MauiEssentials = typeof(Preferences).Assembly;

	readonly DefaultServiceProviderFactory _inner = new();

	public IServiceCollection CreateBuilder(IServiceCollection services)
	{
		// The browser implementation registered for each Essentials interface by UseWebEssentials.
		var web = services
			.Where(d => d.Lifetime == ServiceLifetime.Singleton && IsEssentialsInterface(d.ServiceType) && IsWebImplementation(d))
			.GroupBy(d => d.ServiceType)
			.ToDictionary(g => g.Key, g => g.First());

		for (var i = 0; i < services.Count; i++)
		{
			var descriptor = services[i];
			if (descriptor.ImplementationInstance is { } instance
				&& instance.GetType().Assembly == MauiEssentials
				&& web.TryGetValue(descriptor.ServiceType, out var replacement))
			{
				services[i] = replacement;
			}
		}

		return _inner.CreateBuilder(services);
	}

	public IServiceProvider CreateServiceProvider(IServiceCollection containerBuilder) => _inner.CreateServiceProvider(containerBuilder);

	static bool IsEssentialsInterface(Type type) => type.IsInterface && type.Assembly == MauiEssentials;

	static bool IsWebImplementation(ServiceDescriptor descriptor)
	{
		var type = descriptor.ImplementationType ?? descriptor.ImplementationInstance?.GetType();
		return type is not null && type.Assembly != MauiEssentials;
	}
}
