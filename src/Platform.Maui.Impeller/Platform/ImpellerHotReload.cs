using Microsoft.Maui.Platform.HotReload;

[assembly: System.Reflection.Metadata.MetadataUpdateHandler(typeof(Microsoft.Maui.Platform.Impeller.ImpellerHotReload))]

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// .NET Hot Reload on the Impeller backend. When an update is applied (dotnet watch, or an IDE in a Debug session), the
/// backend re-measures every view, re-records every drawing and redraws each window, after MAUI's XAML hot reload has
/// updated its pages; then it raises <see cref="Applied"/>. Nothing to set up, and nothing of it runs in Release: the
/// runtime only calls it when it applies an update, and trimming drops it with the handler attribute.
/// </summary>
public static class ImpellerHotReload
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
		=> HotReloadCore.UpdateApplication("Impeller", updatedTypes, RefreshScene);

	static void RefreshScene()
	{
		if (IPlatformApplication.Current is ImpellerMauiApplication app)
		{
			foreach (var root in app.Roots)
				root.DropRecordedPictures();
		}
	}
}
