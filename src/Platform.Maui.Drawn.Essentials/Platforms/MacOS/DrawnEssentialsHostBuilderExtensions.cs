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

namespace Microsoft.Maui.Essentials.Drawn;

// Inside the namespace, so this library's implementations win over .NET MAUI's types of the same names.
using Microsoft.Maui.Essentials.Drawn.MacOS;

public static class DrawnEssentialsHostBuilderExtensions
{
	/// <summary>
	/// The service key of this library's <see cref="ISemanticScreenReader"/>, for a backend whose own screen reader falls
	/// back to it (<c>sp.GetKeyedService&lt;ISemanticScreenReader&gt;("Platform.Maui.Drawn.Essentials")</c>).
	/// </summary>
	public const string ScreenReaderFallbackKey = "Platform.Maui.Drawn.Essentials";

	/// <summary>
	/// Registers AppKit implementations of MAUI Essentials for every drawn backend's macOS host (call after
	/// <c>UseMauiAppSkiaMacOS</c>, <c>UseMauiAppImpellerMacOS</c> or <c>UseMauiAppMgMacOS</c>).
	/// .NET MAUI bridges Essentials services registered in DI to their static facades
	/// (<c>Preferences.Default</c>, <c>DeviceInfo.Current</c>, ...) when the app is built.
	/// </summary>
	/// <remarks>
	/// The library references no backend. Every service is registered with a factory, so nothing is activated by
	/// reflection. <see cref="IAppInfo"/> comes from the host when it registered one first (this only adds it if not).
	/// The host registers its own <see cref="ISemanticScreenReader"/> (it announces through the window's accessibility
	/// bridge) and falls back to this library's, registered under <see cref="ScreenReaderFallbackKey"/>. The facades are available once
	/// the app is built; a registration that captured a facade earlier (<c>builder.Services.AddSingleton(Preferences.Default)</c>)
	/// holds .NET MAUI's platform-neutral implementation, which throws, and is pointed at the macOS one when the
	/// container is built.
	/// </remarks>
	public static MauiAppBuilder UseDrawnEssentials(this MauiAppBuilder builder)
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
		// NSAccessibility announcements. The host registers its own screen reader first (it announces through the
		// window's accessibility bridge) and falls back to this one through the key.
		services.TryAddKeyedSingleton<ISemanticScreenReader>(ScreenReaderFallbackKey, static (_, _) => new SemanticScreenReaderImplementation());
		services.TryAddSingleton<ISemanticScreenReader>(static sp => sp.GetRequiredKeyedService<ISemanticScreenReader>(ScreenReaderFallbackKey));

		builder.ConfigureContainer(new MacEssentialsServiceProviderFactory());
		return builder;
	}
}
