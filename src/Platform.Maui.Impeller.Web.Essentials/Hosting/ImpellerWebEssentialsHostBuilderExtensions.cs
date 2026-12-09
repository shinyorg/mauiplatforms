using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Essentials.Impeller.Web.Accessibility;
using Microsoft.Maui.Essentials.Impeller.Web.AppModel;
using Microsoft.Maui.Essentials.Impeller.Web.Communication;
using Microsoft.Maui.Essentials.Impeller.Web.DataTransfer;
using Microsoft.Maui.Essentials.Impeller.Web.Devices;
using Microsoft.Maui.Essentials.Impeller.Web.Media;
using Microsoft.Maui.Essentials.Impeller.Web.Networking;
using Microsoft.Maui.Essentials.Impeller.Web.Sensors;
using Microsoft.Maui.Essentials.Impeller.Web.Storage;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Impeller.Web;

public static class ImpellerWebEssentialsHostBuilderExtensions
{
	/// <summary>
	/// Registers browser implementations of MAUI Essentials for the Impeller web backend (call after
	/// <c>UseMauiAppImpellerWeb</c>). .NET MAUI bridges Essentials services registered in DI to their static facades
	/// (<c>Preferences.Default</c>, <c>Geolocation.Default</c>, …) when the app is built.
	/// </summary>
	/// <remarks>
	/// Every service is registered with a factory, so nothing is activated by reflection. <see cref="IAppInfo"/> is not
	/// registered here: the Impeller web host registers its own.
	/// As on the other third-party backends, the facades are available once the app is built: code that runs while
	/// the app configures services should use DI instead. A registration that captured a facade early
	/// (<c>builder.Services.AddSingleton(Preferences.Default)</c>) holds .NET MAUI's platform-neutral implementation,
	/// which throws; it is pointed at the browser implementation when the container is built.
	/// </remarks>
	public static MauiAppBuilder UseImpellerWebEssentials(this MauiAppBuilder builder)
	{
		var services = builder.Services;

		// App model (IAppInfo comes from the Impeller web host)
		services.TryAddSingleton<IVersionTracking>(static sp => new ImpellerWebVersionTracking(sp.GetRequiredService<IPreferences>(), sp.GetRequiredService<IAppInfo>()));
		services.TryAddSingleton<IBrowser>(static _ => new ImpellerWebBrowser());
		services.TryAddSingleton<ILauncher>(static _ => new ImpellerWebLauncher());
		services.TryAddSingleton<IMap>(static sp => new ImpellerWebMap(sp.GetRequiredService<IBrowser>()));
		services.TryAddSingleton<IAppActions>(static _ => new ImpellerWebAppActions());

		// Devices
		services.TryAddSingleton<IDeviceInfo>(static _ => new ImpellerWebDeviceInfo());
		services.TryAddSingleton<IDeviceDisplay>(static _ => new ImpellerWebDeviceDisplay());
		services.TryAddSingleton<IBattery>(static _ => new ImpellerWebBattery());
		services.TryAddSingleton<IVibration>(static _ => new ImpellerWebVibration());
		services.TryAddSingleton<IHapticFeedback>(static _ => new ImpellerWebHapticFeedback());
		services.TryAddSingleton<IFlashlight>(static _ => new ImpellerWebFlashlight());

		// Storage
		services.TryAddSingleton<IPreferences>(static _ => new ImpellerWebPreferences());
		services.TryAddSingleton<ISecureStorage>(static _ => new ImpellerWebSecureStorage());
		services.TryAddSingleton<IFileSystem>(static _ => new ImpellerWebFileSystem());
		services.TryAddSingleton<IFilePicker>(static _ => new ImpellerWebFilePicker());

		// Networking, data transfer & communication
		services.TryAddSingleton<IConnectivity>(static _ => new ImpellerWebConnectivity());
		services.TryAddSingleton<IClipboard>(static _ => new ImpellerWebClipboard());
		services.TryAddSingleton<IShare>(static sp => new ImpellerWebShare(sp.GetRequiredService<IClipboard>()));
		services.TryAddSingleton<IEmail>(static _ => new ImpellerWebEmail());
		services.TryAddSingleton<IPhoneDialer>(static _ => new ImpellerWebPhoneDialer());
		services.TryAddSingleton<ISms>(static _ => new ImpellerWebSms());
		services.TryAddSingleton<IContacts>(static _ => new ImpellerWebContacts());

		// Sensors & location
		services.TryAddSingleton<IGeolocation>(static _ => new ImpellerWebGeolocation());
		services.TryAddSingleton<IGeocoding>(static _ => new ImpellerWebGeocoding());
		services.TryAddSingleton<IAccelerometer>(static _ => new ImpellerWebAccelerometer());
		services.TryAddSingleton<IGyroscope>(static _ => new ImpellerWebGyroscope());
		services.TryAddSingleton<IMagnetometer>(static _ => new ImpellerWebMagnetometer());
		services.TryAddSingleton<IOrientationSensor>(static _ => new ImpellerWebOrientationSensor());
		services.TryAddSingleton<ICompass>(static _ => new ImpellerWebCompass());
		services.TryAddSingleton<IBarometer>(static _ => new ImpellerWebBarometer());

		// Media & accessibility
		services.TryAddSingleton<ITextToSpeech>(static _ => new ImpellerWebTextToSpeech());
		services.TryAddSingleton<IMediaPicker>(static _ => new ImpellerWebMediaPicker());
		services.TryAddSingleton<IScreenshot>(static _ => new ImpellerWebScreenshot());
		// Announcements go through the page's accessibility mirror, this live region when no window has one.
		services.TryAddSingleton<ISemanticScreenReader>(static _ => new Microsoft.Maui.Platform.Impeller.ImpellerSemanticScreenReader(new ImpellerWebSemanticScreenReader()));

		// The factory's return type names the implementation, which TryAddEnumerable needs to tell initializers apart.
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IMauiInitializeService, ImpellerWebEssentialsInitializer>(static _ => new ImpellerWebEssentialsInitializer()));
		builder.ConfigureContainer(new ImpellerWebEssentialsServiceProviderFactory());
		return builder;
	}
}
