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

namespace Microsoft.Maui.Essentials.Drawn;

// Inside the namespace, so this library's implementations win over .NET MAUI's types of the same names.
using Microsoft.Maui.Essentials.Drawn.Windows;

public static class DrawnEssentialsHostBuilderExtensions
{
	/// <summary>
	/// The service key of this library's <see cref="ISemanticScreenReader"/>, for a backend whose own screen reader falls
	/// back to it (<c>sp.GetKeyedService&lt;ISemanticScreenReader&gt;("Platform.Maui.Drawn.Essentials")</c>).
	/// </summary>
	public const string ScreenReaderFallbackKey = "Platform.Maui.Drawn.Essentials";

	/// <summary>
	/// Registers Win32 implementations of MAUI Essentials for every drawn backend's Windows host (call after
	/// <c>UseMauiAppSkiaWindows</c>, <c>UseMauiAppImpellerWindows</c> or <c>UseMauiAppMgWindows</c>, from CreateMauiApp).
	/// .NET MAUI bridges Essentials services registered in DI to their static facades
	/// (<c>Preferences.Default</c>, <c>DeviceInfo.Current</c>, ...) when the app is built.
	/// </summary>
	/// <remarks>
	/// The library references no backend. Every service is registered with a factory, so nothing is activated by
	/// reflection. What the backend draws is the host's: it registers <see cref="IAppInfo"/>, <see cref="IScreenshot"/>
	/// (drawn off screen) and its own <see cref="ISemanticScreenReader"/>, which announces through the window's
	/// accessibility bridge and falls back to this library's, registered under <see cref="ScreenReaderFallbackKey"/>.
	/// This call runs on the UI thread (CreateMauiApp), which the implementations raise their events on. Every Essentials interface has a registration: features a PC (or this host) can't offer report
	/// that the way .NET MAUI does on unsupported hardware (<c>IsSupported</c> false, <see cref="ApplicationModel.FeatureNotSupportedException"/>
	/// when used) instead of keeping .NET MAUI's platform-neutral implementation, which throws
	/// <c>NotImplementedInReferenceAssemblyException</c> from every member.
	/// </remarks>
	public static MauiAppBuilder UseDrawnEssentials(this MauiAppBuilder builder)
	{
		AppWindows.CaptureUiThread();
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
		services.TryAddSingleton<IMediaPicker>(static _ => new MediaPickerImplementation());
		services.TryAddSingleton<ITextToSpeech>(static _ => new TextToSpeechImplementation());

		// Accessibility
		// Announcements written to the debug output. The host registers its own screen reader first (it announces
		// through the window's UI Automation bridge) and falls back to this one through the key.
		services.TryAddKeyedSingleton<ISemanticScreenReader>(ScreenReaderFallbackKey, static (_, _) => new SemanticScreenReaderImplementation());
		services.TryAddSingleton<ISemanticScreenReader>(static sp => sp.GetRequiredKeyedService<ISemanticScreenReader>(ScreenReaderFallbackKey));

		builder.ConfigureContainer(new WindowsEssentialsServiceProviderFactory());
		return builder;
	}
}
