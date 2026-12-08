using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Essentials.Skia.Web.Accessibility;
using Microsoft.Maui.Essentials.Skia.Web.AppModel;
using Microsoft.Maui.Essentials.Skia.Web.Communication;
using Microsoft.Maui.Essentials.Skia.Web.DataTransfer;
using Microsoft.Maui.Essentials.Skia.Web.Devices;
using Microsoft.Maui.Essentials.Skia.Web.Media;
using Microsoft.Maui.Essentials.Skia.Web.Networking;
using Microsoft.Maui.Essentials.Skia.Web.Sensors;
using Microsoft.Maui.Essentials.Skia.Web.Storage;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Skia.Web;

public static class SkiaWebEssentialsHostBuilderExtensions
{
	/// <summary>
	/// Registers browser implementations of MAUI Essentials for the Skia web backend (call after
	/// <c>UseMauiAppSkiaWeb</c>). .NET MAUI bridges Essentials services registered in DI to their static facades
	/// (<c>Preferences.Default</c>, <c>Geolocation.Default</c>, …) when the app is built.
	/// </summary>
	/// <remarks>
	/// Every service is registered with a factory, so nothing is activated by reflection. <see cref="IAppInfo"/> is not
	/// registered here: the Skia web host registers its own.
	/// As on the other third-party backends, the facades are available once the app is built: code that runs while
	/// the app configures services should use DI instead. A registration that captured a facade early
	/// (<c>builder.Services.AddSingleton(Preferences.Default)</c>) holds .NET MAUI's platform-neutral implementation,
	/// which throws; it is pointed at the browser implementation when the container is built.
	/// </remarks>
	public static MauiAppBuilder UseSkiaWebEssentials(this MauiAppBuilder builder)
	{
		var services = builder.Services;

		// App model (IAppInfo comes from the Skia web host)
		services.TryAddSingleton<IVersionTracking>(static sp => new SkiaWebVersionTracking(sp.GetRequiredService<IPreferences>(), sp.GetRequiredService<IAppInfo>()));
		services.TryAddSingleton<IBrowser>(static _ => new SkiaWebBrowser());
		services.TryAddSingleton<ILauncher>(static _ => new SkiaWebLauncher());
		services.TryAddSingleton<IMap>(static sp => new SkiaWebMap(sp.GetRequiredService<IBrowser>()));
		services.TryAddSingleton<IAppActions>(static _ => new SkiaWebAppActions());

		// Devices
		services.TryAddSingleton<IDeviceInfo>(static _ => new SkiaWebDeviceInfo());
		services.TryAddSingleton<IDeviceDisplay>(static _ => new SkiaWebDeviceDisplay());
		services.TryAddSingleton<IBattery>(static _ => new SkiaWebBattery());
		services.TryAddSingleton<IVibration>(static _ => new SkiaWebVibration());
		services.TryAddSingleton<IHapticFeedback>(static _ => new SkiaWebHapticFeedback());
		services.TryAddSingleton<IFlashlight>(static _ => new SkiaWebFlashlight());

		// Storage
		services.TryAddSingleton<IPreferences>(static _ => new SkiaWebPreferences());
		services.TryAddSingleton<ISecureStorage>(static _ => new SkiaWebSecureStorage());
		services.TryAddSingleton<IFileSystem>(static _ => new SkiaWebFileSystem());
		services.TryAddSingleton<IFilePicker>(static _ => new SkiaWebFilePicker());

		// Networking, data transfer & communication
		services.TryAddSingleton<IConnectivity>(static _ => new SkiaWebConnectivity());
		services.TryAddSingleton<IClipboard>(static _ => new SkiaWebClipboard());
		services.TryAddSingleton<IShare>(static sp => new SkiaWebShare(sp.GetRequiredService<IClipboard>()));
		services.TryAddSingleton<IEmail>(static _ => new SkiaWebEmail());
		services.TryAddSingleton<IPhoneDialer>(static _ => new SkiaWebPhoneDialer());
		services.TryAddSingleton<ISms>(static _ => new SkiaWebSms());
		services.TryAddSingleton<IContacts>(static _ => new SkiaWebContacts());

		// Sensors & location
		services.TryAddSingleton<IGeolocation>(static _ => new SkiaWebGeolocation());
		services.TryAddSingleton<IGeocoding>(static _ => new SkiaWebGeocoding());
		services.TryAddSingleton<IAccelerometer>(static _ => new SkiaWebAccelerometer());
		services.TryAddSingleton<IGyroscope>(static _ => new SkiaWebGyroscope());
		services.TryAddSingleton<IMagnetometer>(static _ => new SkiaWebMagnetometer());
		services.TryAddSingleton<IOrientationSensor>(static _ => new SkiaWebOrientationSensor());
		services.TryAddSingleton<ICompass>(static _ => new SkiaWebCompass());
		services.TryAddSingleton<IBarometer>(static _ => new SkiaWebBarometer());

		// Media & accessibility
		services.TryAddSingleton<ITextToSpeech>(static _ => new SkiaWebTextToSpeech());
		services.TryAddSingleton<IMediaPicker>(static _ => new SkiaWebMediaPicker());
		services.TryAddSingleton<IScreenshot>(static _ => new SkiaWebScreenshot());
		// Announcements go through the page's accessibility mirror, this live region when no window has one.
		services.TryAddSingleton<ISemanticScreenReader>(static _ => new Microsoft.Maui.Platform.Skia.SkiaSemanticScreenReader(new SkiaWebSemanticScreenReader()));

		// The factory's return type names the implementation, which TryAddEnumerable needs to tell initializers apart.
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IMauiInitializeService, SkiaWebEssentialsInitializer>(static _ => new SkiaWebEssentialsInitializer()));
		builder.ConfigureContainer(new SkiaWebEssentialsServiceProviderFactory());
		return builder;
	}
}
