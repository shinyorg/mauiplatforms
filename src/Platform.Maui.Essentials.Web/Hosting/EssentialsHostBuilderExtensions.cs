using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.Authentication;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Essentials.Web.Accessibility;
using Microsoft.Maui.Essentials.Web.AppModel;
using Microsoft.Maui.Essentials.Web.Authentication;
using Microsoft.Maui.Essentials.Web.Communication;
using Microsoft.Maui.Essentials.Web.DataTransfer;
using Microsoft.Maui.Essentials.Web.Devices;
using Microsoft.Maui.Essentials.Web.Media;
using Microsoft.Maui.Essentials.Web.Networking;
using Microsoft.Maui.Essentials.Web.Sensors;
using Microsoft.Maui.Essentials.Web.Storage;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.Web;

public static class EssentialsHostBuilderExtensions
{
	/// <summary>
	/// The service key of the aria-live region <see cref="ISemanticScreenReader"/>, for a backend whose own screen reader
	/// falls back to it (<c>sp.GetKeyedService&lt;ISemanticScreenReader&gt;("Platform.Maui.Web.Essentials")</c>).
	/// </summary>
	public const string ScreenReaderFallbackKey = "Platform.Maui.Web.Essentials";

	/// <summary>
	/// Registers browser implementations of MAUI Essentials, for every browser backend: the DOM one
	/// (<c>UseMauiAppWeb</c>) and the drawn ones (Skia, Impeller, Maui.Graphics). Call it after the backend's
	/// <c>UseMauiApp…</c>. .NET MAUI bridges Essentials services registered in DI to their static facades
	/// (<c>Preferences.Default</c>, <c>Geolocation.Default</c>, …) when the app is built.
	/// </summary>
	/// <remarks>
	/// The library references no backend. Every service is registered with a factory, so nothing is activated by
	/// reflection. <see cref="IAppInfo"/> is not registered here: each backend's host registers its own. A backend can
	/// register its own <see cref="ISemanticScreenReader"/> first (the drawn backends announce through their
	/// accessibility mirror) and fall back to this library's live region, registered under
	/// <see cref="ScreenReaderFallbackKey"/>.
	/// As on the other third-party backends, the facades are available once the app is built: code that runs while
	/// the app configures services should use DI instead. A registration that captured a facade early
	/// (<c>builder.Services.AddSingleton(Preferences.Default)</c>) holds .NET MAUI's platform-neutral implementation,
	/// which throws; it is pointed at the browser implementation when the container is built.
	/// </remarks>
	public static MauiAppBuilder UseWebEssentials(this MauiAppBuilder builder)
	{
		var services = builder.Services;

		// App model (IAppInfo comes from the backend's host)
		services.TryAddSingleton<IVersionTracking>(static sp => new WebVersionTracking(sp.GetRequiredService<IPreferences>(), sp.GetRequiredService<IAppInfo>()));
		services.TryAddSingleton<IBrowser>(static _ => new WebBrowser());
		services.TryAddSingleton<ILauncher>(static _ => new WebLauncher());
		services.TryAddSingleton<IMap>(static sp => new WebMap(sp.GetRequiredService<IBrowser>()));
		services.TryAddSingleton<IAppActions>(static _ => new WebAppActions());
		// A popup (or redirect) back to WebAuthenticatorWeb.CallbackUrl, a page this package serves from the site root.
		services.TryAddSingleton<IWebAuthenticator>(static _ => new WebWebAuthenticator());

		// Devices
		services.TryAddSingleton<IDeviceInfo>(static _ => new WebDeviceInfo());
		services.TryAddSingleton<IDeviceDisplay>(static _ => new WebDeviceDisplay());
		services.TryAddSingleton<IBattery>(static _ => new WebBattery());
		services.TryAddSingleton<IVibration>(static _ => new WebVibration());
		services.TryAddSingleton<IHapticFeedback>(static _ => new WebHapticFeedback());
		services.TryAddSingleton<IFlashlight>(static _ => new WebFlashlight());

		// Storage
		services.TryAddSingleton<IPreferences>(static _ => new WebPreferences());
		services.TryAddSingleton<ISecureStorage>(static _ => new WebSecureStorage());
		services.TryAddSingleton<IFileSystem>(static _ => new WebFileSystem());
		services.TryAddSingleton<IFilePicker>(static _ => new WebFilePicker());

		// Networking, data transfer & communication
		services.TryAddSingleton<IConnectivity>(static _ => new WebConnectivity());
		services.TryAddSingleton<IClipboard>(static _ => new WebClipboard());
		services.TryAddSingleton<IShare>(static sp => new WebShare(sp.GetRequiredService<IClipboard>()));
		services.TryAddSingleton<IEmail>(static _ => new WebEmail());
		services.TryAddSingleton<IPhoneDialer>(static _ => new WebPhoneDialer());
		services.TryAddSingleton<ISms>(static _ => new WebSms());
		services.TryAddSingleton<IContacts>(static _ => new WebContacts());

		// Sensors & location
		services.TryAddSingleton<IGeolocation>(static _ => new WebGeolocation());
		services.TryAddSingleton<IGeocoding>(static _ => new WebGeocoding());
		services.TryAddSingleton<IAccelerometer>(static _ => new WebAccelerometer());
		services.TryAddSingleton<IGyroscope>(static _ => new WebGyroscope());
		services.TryAddSingleton<IMagnetometer>(static _ => new WebMagnetometer());
		services.TryAddSingleton<IOrientationSensor>(static _ => new WebOrientationSensor());
		services.TryAddSingleton<ICompass>(static _ => new WebCompass());
		services.TryAddSingleton<IBarometer>(static _ => new WebBarometer());

		// Media & accessibility
		services.TryAddSingleton<ITextToSpeech>(static _ => new WebTextToSpeech());
		services.TryAddSingleton<IMediaPicker>(static _ => new WebMediaPicker());
		services.TryAddSingleton<IScreenshot>(static _ => new WebScreenshot());
		// A visually hidden aria-live region. The drawn backends register their own screen reader first (it announces
		// through the window's accessibility mirror) and fall back to this one through the key.
		services.TryAddKeyedSingleton<ISemanticScreenReader>(ScreenReaderFallbackKey, static (_, _) => new WebSemanticScreenReader());
		services.TryAddSingleton<ISemanticScreenReader>(static sp => sp.GetRequiredKeyedService<ISemanticScreenReader>(ScreenReaderFallbackKey));

		// The factory's return type names the implementation, which TryAddEnumerable needs to tell initializers apart.
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IMauiInitializeService, EssentialsInitializer>(static _ => new EssentialsInitializer()));
		builder.ConfigureContainer(new WebEssentialsServiceProviderFactory());
		return builder;
	}
}
