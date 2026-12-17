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
        builder.Services.TryAddSingleton<IAppInfo, AppInfoImplementation>();
        builder.Services.TryAddSingleton<IDeviceInfo, DeviceInfoImplementation>();
        builder.Services.TryAddSingleton<IConnectivity, ConnectivityImplementation>();
        builder.Services.TryAddSingleton<IDeviceDisplay, DeviceDisplayImplementation>();
        builder.Services.TryAddSingleton<IFileSystem, FileSystemImplementation>();
        builder.Services.TryAddSingleton<IPreferences, PreferencesImplementation>();
        builder.Services.TryAddSingleton<ISecureStorage, SecureStorageImplementation>();
        builder.Services.TryAddSingleton<ITextToSpeech, TextToSpeechImplementation>();
        builder.Services.TryAddSingleton<IClipboard, ClipboardImplementation>();
        builder.ConfigureEssentials();
        return builder;
    }
}
