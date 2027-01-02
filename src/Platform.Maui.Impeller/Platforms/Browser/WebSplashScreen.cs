using System.Runtime.Versioning;
using Microsoft.Maui.Platform.Impeller.Web.Interop;

namespace Microsoft.Maui.Platform.Impeller.Web;

/// <summary>
/// The splash screen shown while a Impeller web app loads: the app's <c>MauiSplashScreen</c> image, centred on its
/// <c>Color</c> (<c>DarkColor</c> in dark mode) at its <c>BaseSize</c>, as on the other platforms and in Platform.Maui.Web.
/// It appears before .NET downloads and, by default, fades out once MAUI's first frame is drawn.
/// <code>
/// // keep it up while the app loads its data
/// WebSplashScreen.KeepVisibleUntil(catalog.LoadAsync());
///
/// // or hide it yourself
/// WebSplashScreen.AutoHide = false;
/// ...
/// WebSplashScreen.Hide();
/// </code>
/// Restyle it with CSS on <c>#maui-splash</c> (its <c>--maui-splash-color</c> property is the background), or leave it
/// out with <c>&lt;MauiWebSplashScreen&gt;false&lt;/MauiWebSplashScreen&gt;</c> in the project.
/// </summary>
[SupportedOSPlatform("browser")]
public static class WebSplashScreen
{
	// WebAssembly runs .NET on the browser's one thread, so no locking.
	static readonly List<Task> Holds = new();
	static bool _moduleLoaded;
	static bool _frameDrawn;
	static bool _hideRequested;
	static bool _hidden;

	/// <summary>
	/// Whether the splash screen hides by itself once the first frame is drawn and every task passed to
	/// <see cref="KeepVisibleUntil"/> has finished. Defaults to true; set it to false before the first window is created
	/// (in <c>CreateMauiApp</c>, say) to hide it with <see cref="Hide"/> instead.
	/// </summary>
	public static bool AutoHide { get; set; } = true;

	/// <summary>Whether the splash screen has been hidden (or asked to hide).</summary>
	public static bool IsHidden => _hidden || _hideRequested;

	/// <summary>
	/// Keeps the splash screen up until <paramref name="task"/> finishes, as well as until the first frame is drawn.
	/// A task that fails or is cancelled ends the wait too. Has no effect once the splash screen is gone.
	/// </summary>
	public static void KeepVisibleUntil(Task task)
	{
		ArgumentNullException.ThrowIfNull(task);
		if (IsHidden)
			return;
		Holds.Add(task);
		if (_frameDrawn && AutoHide)
			HideWhenReady();
	}

	/// <summary>
	/// Hides the splash screen now (with its fade), whatever <see cref="AutoHide"/> and <see cref="KeepVisibleUntil"/>
	/// say. Called before the host has started, it hides the splash screen as soon as it can.
	/// </summary>
	public static void Hide()
	{
		_hideRequested = true;
		if (_moduleLoaded)
			HideCore();
	}

	/// <summary>maui-impeller-web.js is loaded: a <see cref="Hide"/> call made before this can now take effect.</summary>
	internal static void OnModuleLoaded()
	{
		_moduleLoaded = true;
		if (_hideRequested)
			HideCore();
	}

	/// <summary>The page drew a frame (called for every frame; only the first one counts).</summary>
	internal static void OnFrameDrawn()
	{
		if (_frameDrawn)
			return;
		_frameDrawn = true;
		if (AutoHide && !IsHidden)
			HideWhenReady();
	}

	static async void HideWhenReady()
	{
		// Every caller waits until no task is outstanding, so a task added while another is awaited is waited for too.
		while (Holds.Exists(t => !t.IsCompleted))
		{
			try
			{
				await Task.WhenAll(Holds.Where(t => !t.IsCompleted).ToArray());
			}
			catch (Exception ex)
			{
				ImpellerWebJs.Log($"[maui-impeller] A task the splash screen waited for failed: {ex.Message}");
			}
		}
		if (AutoHide)
			HideCore();
	}

	static void HideCore()
	{
		if (_hidden)
			return;
		_hidden = true;
		ImpellerWebJs.HideSplashScreen();
	}
}
