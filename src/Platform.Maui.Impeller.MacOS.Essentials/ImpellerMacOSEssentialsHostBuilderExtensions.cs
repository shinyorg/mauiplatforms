using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.Authentication;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Impeller.MacOS;

public static class ImpellerMacOSEssentialsHostBuilderExtensions
{
	/// <summary>
	/// Registers AppKit implementations of MAUI Essentials for the Impeller macOS host (call after
	/// <c>UseMauiAppImpellerMacOS</c>). .NET MAUI bridges Essentials services registered in DI to their static facades
	/// (<c>Preferences.Default</c>, <c>DeviceInfo.Current</c>, ...) when the app is built.
	/// </summary>
	/// <remarks>
	/// Every service is registered with a factory, so nothing is activated by reflection. <see cref="IAppInfo"/> comes
	/// from the Impeller macOS host when it registered one first (this only adds it if not). The facades are available once
	/// the app is built; a registration that captured a facade earlier (<c>builder.Services.AddSingleton(Preferences.Default)</c>)
	/// holds .NET MAUI's platform-neutral implementation, which throws, and is pointed at the macOS one when the
	/// container is built.
	/// </remarks>
	public static MauiAppBuilder UseImpellerMacOSEssentials(this MauiAppBuilder builder)
	{
		var services = builder.Services;

		// App model
		services.TryAddSingleton<IAppInfo>(static _ => new AppInfoImplementation());
		services.TryAddSingleton<IVersionTracking>(static sp => new MacVersionTracking(sp.GetRequiredService<IPreferences>(), sp.GetRequiredService<IAppInfo>()));
		services.TryAddSingleton<IBrowser>(static _ => new BrowserImplementation());
		services.TryAddSingleton<ILauncher>(static _ => new LauncherImplementation());
		services.TryAddSingleton<IMap>(static _ => new MapImplementation());
		services.TryAddSingleton<IAppActions>(static _ => new MacAppActions());
		// ASWebAuthenticationSession, the system sign-in sheet (WebAuthenticatorImplementation.cs).
		services.TryAddSingleton<IWebAuthenticator>(static _ => new WebAuthenticatorImplementation());

		// Devices
		services.TryAddSingleton<IDeviceInfo>(static _ => new DeviceInfoImplementation());
		services.TryAddSingleton<IDeviceDisplay>(static _ => new DeviceDisplayImplementation());
		services.TryAddSingleton<IBattery>(static _ => new BatteryImplementation());
		services.TryAddSingleton<IVibration>(static _ => new VibrationImplementation());
		services.TryAddSingleton<IHapticFeedback>(static _ => new HapticFeedbackImplementation());
		services.TryAddSingleton<IFlashlight>(static _ => new FlashlightImplementation());

		// Storage
		services.TryAddSingleton<IPreferences>(static _ => new PreferencesImplementation());
		services.TryAddSingleton<ISecureStorage>(static _ => new SecureStorageImplementation());
		services.TryAddSingleton<IFileSystem>(static _ => new FileSystemImplementation());
		services.TryAddSingleton<IFilePicker>(static _ => new FilePickerImplementation());

		// Networking, data transfer & communication
		services.TryAddSingleton<IConnectivity>(static _ => new ConnectivityImplementation());
		services.TryAddSingleton<IClipboard>(static _ => new ClipboardImplementation());
		services.TryAddSingleton<IShare>(static _ => new ShareImplementation());
		services.TryAddSingleton<IEmail>(static _ => new EmailImplementation());
		services.TryAddSingleton<IPhoneDialer>(static _ => new PhoneDialerImplementation());
		services.TryAddSingleton<ISms>(static _ => new SmsImplementation());
		services.TryAddSingleton<IContacts>(static _ => new MacContacts());

		// Sensors & location (Mac hardware has no motion sensors: those report IsSupported = false)
		services.TryAddSingleton<IGeolocation>(static _ => new GeolocationImplementation());
		services.TryAddSingleton<IGeocoding>(static _ => new MacGeocoding());
		services.TryAddSingleton<IAccelerometer>(static _ => new AccelerometerImplementation());
		services.TryAddSingleton<IGyroscope>(static _ => new GyroscopeImplementation());
		services.TryAddSingleton<IMagnetometer>(static _ => new MagnetometerImplementation());
		services.TryAddSingleton<IOrientationSensor>(static _ => new MacOrientationSensor());
		services.TryAddSingleton<ICompass>(static _ => new CompassImplementation());
		services.TryAddSingleton<IBarometer>(static _ => new BarometerImplementation());

		// Media & accessibility
		services.TryAddSingleton<ITextToSpeech>(static _ => new TextToSpeechImplementation());
		services.TryAddSingleton<IMediaPicker>(static _ => new MediaPickerImplementation());
		services.TryAddSingleton<IScreenshot>(static _ => new ScreenshotImplementation());
		// Announcements go through the window's accessibility bridge, this implementation when no window has one.
		services.TryAddSingleton<ISemanticScreenReader>(static _ => new Microsoft.Maui.Platform.Impeller.ImpellerSemanticScreenReader(new SemanticScreenReaderImplementation()));

		builder.ConfigureContainer(new MacEssentialsServiceProviderFactory());
		return builder;
	}
}
