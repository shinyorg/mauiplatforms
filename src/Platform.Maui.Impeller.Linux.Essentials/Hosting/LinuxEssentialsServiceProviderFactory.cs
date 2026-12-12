using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Authentication;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Impeller.Linux.Hosting;

/// <summary>
/// Builds the app's service provider, first pointing Essentials registrations that hold .NET MAUI's platform-neutral
/// implementation at the Linux one. An app captures that implementation when it reads a facade before the app is
/// built (<c>builder.Services.AddSingleton(Preferences.Default)</c>): on the native platforms it's the real one, but
/// on plain net11.0 every member throws <c>NotImplementedInReferenceAssemblyException</c>.
/// </summary>
/// <remarks>
/// The DOM backend's version found those registrations by reflection (an instance whose type lives in the
/// Microsoft.Maui.Essentials assembly). Here, without reflection, a registered instance is recognised as the neutral
/// implementation when it is the very object the facade hands out before the app is built (the facades cache it, and
/// MAUI only points them at the DI services after the container exists), and the facade is read only when such an
/// instance is registered. What is lost: <see cref="IAppInfo"/> is not rebound, because this library does not register
/// it (the Impeller Linux host does); and a neutral instance created some other way than through the facade (not possible
/// from app code: the implementation types are internal) would no longer be recognised.
/// </remarks>
internal sealed class LinuxEssentialsServiceProviderFactory : IServiceProviderFactory<IServiceCollection>
{
	readonly DefaultServiceProviderFactory _inner = new();

	public IServiceCollection CreateBuilder(IServiceCollection services)
	{
		Rebind(services, static () => VersionTracking.Default);
		Rebind(services, static () => Browser.Default);
		Rebind(services, static () => Launcher.Default);
		Rebind(services, static () => Map.Default);
		Rebind(services, static () => AppActions.Current);
		Rebind(services, static () => WebAuthenticator.Default);

		Rebind(services, static () => DeviceInfo.Current);
		Rebind(services, static () => DeviceDisplay.Current);
		Rebind(services, static () => Battery.Default);
		Rebind(services, static () => Vibration.Default);
		Rebind(services, static () => HapticFeedback.Default);
		Rebind(services, static () => Flashlight.Default);

		Rebind(services, static () => Preferences.Default);
		Rebind(services, static () => SecureStorage.Default);
		Rebind(services, static () => FileSystem.Current);
		Rebind(services, static () => FilePicker.Default);

		Rebind(services, static () => Connectivity.Current);
		Rebind(services, static () => Clipboard.Default);
		Rebind(services, static () => Share.Default);
		Rebind(services, static () => Email.Default);
		Rebind(services, static () => PhoneDialer.Default);
		Rebind(services, static () => Sms.Default);
		Rebind(services, static () => Microsoft.Maui.ApplicationModel.Communication.Contacts.Default);

		Rebind(services, static () => Geolocation.Default);
		Rebind(services, static () => Geocoding.Default);
		Rebind(services, static () => Accelerometer.Default);
		Rebind(services, static () => Gyroscope.Default);
		Rebind(services, static () => Magnetometer.Default);
		Rebind(services, static () => OrientationSensor.Default);
		Rebind(services, static () => Compass.Default);
		Rebind(services, static () => Barometer.Default);

		Rebind(services, static () => TextToSpeech.Default);
		Rebind(services, static () => MediaPicker.Default);
		Rebind(services, static () => Screenshot.Default);
		Rebind(services, static () => SemanticScreenReader.Default);

		return _inner.CreateBuilder(services);
	}

	public IServiceProvider CreateServiceProvider(IServiceCollection containerBuilder) => _inner.CreateServiceProvider(containerBuilder);

	/// <summary>Replaces each singleton registration of the facade's neutral instance with the Linux registration.</summary>
	static void Rebind<T>(IServiceCollection services, Func<T> facade) where T : class
	{
		var instances = Enumerable.Range(0, services.Count)
			.Where(i => IsService<T>(services[i]) && services[i].ImplementationInstance is T)
			.ToList();
		if (instances.Count == 0)
			return;

		var neutral = ReadFacade(facade);
		if (neutral is null)
			return;

		// The Linux implementation UseImpellerLinuxEssentials registered (or the app's own, registered before it).
		var replacement = services.FirstOrDefault(d => IsService<T>(d) && !ReferenceEquals(d.ImplementationInstance, neutral));
		if (replacement is null)
			return;

		foreach (var i in instances.Where(i => ReferenceEquals(services[i].ImplementationInstance, neutral)))
			services[i] = replacement;
	}

	static bool IsService<T>(ServiceDescriptor descriptor)
		=> descriptor.ServiceType == typeof(T) && !descriptor.IsKeyedService && descriptor.Lifetime == ServiceLifetime.Singleton;

	static T? ReadFacade<T>(Func<T> facade) where T : class
	{
		try
		{
			return facade();
		}
		catch (Exception)
		{
			// A facade whose type initializer is not implemented on net11.0 cannot have been captured either.
			return null;
		}
	}
}
