using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Handlers;

namespace Shiny.Maui.Controls.Media.Impeller;

/// <summary>
/// The <see cref="MediaElement"/> as the backend's content view, plus real window fullscreen: when the element enters
/// its fullscreen mode (the drawn modal page carrying the same player) the window goes fullscreen too, where the host
/// can (<see cref="IImpellerFullScreenWindowHost"/>: the macOS full-screen space, iOS without status bar and home
/// indicator, the browser's Fullscreen API), and leaves it with the page. Leaving the window's fullscreen from the
/// system's UI (Esc, the green button, the browser's bar) closes the page as well. A window that was already
/// fullscreen stays so.
/// </summary>
public class ImpellerMediaElementHandler : ContentViewHandler
{
	MediaElement? _element;
	IImpellerFullScreenWindowHost? _host;

	protected override void ConnectHandler(ImpellerBorderView platformView)
	{
		base.ConnectHandler(platformView);
		if (VirtualView is MediaElement element)
		{
			_element = element;
			element.FullScreenChanged += OnFullScreenChanged;
		}
	}

	protected override void DisconnectHandler(ImpellerBorderView platformView)
	{
		if (_element is not null)
			_element.FullScreenChanged -= OnFullScreenChanged;
		_element = null;
		LeaveWindowFullScreen();
		base.DisconnectHandler(platformView);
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
		if (_host is not null || PlatformView?.Root?.Host is not IImpellerFullScreenWindowHost host || host.IsFullScreen)
			return;
		_host = host;
		host.FullScreenChanged += OnWindowFullScreenChanged;
		host.SetFullScreen(true);
	}

	void LeaveWindowFullScreen()
	{
		if (_host is not { } host)
			return;
		_host = null;
		host.FullScreenChanged -= OnWindowFullScreenChanged;
		host.SetFullScreen(false);
	}

	// The user left the window's fullscreen from the system's UI: close the modal page too.
	void OnWindowFullScreenChanged(object? sender, EventArgs e)
	{
		if (_host is not { IsFullScreen: false } host)
			return;
		_host = null;
		host.FullScreenChanged -= OnWindowFullScreenChanged;
		if (_element is { IsFullScreen: true } element)
			element.IsFullScreen = false;
	}
}
