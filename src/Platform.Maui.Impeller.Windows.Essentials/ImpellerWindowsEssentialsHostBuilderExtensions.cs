using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Authentication;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Impeller.Windows;

public static class ImpellerWindowsEssentialsHostBuilderExtensions
{
	/// <summary>
	/// Registers Win32 implementations of MAUI Essentials for the Impeller Windows host (call after
	/// <c>UseMauiAppImpellerWindows</c>). .NET MAUI bridges Essentials services registered in DI to their static facades
	/// (<c>Preferences.Default</c>, <c>DeviceInfo.Current</c>, ...) when the app is built.
	/// </summary>
	/// <remarks>
	/// Every service is registered with a factory, so nothing is activated by reflection. <see cref="IAppInfo"/> comes
	/// from the host. Every Essentials interface has a registration: features a PC (or this host) can't offer report
	/// that the way .NET MAUI does on unsupported hardware (<c>IsSupported</c> false, <see cref="ApplicationModel.FeatureNotSupportedException"/>
	/// when used) instead of keeping .NET MAUI's platform-neutral implementation, which throws
	/// <c>NotImplementedInReferenceAssemblyException</c> from every member.
	/// </remarks>
	public static MauiAppBuilder UseImpellerWindowsEssentials(this MauiAppBuilder builder)
	{
		var services = builder.Services;

		// App model
		services.TryAddSingleton<IVersionTracking>(static sp => new WindowsVersionTracking(sp.GetRequiredService<IPreferences>(), sp.GetRequiredService<IAppInfo>()));
		services.TryAddSingleton<IBrowser>(static _ => new BrowserImplementation());
		services.TryAddSingleton<ILauncher>(static _ => new LauncherImplementation());
		services.TryAddSingleton<IMap>(static _ => new MapImplementation());
		services.TryAddSingleton<IAppActions>(static _ => new AppActionsImplementation());
		services.TryAddSingleton<IPermissions>(static _ => new PermissionsImplementation());
		services.TryAddSingleton<IWebAuthenticator>(static _ => new WebAuthenticatorImplementation());
		services.TryAddSingleton<IPasskeys>(static _ => new PasskeysImplementation());
		services.TryAddSingleton<IAppleSignInAuthenticator>(static _ => new AppleSignInAuthenticatorImplementation());

		// Devices
		services.TryAddSingleton<IDeviceInfo>(static _ => new DeviceInfoImplementation());
		services.TryAddSingleton<IDeviceDisplay>(static _ => new DeviceDisplayImplementation());
		services.TryAddSingleton<IBattery>(static _ => new BatteryImplementation());
		services.TryAddSingleton<IVibration>(static _ => new VibrationImplementation());
		services.TryAddSingleton<IHapticFeedback>(static _ => new HapticFeedbackImplementation());
		services.TryAddSingleton<IFlashlight>(static _ => new FlashlightImplementation());

		// Sensors & location (Windows.Devices.Sensors and Geolocation, where the PC has them)
		services.TryAddSingleton<IAccelerometer>(static _ => new AccelerometerImplementation());
		services.TryAddSingleton<IGyroscope>(static _ => new GyroscopeImplementation());
		services.TryAddSingleton<IMagnetometer>(static _ => new MagnetometerImplementation());
		services.TryAddSingleton<ICompass>(static _ => new CompassImplementation());
		services.TryAddSingleton<IBarometer>(static _ => new BarometerImplementation());
		services.TryAddSingleton<IOrientationSensor>(static _ => new OrientationSensorImplementation());
		services.TryAddSingleton<IGeolocation>(static _ => new GeolocationImplementation());
		services.TryAddSingleton<IGeocoding>(static _ => new GeocodingImplementation());

		// Storage
		services.TryAddSingleton<IPreferences>(static sp => new PreferencesImplementation(WindowsAppPaths.Data(sp.GetRequiredService<IAppInfo>())));
		services.TryAddSingleton<ISecureStorage>(static sp => new SecureStorageImplementation(WindowsAppPaths.Data(sp.GetRequiredService<IAppInfo>())));
		services.TryAddSingleton<IFileSystem>(static sp => new FileSystemImplementation(sp.GetRequiredService<IAppInfo>()));
		services.TryAddSingleton<IFilePicker>(static _ => new FilePickerImplementation());

		// Networking, data transfer & communication
		services.TryAddSingleton<IConnectivity>(static _ => new ConnectivityImplementation());
		services.TryAddSingleton<IClipboard>(static _ => new ClipboardImplementation());
		services.TryAddSingleton<IEmail>(static _ => new EmailImplementation());
		services.TryAddSingleton<IPhoneDialer>(static _ => new PhoneDialerImplementation());
		services.TryAddSingleton<ISms>(static _ => new SmsImplementation());
		services.TryAddSingleton<IContacts>(static _ => new ContactsImplementation());
		services.TryAddSingleton<IShare>(static _ => new ShareImplementation());

		// Media
		services.TryAddSingleton<IScreenshot>(static _ => new ScreenshotImplementation());
		services.TryAddSingleton<IMediaPicker>(static _ => new MediaPickerImplementation());
		services.TryAddSingleton<ITextToSpeech>(static _ => new TextToSpeechImplementation());

		// Accessibility
		// A window's accessibility bridge takes announcements first (none on Windows yet: the UIA wave raises a
		// NotificationEvent), then this stub.
		services.TryAddSingleton<ISemanticScreenReader>(static _ => new Microsoft.Maui.Platform.Impeller.ImpellerSemanticScreenReader(new SemanticScreenReaderImplementation()));

		builder.ConfigureContainer(new WindowsEssentialsServiceProviderFactory());
		return builder;
	}
}
