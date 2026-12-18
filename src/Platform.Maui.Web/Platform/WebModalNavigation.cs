using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// Presents modal pages (<c>Navigation.PushModalAsync</c>) in the window's <see cref="WebWindow"/>. .NET MAUI keeps the
/// modal stack and the page lifecycle events; this shows and removes the pages, animated as on iOS and Android, and
/// <c>PushModalAsync</c>/<c>PopModalAsync</c> complete once the animation has ended.
/// </summary>
internal sealed class WebModalNavigationFactory : IModalNavigationPlatformFactory
{
	public IModalNavigationPlatform? CreateModalNavigationPlatform(IModalNavigationHost host) => new WebModalNavigation(host);
}

internal sealed class WebModalNavigation(IModalNavigationHost host) : IModalNavigationPlatform
{
	// The window this instance presented into, captured while it is live: Dispose must not depend on the MauiContext.
	WebWindow? _window;
	readonly List<Page> _presented = new();

	WebWindow? Window => host.Window.Handler?.PlatformView as WebWindow;

	public bool IsReady => host.IsWindowReady && Window is not null;

	public Task PushModalAsync(Page modal, bool animated)
	{
		var window = Window ?? throw new InvalidOperationException("The window has no WebWindow to present the modal in.");
		_window = window;
		var platformPage = (WebElement)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(modal, host.MauiContext);
		_presented.Add(modal);
		return window.PushModalAsync(modal, platformPage, animated && !host.IsBatchPushing);
	}

	public Task PopModalAsync(Page modal, bool animated)
	{
		// Idempotent: a modal that is already gone completes at once.
		_presented.Remove(modal);
		return (Window ?? _window)?.PopModalAsync(modal, animated && !host.IsBatchPopping) ?? Task.CompletedTask;
	}

	public void PageAttached()
	{
	}

	public void Dispose()
	{
		// .NET MAUI doesn't pop the modals still shown when the window goes away or gets a new handler.
		if (_window is { } window)
		{
			foreach (var modal in _presented.ToArray())
				window.PopModal(modal);
		}
		_presented.Clear();
		_window = null;
	}
}
