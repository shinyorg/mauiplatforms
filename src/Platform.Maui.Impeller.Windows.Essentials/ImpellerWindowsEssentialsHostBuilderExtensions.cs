using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.Accessibility;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Hosting;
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
	/// from the host. MediaPicker reports no capture and throws FeatureNotSupportedException when asked to pick.
	/// Services without an implementation here (sensors, geolocation, file picker, text to speech, share) keep .NET
	/// MAUI's platform-neutral one, which throws when used.
	/// </remarks>
	public static MauiAppBuilder UseImpellerWindowsEssentials(this MauiAppBuilder builder)
	{
		var services = builder.Services;

		// App model
		services.TryAddSingleton<IVersionTracking>(static sp => new WindowsVersionTracking(sp.GetRequiredService<IPreferences>(), sp.GetRequiredService<IAppInfo>()));
		services.TryAddSingleton<IBrowser>(static _ => new BrowserImplementation());
		services.TryAddSingleton<ILauncher>(static _ => new LauncherImplementation());
		services.TryAddSingleton<IMap>(static _ => new MapImplementation());

		// Devices
		services.TryAddSingleton<IDeviceInfo>(static _ => new DeviceInfoImplementation());
		services.TryAddSingleton<IDeviceDisplay>(static _ => new DeviceDisplayImplementation());
		services.TryAddSingleton<IBattery>(static _ => new BatteryImplementation());
		services.TryAddSingleton<IVibration>(static _ => new VibrationImplementation());
		services.TryAddSingleton<IHapticFeedback>(static _ => new HapticFeedbackImplementation());
		services.TryAddSingleton<Microsoft.Maui.Media.IMediaPicker>(static _ => new MediaPickerImplementation());

		// Storage
		services.TryAddSingleton<IPreferences>(static sp => new PreferencesImplementation(WindowsAppPaths.Data(sp.GetRequiredService<IAppInfo>())));
		services.TryAddSingleton<ISecureStorage>(static sp => new SecureStorageImplementation(WindowsAppPaths.Data(sp.GetRequiredService<IAppInfo>())));
		services.TryAddSingleton<IFileSystem>(static sp => new FileSystemImplementation(sp.GetRequiredService<IAppInfo>()));

		// Networking, data transfer & communication
		services.TryAddSingleton<IConnectivity>(static _ => new ConnectivityImplementation());
		services.TryAddSingleton<IClipboard>(static _ => new ClipboardImplementation());
		services.TryAddSingleton<IEmail>(static _ => new EmailImplementation());
		services.TryAddSingleton<IPhoneDialer>(static _ => new PhoneDialerImplementation());
		services.TryAddSingleton<ISms>(static _ => new SmsImplementation());

		// Accessibility
		// A window's accessibility bridge takes announcements first (none on Windows yet: the UIA wave raises a
		// NotificationEvent), then this stub.
		services.TryAddSingleton<ISemanticScreenReader>(static _ => new Microsoft.Maui.Platform.Impeller.ImpellerSemanticScreenReader(new SemanticScreenReaderImplementation()));

		builder.ConfigureContainer(new WindowsEssentialsServiceProviderFactory());
		return builder;
	}
}
