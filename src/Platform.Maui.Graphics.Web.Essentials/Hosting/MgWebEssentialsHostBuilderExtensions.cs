using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Essentials.MauiGraphics.Web.Accessibility;
using Microsoft.Maui.Essentials.MauiGraphics.Web.AppModel;
using Microsoft.Maui.Essentials.MauiGraphics.Web.Communication;
using Microsoft.Maui.Essentials.MauiGraphics.Web.DataTransfer;
using Microsoft.Maui.Essentials.MauiGraphics.Web.Devices;
using Microsoft.Maui.Essentials.MauiGraphics.Web.Media;
using Microsoft.Maui.Essentials.MauiGraphics.Web.Networking;
using Microsoft.Maui.Essentials.MauiGraphics.Web.Sensors;
using Microsoft.Maui.Essentials.MauiGraphics.Web.Storage;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.MauiGraphics.Web;

public static class MgWebEssentialsHostBuilderExtensions
{
	/// <summary>
	/// Registers browser implementations of MAUI Essentials for the Mg web backend (call after
	/// <c>UseMauiAppMgWeb</c>). .NET MAUI bridges Essentials services registered in DI to their static facades
	/// (<c>Preferences.Default</c>, <c>Geolocation.Default</c>, …) when the app is built.
	/// </summary>
	/// <remarks>
	/// Every service is registered with a factory, so nothing is activated by reflection. <see cref="IAppInfo"/> is not
	/// registered here: the Mg web host registers its own.
	/// As on the other third-party backends, the facades are available once the app is built: code that runs while
	/// the app configures services should use DI instead. A registration that captured a facade early
	/// (<c>builder.Services.AddSingleton(Preferences.Default)</c>) holds .NET MAUI's platform-neutral implementation,
	/// which throws; it is pointed at the browser implementation when the container is built.
	/// </remarks>
	public static MauiAppBuilder UseMgWebEssentials(this MauiAppBuilder builder)
	{
		var services = builder.Services;

		// App model (IAppInfo comes from the Mg web host)
		services.TryAddSingleton<IVersionTracking>(static sp => new MgWebVersionTracking(sp.GetRequiredService<IPreferences>(), sp.GetRequiredService<IAppInfo>()));
		services.TryAddSingleton<IBrowser>(static _ => new MgWebBrowser());
		services.TryAddSingleton<ILauncher>(static _ => new MgWebLauncher());
		services.TryAddSingleton<IMap>(static sp => new MgWebMap(sp.GetRequiredService<IBrowser>()));
		services.TryAddSingleton<IAppActions>(static _ => new MgWebAppActions());

		// Devices
		services.TryAddSingleton<IDeviceInfo>(static _ => new MgWebDeviceInfo());
		services.TryAddSingleton<IDeviceDisplay>(static _ => new MgWebDeviceDisplay());
		services.TryAddSingleton<IBattery>(static _ => new MgWebBattery());
		services.TryAddSingleton<IVibration>(static _ => new MgWebVibration());
		services.TryAddSingleton<IHapticFeedback>(static _ => new MgWebHapticFeedback());
		services.TryAddSingleton<IFlashlight>(static _ => new MgWebFlashlight());

		// Storage
		services.TryAddSingleton<IPreferences>(static _ => new MgWebPreferences());
		services.TryAddSingleton<ISecureStorage>(static _ => new MgWebSecureStorage());
		services.TryAddSingleton<IFileSystem>(static _ => new MgWebFileSystem());
		services.TryAddSingleton<IFilePicker>(static _ => new MgWebFilePicker());

		// Networking, data transfer & communication
		services.TryAddSingleton<IConnectivity>(static _ => new MgWebConnectivity());
		services.TryAddSingleton<IClipboard>(static _ => new MgWebClipboard());
		services.TryAddSingleton<IShare>(static sp => new MgWebShare(sp.GetRequiredService<IClipboard>()));
		services.TryAddSingleton<IEmail>(static _ => new MgWebEmail());
		services.TryAddSingleton<IPhoneDialer>(static _ => new MgWebPhoneDialer());
		services.TryAddSingleton<ISms>(static _ => new MgWebSms());
		services.TryAddSingleton<IContacts>(static _ => new MgWebContacts());

		// Sensors & location
		services.TryAddSingleton<IGeolocation>(static _ => new MgWebGeolocation());
		services.TryAddSingleton<IGeocoding>(static _ => new MgWebGeocoding());
		services.TryAddSingleton<IAccelerometer>(static _ => new MgWebAccelerometer());
		services.TryAddSingleton<IGyroscope>(static _ => new MgWebGyroscope());
		services.TryAddSingleton<IMagnetometer>(static _ => new MgWebMagnetometer());
		services.TryAddSingleton<IOrientationSensor>(static _ => new MgWebOrientationSensor());
		services.TryAddSingleton<ICompass>(static _ => new MgWebCompass());
		services.TryAddSingleton<IBarometer>(static _ => new MgWebBarometer());

		// Media & accessibility
		services.TryAddSingleton<ITextToSpeech>(static _ => new MgWebTextToSpeech());
		services.TryAddSingleton<IMediaPicker>(static _ => new MgWebMediaPicker());
		services.TryAddSingleton<IScreenshot>(static _ => new MgWebScreenshot());
		// Announcements go through the page's accessibility mirror, this live region when no window has one.
		services.TryAddSingleton<ISemanticScreenReader>(static _ => new Microsoft.Maui.Platform.MauiGraphics.MgSemanticScreenReader(new MgWebSemanticScreenReader()));

		// The factory's return type names the implementation, which TryAddEnumerable needs to tell initializers apart.
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IMauiInitializeService, MgWebEssentialsInitializer>(static _ => new MgWebEssentialsInitializer()));
		builder.ConfigureContainer(new MgWebEssentialsServiceProviderFactory());
		return builder;
	}
}
