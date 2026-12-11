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

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>
/// Builds the app's service provider, first pointing Essentials registrations that hold .NET MAUI's platform-neutral
/// implementation at the Win32 one. An app captures that implementation when it reads a facade before the app is
/// built (<c>builder.Services.AddSingleton(Preferences.Default)</c>): on plain net11.0 every member throws.
/// </summary>
/// <remarks>
/// The same approach as the Mg macOS host's Essentials (no reflection): a registered instance is recognised as the
/// neutral implementation when it is the very object the facade hands out before the app is built.
/// </remarks>
sealed class WindowsEssentialsServiceProviderFactory : IServiceProviderFactory<IServiceCollection>
{
	readonly DefaultServiceProviderFactory _inner = new();

	public IServiceCollection CreateBuilder(IServiceCollection services)
	{
		Rebind(services, static () => VersionTracking.Default);
		Rebind(services, static () => Browser.Default);
		Rebind(services, static () => Launcher.Default);
		Rebind(services, static () => Map.Default);
		Rebind(services, static () => AppActions.Current);
		Rebind(services, static () => Permissions.Current);
		Rebind(services, static () => WebAuthenticator.Default);
		Rebind(services, static () => Passkeys.Default);
		Rebind(services, static () => AppleSignInAuthenticator.Default);

		Rebind(services, static () => DeviceInfo.Current);
		Rebind(services, static () => DeviceDisplay.Current);
		Rebind(services, static () => Battery.Default);
		Rebind(services, static () => Vibration.Default);
		Rebind(services, static () => HapticFeedback.Default);
		Rebind(services, static () => Flashlight.Default);

		Rebind(services, static () => Accelerometer.Default);
		Rebind(services, static () => Gyroscope.Default);
		Rebind(services, static () => Magnetometer.Default);
		Rebind(services, static () => Compass.Default);
		Rebind(services, static () => Barometer.Default);
		Rebind(services, static () => OrientationSensor.Default);
		Rebind(services, static () => Geolocation.Default);
		Rebind(services, static () => Geocoding.Default);

		Rebind(services, static () => Preferences.Default);
		Rebind(services, static () => SecureStorage.Default);
		Rebind(services, static () => FileSystem.Current);
		Rebind(services, static () => FilePicker.Default);

		Rebind(services, static () => Connectivity.Current);
		Rebind(services, static () => Clipboard.Default);
		Rebind(services, static () => Email.Default);
		Rebind(services, static () => PhoneDialer.Default);
		Rebind(services, static () => Sms.Default);
		Rebind(services, static () => Contacts.Default);
		Rebind(services, static () => Share.Default);

		Rebind(services, static () => Screenshot.Default);
		Rebind(services, static () => MediaPicker.Default);
		Rebind(services, static () => TextToSpeech.Default);

		Rebind(services, static () => SemanticScreenReader.Default);

		return _inner.CreateBuilder(services);
	}

	public IServiceProvider CreateServiceProvider(IServiceCollection containerBuilder) => _inner.CreateServiceProvider(containerBuilder);

	/// <summary>Replaces each singleton registration of the facade's neutral instance with the Win32 registration.</summary>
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
			return null;
		}
	}
}
