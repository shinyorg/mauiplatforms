using Microsoft.Maui.Controls;
using iOS = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Android = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace Microsoft.Maui.Platform.Web.Tests;

/// <summary>
/// MAUI's ISwipeView.SwipeTransitionMode is always Reveal off iOS and Android, so the web SwipeView reads the iOS and
/// Android platform-specifics that apps set.
/// </summary>
public class SwipeTransitionModeTests
{
	[Fact]
	public void RevealByDefault()
		=> Assert.Equal(SwipeTransitionMode.Reveal, Handlers.SwipeViewHandler.TransitionMode(new SwipeView()));

	[Fact]
	public void TheIosPlatformSpecificIsHonored()
	{
		var view = new SwipeView();
		iOS.SwipeView.SetSwipeTransitionMode(view, SwipeTransitionMode.Drag);
		Assert.Equal(SwipeTransitionMode.Drag, Handlers.SwipeViewHandler.TransitionMode(view));
	}

	[Fact]
	public void TheAndroidPlatformSpecificIsHonored()
	{
		var view = new SwipeView();
		Android.SwipeView.SetSwipeTransitionMode(view, SwipeTransitionMode.Drag);
		Assert.Equal(SwipeTransitionMode.Drag, Handlers.SwipeViewHandler.TransitionMode(view));
	}

	[Fact]
	public void TheIosPlatformSpecificComesFirst()
	{
		var view = new SwipeView();
		iOS.SwipeView.SetSwipeTransitionMode(view, SwipeTransitionMode.Reveal);
		Android.SwipeView.SetSwipeTransitionMode(view, SwipeTransitionMode.Drag);
		Assert.Equal(SwipeTransitionMode.Reveal, Handlers.SwipeViewHandler.TransitionMode(view));
	}

	[Fact]
	public void ChangesReachTheHandler()
		=> Assert.Contains(nameof(ISwipeView.SwipeTransitionMode), Handlers.SwipeViewHandler.Mapper.GetKeys());
}
