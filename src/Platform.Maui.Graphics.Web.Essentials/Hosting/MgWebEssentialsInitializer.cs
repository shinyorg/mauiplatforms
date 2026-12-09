using Microsoft.Maui.Essentials.MauiGraphics.Web.Interop;
using Microsoft.Maui.Hosting;

namespace Microsoft.Maui.Essentials.MauiGraphics.Web;

/// <summary>Starts loading the Essentials JavaScript module when the app is built, so async APIs rarely wait for it.</summary>
internal sealed class MgWebEssentialsInitializer : IMauiInitializeService
{
	public void Initialize(IServiceProvider services) => _ = EssentialsJs.EnsureLoadedAsync();
}
