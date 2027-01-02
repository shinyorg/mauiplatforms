// Compiled into each drawn backend's browser host (Platform.Maui.Skia, .Impeller and .Graphics, in their net11.0-browser builds). The host
// hands it what differs between backends: its JavaScript calls, how to send Escape to its root and how its
// FlyoutPageHandler tells a split flyout from a popover one.
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.Drawn.Web;

/// <summary>
/// Connects the browser's Back button (and the back gesture of mobile browsers) to MAUI navigation in a drawn app, so
/// Back steps back through the app instead of leaving the page. Forward is ignored.
/// </summary>
/// <remarks>
/// <para>
/// The window's "depth" is how many steps Back can take inside it: modal pages, pages pushed on a NavigationPage or a
/// Shell section, and an open popover flyout. The page's JavaScript keeps one browser history entry per step. Browser
/// Back does what Android's Back button does on the drawn hosts there: Escape goes to the window first (an open popup,
/// picker or flyout closes), and otherwise <see cref="IWindow.BackButtonClicked"/> runs, so the top modal pops,
/// NavigationPage and Shell pop, and pages that override <c>OnBackButtonPressed</c> handle it first. In-app back (the
/// navigation bar's back button, <c>PopAsync</c>) removes the matching entries. Back on the root page leaves the site.
/// </para>
/// <para>
/// Forward never moves the app: the page steps straight back to the entry that matches where the app is.
/// </para>
/// </remarks>
internal sealed class DrawnBrowserHistory(
	Func<IWindow?> window,
	Func<bool> escape,
	Func<FlyoutPage, bool> isSplit,
	Action<int> sync)
{
	int _reported = -1;
	bool _handlingBack;
	int _pendingBackSteps;

	/// <summary>A frame was drawn: what Back would do may have changed. Tells the page only when the depth did.</summary>
	public void Update()
	{
		if (_handlingBack || window() is not Window current)
			return;
		Report(Depth(current));
	}

	void Report(int depth)
	{
		if (depth == _reported)
			return;
		_reported = depth;
		sync(depth);
	}

	/// <summary>How many steps Back can take inside <paramref name="current"/>.</summary>
	int Depth(Window current)
	{
		var depth = Depth(current.Page);
		foreach (var modal in current.Navigation.ModalStack)
			depth += 1 + Depth(modal);
		return depth;
	}

	int Depth(Page? page)
	{
		var depth = 0;
		for (; page is not null; page = Visible(page))
		{
			if (IsPopoverFlyoutOpen(page))
				depth++;
			switch (page)
			{
				case NavigationPage navigation:
					depth += Math.Max(0, navigation.Navigation.NavigationStack.Count - 1);
					break;
				case Shell shell:
					depth += Math.Max(0, (shell.CurrentItem?.CurrentItem?.Stack.Count ?? 1) - 1);
					break;
			}
		}
		return depth;
	}

	/// <summary>The page shown inside <paramref name="page"/>, if it hosts one.</summary>
	static Page? Visible(Page page) => page switch
	{
		NavigationPage navigation => navigation.CurrentPage,
		FlyoutPage flyout => flyout.Detail,
		TabbedPage tabbed => tabbed.CurrentPage,
		_ => null,
	};

	bool IsPopoverFlyoutOpen(Page page) => page switch
	{
		FlyoutPage flyout => flyout.IsPresented && !isSplit(flyout),
		Shell shell => shell.FlyoutIsPresented && shell.FlyoutBehavior == FlyoutBehavior.Flyout,
		_ => false,
	};

	/// <summary>Browser Back moved <paramref name="steps"/> entries back; take that many steps back in the app.</summary>
	/// <remarks>
	/// Steps run one at a time: a quick second Back must wait for the first one's page to finish popping, or it would
	/// reach the page that's on its way out and be lost.
	/// </remarks>
	public async void OnBrowserBack(int steps)
	{
		_pendingBackSteps += steps;
		if (_handlingBack)
			return;

		_handlingBack = true;
		// The page already counts the app at the shallower depth.
		_reported = -1;
		try
		{
			while (_pendingBackSteps > 0 && window() is Window current)
			{
				_pendingBackSteps--;
				var before = Depth(current);
				if (!GoBack(current))
					break;
				// Pops land after their animation. A page that handled Back itself (a wizard step) or an Escape that
				// closed a popup leaves the depth alone; stop waiting after a moment and let the sync put its entry back.
				for (var wait = 0; wait < 15 && Depth(current) >= before; wait++)
					await Task.Delay(50);
			}
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-drawn] Browser back failed: {ex}");
		}
		finally
		{
			_pendingBackSteps = 0;
			_handlingBack = false;
			if (window() is Window current)
				Report(Depth(current));
		}
	}

	/// <summary>One step of Back, as the drawn Android hosts take it. False when there was nothing to go back from.</summary>
	bool GoBack(Window current)
	{
		if (escape())
			return true;
		return ((IWindow)current).BackButtonClicked();
	}
}
