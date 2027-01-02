using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Authentication;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Essentials.Drawn.Linux.Accessibility;
using Microsoft.Maui.Essentials.Drawn.Linux.AppModel;
using Microsoft.Maui.Essentials.Drawn.Linux.Authentication;
using Microsoft.Maui.Essentials.Drawn.Linux.Communication;
using Microsoft.Maui.Essentials.Drawn.Linux.DataTransfer;
using Microsoft.Maui.Essentials.Drawn.Linux.Devices;
using Microsoft.Maui.Essentials.Drawn.Linux.Media;
using Microsoft.Maui.Essentials.Drawn.Linux.Networking;
using Microsoft.Maui.Essentials.Drawn.Linux.Sensors;
using Microsoft.Maui.Essentials.Drawn.Linux.Storage;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Drawn;

// Inside the namespace, so this library's implementations win over .NET MAUI's types of the same names.
using Microsoft.Maui.Essentials.Drawn.Linux;

public static class DrawnLinuxEssentialsHostBuilderExtensions
{
	/// <summary>
	/// The service key of the GTK <see cref="ISemanticScreenReader"/>, for a backend whose own screen reader falls back
	/// to it (<c>sp.GetKeyedService&lt;ISemanticScreenReader&gt;("Platform.Maui.Drawn.Essentials")</c>).
	/// </summary>
	public const string ScreenReaderFallbackKey = "Platform.Maui.Drawn.Essentials";

	/// <summary>
	/// Registers Linux implementations of MAUI Essentials for every drawn backend's Linux host (call after
	/// <c>UseMauiAppSkiaLinux</c>, <c>UseMauiAppImpellerLinux</c> or <c>UseMauiAppMgLinux</c>).
	/// .NET MAUI bridges Essentials services registered in DI to their static facades
	/// (<c>Preferences.Default</c>, <c>DeviceInfo.Current</c>, ...) when the app is built.
	/// </summary>
	/// <remarks>
	/// The library references no backend. Every service is registered with a factory, so nothing is activated by
	/// reflection. <see cref="IAppInfo"/> comes from the host (runtime config identity). The host registers its own
	/// <see cref="ISemanticScreenReader"/> first (it announces through the window's accessibility bridge) and falls back
	/// to this library's, registered under <see cref="ScreenReaderFallbackKey"/>. A registration that captured a facade before the app was built
	/// (<c>builder.Services.AddSingleton(Preferences.Default)</c>) holds .NET MAUI's platform-neutral implementation,
	/// which throws, and is pointed at the Linux one when the container is built.
	/// </remarks>
	public static MauiAppBuilder UseDrawnEssentials(this MauiAppBuilder builder)
	{
		var services = builder.Services;

		// App model
		services.TryAddSingleton<IVersionTracking>(static sp => new LinuxVersionTracking(sp.GetRequiredService<IPreferences>(), sp.GetRequiredService<IAppInfo>()));
		services.TryAddSingleton<IBrowser>(static _ => new LinuxBrowser());
		services.TryAddSingleton<ILauncher>(static _ => new LinuxLauncher());
		services.TryAddSingleton<IMap>(static _ => new LinuxMap());
		services.TryAddSingleton<IAppActions>(static _ => new LinuxAppActions());
		services.TryAddSingleton<IWebAuthenticator>(static _ => new LinuxWebAuthenticator());

		// Devices
		services.TryAddSingleton<IDeviceInfo>(static _ => new LinuxDeviceInfo());
		services.TryAddSingleton<IDeviceDisplay>(static _ => new LinuxDeviceDisplay());
		services.TryAddSingleton<IBattery>(static _ => new LinuxBattery());
		services.TryAddSingleton<IVibration>(static _ => new LinuxVibration());
		services.TryAddSingleton<IHapticFeedback>(static _ => new LinuxHapticFeedback());
		services.TryAddSingleton<IFlashlight>(static _ => new LinuxFlashlight());

		// Storage
		services.TryAddSingleton<IPreferences>(static _ => new LinuxPreferences());
		services.TryAddSingleton<ISecureStorage>(static _ => new LinuxSecureStorage());
		services.TryAddSingleton<IFileSystem>(static _ => new LinuxFileSystem());
		services.TryAddSingleton<IFilePicker>(static _ => new LinuxFilePicker());

		// Networking, data transfer & communication
		services.TryAddSingleton<IConnectivity>(static _ => new LinuxConnectivity());
		services.TryAddSingleton<IClipboard>(static _ => new LinuxClipboard());
		services.TryAddSingleton<IShare>(static _ => new LinuxShare());
		services.TryAddSingleton<IEmail>(static _ => new LinuxEmail());
		services.TryAddSingleton<IPhoneDialer>(static _ => new LinuxPhoneDialer());
		services.TryAddSingleton<ISms>(static _ => new LinuxSms());
		services.TryAddSingleton<IContacts>(static _ => new LinuxContacts());

		// Sensors & location (iio-sensor-proxy and GeoClue where the machine has them)
		services.TryAddSingleton<IGeolocation>(static _ => new LinuxGeolocation());
		services.TryAddSingleton<IGeocoding>(static _ => new LinuxGeocoding());
		services.TryAddSingleton<IAccelerometer>(static _ => new LinuxAccelerometer());
		services.TryAddSingleton<IGyroscope>(static _ => new LinuxGyroscope());
		services.TryAddSingleton<IMagnetometer>(static _ => new LinuxMagnetometer());
		services.TryAddSingleton<IOrientationSensor>(static _ => new LinuxOrientationSensor());
		services.TryAddSingleton<ICompass>(static _ => new LinuxCompass());
		services.TryAddSingleton<IBarometer>(static _ => new LinuxBarometer());

		// Media & accessibility
		services.TryAddSingleton<ITextToSpeech>(static _ => new LinuxTextToSpeech());
		services.TryAddSingleton<IMediaPicker>(static _ => new LinuxMediaPicker());
		services.TryAddSingleton<IScreenshot>(static _ => new LinuxScreenshot());
		// GTK's announcements. The host registers its own screen reader first (it announces through the window's
		// accessibility bridge) and falls back to this one through the key.
		services.TryAddKeyedSingleton<ISemanticScreenReader>(ScreenReaderFallbackKey, static (_, _) => new LinuxSemanticScreenReader());
		services.TryAddSingleton<ISemanticScreenReader>(static sp => sp.GetRequiredKeyedService<ISemanticScreenReader>(ScreenReaderFallbackKey));

		builder.ConfigureContainer(new Linux.Hosting.LinuxEssentialsServiceProviderFactory());
		return builder;
	}
}
