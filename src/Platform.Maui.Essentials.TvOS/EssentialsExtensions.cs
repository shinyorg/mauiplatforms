using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Media;
using Microsoft.Maui.Networking;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.TvOS;

public static class EssentialsExtensions
{
    /// <summary>
    /// The tvOS implementations of MAUI Essentials. They're registered with the app's services, and MAUI's Essentials
    /// initializer (<see cref="EssentialsExtensions.ConfigureEssentials"/>) copies them into the static facades
    /// (<c>AppInfo.Current</c>, <c>Preferences.Default</c>, ...) when the app is built, so read those facades only after
    /// <c>Build()</c>. No reflection, so it's NativeAOT and trimming safe. An implementation the app registers first wins.
    /// </summary>
    public static MauiAppBuilder UseTvOSEssentials(this MauiAppBuilder builder)
    {
        builder.Services.TryAddSingleton<IAppInfo>(static _ => new AppInfoImplementation());
        builder.Services.TryAddSingleton<IDeviceInfo>(static _ => new DeviceInfoImplementation());
        builder.Services.TryAddSingleton<IConnectivity>(static _ => new ConnectivityImplementation());
        builder.Services.TryAddSingleton<IDeviceDisplay>(static _ => new DeviceDisplayImplementation());
        builder.Services.TryAddSingleton<IFileSystem>(static _ => new FileSystemImplementation());
        builder.Services.TryAddSingleton<IPreferences>(static _ => new PreferencesImplementation());
        builder.Services.TryAddSingleton<ISecureStorage>(static _ => new SecureStorageImplementation());
        builder.Services.TryAddSingleton<ITextToSpeech>(static _ => new TextToSpeechImplementation());
        builder.Services.TryAddSingleton<IClipboard>(static _ => new ClipboardImplementation());
        builder.ConfigureEssentials();
        return builder;
    }
}
