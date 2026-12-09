using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Authentication;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Essentials.MauiGraphics.Linux.Accessibility;
using Microsoft.Maui.Essentials.MauiGraphics.Linux.AppModel;
using Microsoft.Maui.Essentials.MauiGraphics.Linux.Authentication;
using Microsoft.Maui.Essentials.MauiGraphics.Linux.Communication;
using Microsoft.Maui.Essentials.MauiGraphics.Linux.DataTransfer;
using Microsoft.Maui.Essentials.MauiGraphics.Linux.Devices;
using Microsoft.Maui.Essentials.MauiGraphics.Linux.Media;
using Microsoft.Maui.Essentials.MauiGraphics.Linux.Networking;
using Microsoft.Maui.Essentials.MauiGraphics.Linux.Sensors;
using Microsoft.Maui.Essentials.MauiGraphics.Linux.Storage;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.MauiGraphics.Linux;

public static class MgLinuxEssentialsHostBuilderExtensions
{
	/// <summary>
	/// Registers Linux implementations of MAUI Essentials for the Mg Linux host (call after
	/// <c>UseMauiAppMgLinux</c>). .NET MAUI bridges Essentials services registered in DI to their static facades
	/// (<c>Preferences.Default</c>, <c>DeviceInfo.Current</c>, ...) when the app is built.
	/// </summary>
	/// <remarks>
	/// Every service is registered with a factory, so nothing is activated by reflection. <see cref="IAppInfo"/> comes
	/// from the Mg Linux host (runtime config identity). A registration that captured a facade before the app was built
	/// (<c>builder.Services.AddSingleton(Preferences.Default)</c>) holds .NET MAUI's platform-neutral implementation,
	/// which throws, and is pointed at the Linux one when the container is built.
	/// </remarks>
	public static MauiAppBuilder UseMgLinuxEssentials(this MauiAppBuilder builder)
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
		// A window's accessibility bridge takes announcements first (none on Linux yet: the AT-SPI wave), then GTK's.
		services.TryAddSingleton<ISemanticScreenReader>(static _ => new Microsoft.Maui.Platform.MauiGraphics.MgSemanticScreenReader(new LinuxSemanticScreenReader()));

		builder.ConfigureContainer(new Hosting.LinuxEssentialsServiceProviderFactory());
		return builder;
	}
}
