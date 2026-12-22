// Compiled into each backend (Platform.Maui.Skia, .Impeller, .Graphics, .Web) as an internal type.
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.Swipe;

/// <summary>A SwipeView's transition mode as the backends honor it.</summary>
static class SwipeTransitions
{
	/// <summary>
	/// The view's own <see cref="ISwipeView.SwipeTransitionMode"/> when it isn't the default, else the iOS
	/// platform-specific, else the Android one. MAUI reports Reveal everywhere but iOS and Android, so apps set the mode
	/// through those platform-specifics; honoring them (iOS's first) gives the same row on every backend.
	/// </summary>
	public static SwipeTransitionMode Resolve(ISwipeView view)
	{
		if (view.SwipeTransitionMode != SwipeTransitionMode.Reveal || view is not BindableObject bindable)
			return view.SwipeTransitionMode;
		if (bindable.IsSet(Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.SwipeView.SwipeTransitionModeProperty))
			return Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.SwipeView.GetSwipeTransitionMode(bindable);
		if (bindable.IsSet(Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.SwipeView.SwipeTransitionModeProperty))
			return Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.SwipeView.GetSwipeTransitionMode(bindable);
		return SwipeTransitionMode.Reveal;
	}
}
