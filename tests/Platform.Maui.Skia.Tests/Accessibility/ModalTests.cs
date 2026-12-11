using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Handlers;
using iOSPage = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Page;
using UIModalPresentationStyle = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle;

namespace Platform.Maui.Skia.Tests.Accessibility;

/// <summary>
/// Full-window modal pages: a see-through one (transparent or translucent background, iOS OverFullScreen) shows the
/// page under it; an opaque one hides it, and the frame doesn't draw what it hides.
/// </summary>
[Collection("Skia app")]
public class ModalTests
{
	[Fact]
	public void TransparentOrTranslucentBackgroundsShowThePageBelow()
	{
		Assert.True(WindowHandler.ShowsPageBelow(new ContentPage { BackgroundColor = Colors.Transparent }));
		Assert.True(WindowHandler.ShowsPageBelow(new ContentPage { BackgroundColor = Color.FromRgba(0, 0, 0, 0.5) }));
		Assert.True(WindowHandler.ShowsPageBelow(new ContentPage { Background = new SolidColorBrush(Color.FromRgba(255, 255, 255, 0.3)) }));
		Assert.True(WindowHandler.ShowsPageBelow(new ContentPage
		{
			Background = new LinearGradientBrush([new GradientStop(Colors.Black, 0), new GradientStop(Colors.Transparent, 1)]),
		}));

		var overFullScreen = new ContentPage { BackgroundColor = Colors.White };
		overFullScreen.SetValue(iOSPage.ModalPresentationStyleProperty, UIModalPresentationStyle.OverFullScreen);
		Assert.True(WindowHandler.ShowsPageBelow(overFullScreen));
	}

	[Fact]
	public void OpaqueOrUnsetBackgroundsHideThePageBelow()
	{
		Assert.False(WindowHandler.ShowsPageBelow(new ContentPage()));
		Assert.False(WindowHandler.ShowsPageBelow(new ContentPage { BackgroundColor = Colors.White }));
		Assert.False(WindowHandler.ShowsPageBelow(new ContentPage { Background = new SolidColorBrush(Colors.Navy) }));
		// Background wins over BackgroundColor, as in the page's handler.
		Assert.False(WindowHandler.ShowsPageBelow(new ContentPage { BackgroundColor = Colors.Transparent, Background = new SolidColorBrush(Colors.Navy) }));
	}

	[Fact]
	public void FramesDrawThePageBelowOnlyWhenItShows()
	{
		var below = new ContentPage { Content = new Label { Text = "Below" } };
		var root = TestSkiaApplication.Instance.Open(() => below);
		var window = below.Window!;
		var belowNode = (SkiaView)below.Handler!.PlatformView!;
		bool Drawn(SkiaView node) => root.DrawnLayers().Any(layer => layer == node || layer.IsAncestorOf(node));
		Assert.True(Drawn(belowNode));

		var popup = new ContentPage { BackgroundColor = Colors.Transparent, Content = new BoxView { Color = Colors.Black, Opacity = 0.4 } };
		_ = window.Navigation.PushModalAsync(popup, false);
		TestSkiaApplication.Settle(root);
		var popupNode = (SkiaView)popup.Handler!.PlatformView!;
		Assert.True(Drawn(belowNode));
		Assert.True(Drawn(popupNode));

		var sheet = new ContentPage { Content = new Label { Text = "Opaque" } };
		_ = window.Navigation.PushModalAsync(sheet, false);
		TestSkiaApplication.Settle(root);
		Assert.False(Drawn(belowNode));
		Assert.False(Drawn(popupNode));
		Assert.True(Drawn((SkiaView)sheet.Handler!.PlatformView!));

		_ = window.Navigation.PopModalAsync(false);
		TestSkiaApplication.Settle(root);
		Assert.True(Drawn(belowNode));
		Assert.True(Drawn(popupNode));

		_ = window.Navigation.PopModalAsync(false);
		TestSkiaApplication.Settle(root);
		Assert.Equal(root.Children.Count, root.DrawnLayers().Count());
	}
}
