// Compiled into each backend (Platform.Maui.Skia, .Impeller, .Graphics, .Web) as an internal type; each backend's
// public XHotReload class is its MetadataUpdateHandler and passes in how it refreshes its own scene.
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.HotReload;

/// <summary>
/// What a backend does after .NET Hot Reload applies a change (dotnet watch, or an IDE in a Debug session): on the UI
/// thread, after MAUI's own XAML hot reload has updated its pages, it optionally rebuilds the windows' pages, re-measures
/// every view, has the backend redraw its scene, and raises <see cref="Applied"/>. Nothing here runs unless the runtime
/// applies an update; in a trimmed Release build the handler attribute is removed and this code with it.
/// </summary>
static class HotReloadCore
{
	/// <summary>Raised on the UI thread after each applied update, with the updated types when the runtime gives them.</summary>
	public static event Action<Type[]?>? Applied;

	/// <summary>Whether each update rebuilds every window's page from the app's CreateWindow, losing navigation state.</summary>
	public static bool RestartOnUpdate { get; set; } = Environment.GetEnvironmentVariable("MAUI_HOTRELOAD_RESTART") == "1";

	public static void UpdateApplication(string backend, Type[]? updatedTypes, Action refreshScene)
	{
		if (Application.Current is not { } app)
			return;
		// MAUI's XAML hot reload posts its page updates to the UI thread from its own handler, which may run after this
		// one: post twice so the refresh sees them.
		app.Dispatcher.Dispatch(() => app.Dispatcher.Dispatch(() => Refresh(backend, app, updatedTypes, refreshScene)));
	}

	static void Refresh(string backend, Application app, Type[]? updatedTypes, Action refreshScene)
	{
		try
		{
			if (RestartOnUpdate)
				RestartUi(app);
			foreach (var window in app.Windows)
				Invalidate(window);
			refreshScene();
			Console.WriteLine($"[{backend} hot reload] applied {updatedTypes?.Length ?? 0} updated type(s)");
			Applied?.Invoke(updatedTypes);
		}
		catch (Exception ex)
		{
			Console.WriteLine($"[{backend} hot reload] refresh failed: {ex}");
		}
	}

	/// <summary>Re-measures every view of the window: code that sizes or arranges them may have changed.</summary>
	static void Invalidate(IVisualTreeElement element)
	{
		if (element is IView view)
			view.InvalidateMeasure();
		foreach (var child in element.GetVisualChildren())
			Invalidate(child);
	}

	/// <summary>Gives each window the page a new window from the app's CreateWindow would have: constructors run again.</summary>
	static void RestartUi(Application app)
	{
		foreach (var window in app.Windows.ToArray())
		{
			var fresh = ((IApplication)app).CreateWindow(null) as Window;
			var page = fresh?.Page;
			if (fresh is not null && page is not null && !ReferenceEquals(fresh, window))
			{
				fresh.Page = null;
				window.Page = page;
			}
		}
	}
}
