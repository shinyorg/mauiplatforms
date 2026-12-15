namespace Microsoft.Maui.Platform.Drawn;

/// <summary>
/// A window that can go full screen: the macOS full-screen space, iOS without the status bar and home indicator, the
/// browser's Fullscreen API. From <see cref="IDrawnHost.FullScreenWindow"/>.
/// </summary>
public interface IDrawnFullScreenWindow
{
	bool IsFullScreen { get; }

	void SetFullScreen(bool fullScreen);

	/// <summary>The window entered or left full screen, from the app or the system's UI (Esc, the green button).</summary>
	event EventHandler? FullScreenChanged;
}
