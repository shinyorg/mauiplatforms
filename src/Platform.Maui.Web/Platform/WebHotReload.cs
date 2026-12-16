using Microsoft.Maui.Platform.HotReload;

[assembly: System.Reflection.Metadata.MetadataUpdateHandler(typeof(Microsoft.Maui.Platform.Web.WebHotReload))]

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// .NET Hot Reload on the web (DOM) backend. When an update is applied (dotnet watch in the browser), the backend
/// re-measures every view after MAUI's XAML hot reload has updated its pages, then raises <see cref="Applied"/>.
/// Nothing to set up, and nothing of it runs in Release: the runtime only calls it when it applies an update, and
/// trimming drops it with the handler attribute.
/// </summary>
public static class WebHotReload
{
	/// <summary>
	/// Raised on the UI thread after each update, with the updated types when the runtime gives them. Pages built in code
	/// don't run their constructors again by themselves: re-create what's showing here (or set <see cref="RestartOnUpdate"/>).
	/// </summary>
	public static event Action<Type[]?>? Applied
	{
		add => HotReloadCore.Applied += value;
		remove => HotReloadCore.Applied -= value;
	}

	/// <summary>
	/// Whether each update rebuilds every window's page from the app's <c>CreateWindow</c>, so constructors run again
	/// (navigation state is lost). Off by default; also turned on by the environment variable MAUI_HOTRELOAD_RESTART=1.
	/// </summary>
	public static bool RestartOnUpdate
	{
		get => HotReloadCore.RestartOnUpdate;
		set => HotReloadCore.RestartOnUpdate = value;
	}

	// The runtime's hot reload entry points (MetadataUpdateHandler).
	internal static void ClearCache(Type[]? updatedTypes)
	{
	}

	internal static void UpdateApplication(Type[]? updatedTypes)
		=> HotReloadCore.UpdateApplication("Web", updatedTypes, RefreshScene);

	// The DOM redraws itself: re-measuring the views is all it needs.
	static void RefreshScene()
	{
	}
}
