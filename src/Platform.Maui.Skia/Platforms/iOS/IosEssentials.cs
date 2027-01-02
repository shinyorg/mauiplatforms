using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Platform.Skia.iOS;

/// <summary>
/// MAUI's own iOS Essentials in the container. The host keeps Microsoft.Maui.Essentials' iOS build (it doesn't depend on
/// MAUI's handlers), so each service is that build's default instance: apps and libraries that resolve Essentials from
/// DI get the same implementations as the static facades. Registered with TryAdd, so an app's own registration wins.
/// </summary>
static class IosEssentials
{
	public static void AddPlatformEssentials(IServiceCollection services)
	{
#if __TVOS__
		// MAUI's Essentials has no tvOS build: its facades are the portable ones, which throw. A tvOS app registers
		// Platform.Maui.Essentials.TvOS (UseTvOSEssentials) instead. Announcements still go through the window's
		// accessibility bridge (VoiceOver).
		services.TryAddSingleton<ISemanticScreenReader>(static _ => new SkiaSemanticScreenReader(null));
#else
		services.TryAddSingleton<IAppInfo>(static _ => AppInfo.Current);
		services.TryAddSingleton<IVersionTracking>(static _ => VersionTracking.Default);
		services.TryAddSingleton<IBrowser>(static _ => Browser.Default);
		services.TryAddSingleton<ILauncher>(static _ => Launcher.Default);
		services.TryAddSingleton<IMap>(static _ => Map.Default);
		services.TryAddSingleton<IAppActions>(static _ => AppActions.Current);

		services.TryAddSingleton<IDeviceInfo>(static _ => DeviceInfo.Current);
		services.TryAddSingleton<IDeviceDisplay>(static _ => DeviceDisplay.Current);
		services.TryAddSingleton<IBattery>(static _ => Battery.Default);
		services.TryAddSingleton<IVibration>(static _ => Vibration.Default);
		services.TryAddSingleton<IHapticFeedback>(static _ => HapticFeedback.Default);
		services.TryAddSingleton<IFlashlight>(static _ => Flashlight.Default);

		services.TryAddSingleton<IPreferences>(static _ => Preferences.Default);
		// Also keeps MAUI's portable Core from calling an iOS Essentials constructor it doesn't match (see
		// docs/skia/ios-android.md): that path only runs when ISecureStorage isn't in the container.
		services.TryAddSingleton<ISecureStorage>(static _ => SecureStorage.Default);
		services.TryAddSingleton<IFileSystem>(static _ => FileSystem.Current);
		services.TryAddSingleton<IFilePicker>(static _ => FilePicker.Default);

		services.TryAddSingleton<IConnectivity>(static _ => Connectivity.Current);
		services.TryAddSingleton<IClipboard>(static _ => Clipboard.Default);
		services.TryAddSingleton<IShare>(static _ => Share.Default);
		services.TryAddSingleton<IEmail>(static _ => Email.Default);
		services.TryAddSingleton<IPhoneDialer>(static _ => PhoneDialer.Default);
		services.TryAddSingleton<ISms>(static _ => Sms.Default);
		services.TryAddSingleton<IContacts>(static _ => Microsoft.Maui.ApplicationModel.Communication.Contacts.Default);

		services.TryAddSingleton<IGeolocation>(static _ => Geolocation.Default);
		services.TryAddSingleton<IGeocoding>(static _ => Geocoding.Default);
		services.TryAddSingleton<IAccelerometer>(static _ => Accelerometer.Default);
		services.TryAddSingleton<IGyroscope>(static _ => Gyroscope.Default);
		services.TryAddSingleton<IMagnetometer>(static _ => Magnetometer.Default);
		services.TryAddSingleton<IOrientationSensor>(static _ => OrientationSensor.Default);
		services.TryAddSingleton<ICompass>(static _ => Compass.Default);
		services.TryAddSingleton<IBarometer>(static _ => Barometer.Default);

		services.TryAddSingleton<ITextToSpeech>(static _ => TextToSpeech.Default);
		services.TryAddSingleton<IMediaPicker>(static _ => MediaPicker.Default);
		services.TryAddSingleton<IScreenshot>(static _ => Screenshot.Default);
		// Announcements go through the window's accessibility bridge (VoiceOver), MAUI's own implementation otherwise.
		services.TryAddSingleton<ISemanticScreenReader>(static _ => new SkiaSemanticScreenReader(SemanticScreenReader.Default));
#endif
	}
}
