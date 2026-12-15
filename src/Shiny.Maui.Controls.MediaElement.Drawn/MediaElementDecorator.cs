using Microsoft.Maui.Platform.Drawn;

namespace Shiny.Maui.Controls.Media.Drawn;

/// <summary>
/// Real window fullscreen for the <see cref="MediaElement"/>: when the element enters its fullscreen mode (the drawn
/// modal page carrying the same player) the window goes fullscreen too, where the host can
/// (<see cref="IDrawnHost.FullScreenWindow"/>: the macOS full-screen space, iOS without status bar and home indicator,
/// the browser's Fullscreen API), and leaves it with the page. Leaving the window's fullscreen from the system's UI
/// (Esc, the green button, the browser's bar) closes the page as well. A window that was already fullscreen stays so.
/// </summary>
public sealed class MediaElementDecorator : DrawnDecorator
{
	MediaElement? _element;
	IDrawnFullScreenWindow? _window;

	protected override void OnAttached()
	{
		base.OnAttached();
		_element = (MediaElement)VirtualView;
		_element.FullScreenChanged += OnFullScreenChanged;
	}

	protected override void OnDetached()
	{
		if (_element is not null)
			_element.FullScreenChanged -= OnFullScreenChanged;
		_element = null;
		LeaveWindowFullScreen();
		base.OnDetached();
	}

	void OnFullScreenChanged(object? sender, bool fullScreen)
	{
		if (fullScreen)
			EnterWindowFullScreen();
		else
			LeaveWindowFullScreen();
	}

	void EnterWindowFullScreen()
	{
		if (_window is not null || !IsAttached || Host.FullScreenWindow is not { IsFullScreen: false } window)
			return;
		_window = window;
		window.FullScreenChanged += OnWindowFullScreenChanged;
		window.SetFullScreen(true);
	}

	void LeaveWindowFullScreen()
	{
		if (_window is not { } window)
			return;
		_window = null;
		window.FullScreenChanged -= OnWindowFullScreenChanged;
		window.SetFullScreen(false);
	}

	// The user left the window's fullscreen from the system's UI: close the modal page too.
	void OnWindowFullScreenChanged(object? sender, EventArgs e)
	{
		if (_window is not { IsFullScreen: false } window)
			return;
		_window = null;
		window.FullScreenChanged -= OnWindowFullScreenChanged;
		if (_element is { IsFullScreen: true } element)
			element.IsFullScreen = false;
	}
}
