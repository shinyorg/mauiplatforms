using Foundation;
using UIKit;

namespace Microsoft.Maui.Platform.Skia.iOS;

/// <summary>
/// The Siri Remote (and game controllers' d-pads, which tvOS reports the same way) driving the drawn scene on tvOS. tvOS
/// has no pointer: the scene is navigated by focus. The arrows (clicks on the edges of the clickpad, or the d-pad) and
/// swipes on the touch surface move focus to the nearest view that way (<see cref="SkiaRoot.MoveFocus(SkiaFocusDirection)"/>),
/// Select presses the focused view (as Enter on a keyboard), Menu goes back (closes the top dialog or popup, then MAUI's
/// back navigation) and, with nothing to go back from, leaves the app for the home screen as tvOS apps do. A keyboard's
/// keys still go through <see cref="IosKeys"/>.
/// </summary>
static class TvRemote
{
	/// <summary>Offers the remote's presses (the ones that aren't keyboard keys) to the scene; true when it took them.</summary>
	public static bool Down(IosSkiaWindowHost host, NSSet<UIPress> presses)
	{
		if (host.Root is not { } root)
			return false;
		var types = presses.ToArray().Where(p => p.Key is null).Select(p => p.Type).ToList();
		return types.Count > 0 && types.Aggregate(true, (handled, type) => Down(host, root, type) && handled);
	}

	public static void Up(IosSkiaWindowHost host, NSSet<UIPress> presses)
	{
		if (host.Root is not { } root)
			return;
		if (presses.ToArray().Any(p => p.Key is null && p.Type == UIPressType.Select))
			root.OnKeyUp("Enter", SkiaKeyModifiers.None);
	}

	static bool Down(IosSkiaWindowHost host, SkiaRoot root, UIPressType type) => type switch
	{
		UIPressType.UpArrow => Move(root, SkiaFocusDirection.Up),
		UIPressType.DownArrow => Move(root, SkiaFocusDirection.Down),
		UIPressType.LeftArrow => Move(root, SkiaFocusDirection.Left),
		UIPressType.RightArrow => Move(root, SkiaFocusDirection.Right),
		UIPressType.Select => Select(host, root),
		UIPressType.Menu => host.GoBack(),
		_ => false,
	};

	/// <summary>A swipe on the remote's touch surface.</summary>
	public static void Swiped(IosSkiaWindowHost host, UISwipeGestureRecognizerDirection direction)
	{
		if (host.Root is not { } root)
			return;
		try
		{
			Move(root, direction switch
			{
				UISwipeGestureRecognizerDirection.Up => SkiaFocusDirection.Up,
				UISwipeGestureRecognizerDirection.Down => SkiaFocusDirection.Down,
				UISwipeGestureRecognizerDirection.Left => SkiaFocusDirection.Left,
				_ => SkiaFocusDirection.Right,
			});
		}
		catch (Exception ex)
		{
			SkiaDiagnostics.ReportUnhandled("remote", ex);
		}
	}

	/// <summary>
	/// An arrow goes to the focused view first, as a key: a slider or a stepper uses it, a list moves between its items.
	/// Only when nothing took it does focus move. Not a text field: its caret would keep focus in it (its text is edited
	/// in tvOS's full screen keyboard).
	/// </summary>
	static bool Move(SkiaRoot root, SkiaFocusDirection direction)
	{
		var key = direction switch
		{
			SkiaFocusDirection.Up => "ArrowUp",
			SkiaFocusDirection.Down => "ArrowDown",
			SkiaFocusDirection.Left => "ArrowLeft",
			_ => "ArrowRight",
		};
		if (root.FocusedView is { AcceptsTextInput: false } && root.OnKeyDown(key, SkiaKeyModifiers.None))
		{
			root.OnKeyUp(key, SkiaKeyModifiers.None);
			return true;
		}
		root.MoveFocus(direction);
		// Taken either way: an arrow with nowhere to go does nothing, rather than reaching UIKit.
		return true;
	}

	static bool Select(IosSkiaWindowHost host, SkiaRoot root)
	{
		if (root.FocusedView is null)
		{
			root.MoveFocus(SkiaFocusDirection.Down);
			return true;
		}
		if (root.IsTextInputFocused)
			host.BeginTextEditing();
		else
			root.OnKeyDown("Enter", SkiaKeyModifiers.None);
		return true;
	}
}
