using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Handlers;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>
/// Motion that reveals rather than pops: a SwipeView's items are uncovered as its content slides, and a push or pop
/// keeps both pages drawn while the new one slides over (or the old one slides off).
/// </summary>
[Collection("Skia app")]
public class NavigationMotionTests
{
	static SKColor Pixel(SkiaRoot root, double x, double y)
	{
		using var image = root.Snapshot(1);
		using var bitmap = SKBitmap.FromImage(image);
		return bitmap.GetPixel((int)x, (int)y);
	}

	static bool IsGreen(SKColor c) => c.Green > 100 && c.Red < 120 && c.Blue < 140 && c.Green > c.Red + 40;

	static bool IsRed(SKColor c) => c.Red > 150 && c.Green < 80 && c.Blue < 80;

	[Fact]
	public void SwipeItemsAreUncoveredAsTheContentSlides()
	{
		var swipe = new SwipeView
		{
			HeightRequest = 80,
			LeftItems = [new SwipeItem { Text = "", BackgroundColor = Colors.Green }],
			// No background: the items behind it would show whole if they weren't clipped to the revealed strip.
			Content = new Border { Stroke = Colors.Blue, StrokeThickness = 1, Content = new Label { Text = "Card" } },
		};
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = new VerticalStackLayout { Children = { swipe } } }, 400, 300);
		var node = (SkiaSwipeView)swipe.Handler!.PlatformView!;
		var y = node.BoundsInRoot().Center.Y;

		node.Offset = 30;
		Assert.True(IsGreen(Pixel(root, 15, y)));
		Assert.False(IsGreen(Pixel(root, 60, y)));

		node.Offset = 80;
		Assert.True(IsGreen(Pixel(root, 60, y)));

		node.Offset = 0;
		Assert.False(IsGreen(Pixel(root, 15, y)));
	}

	[Fact]
	public void PushAndPopSlideBothPagesOnTheCupertinoStack()
	{
		var style = SkiaPageHost.DefaultStyle;
		SkiaPageHost.DefaultStyle = SkiaPageTransitionStyle.Cupertino;
		try
		{
			var first = new ContentPage { BackgroundColor = Colors.Red, Title = "First" };
			var navigation = new NavigationPage(first);
			var root = TestSkiaApplication.Instance.Open(() => navigation, 400, 600);
			var host = ((SkiaNavigationView)navigation.Handler!.PlatformView!).PageHost;
			var firstNode = (SkiaView)first.Handler!.PlatformView!;
			var y = host.BoundsInRoot().Center.Y;

			// A page without a background, pushed over a red one.
			var second = new ContentPage { Title = "Second", Content = new Label { Text = "Second" } };
			_ = navigation.PushAsync(second, true);
			TestSkiaApplication.Settle(root);
			var secondNode = (SkiaView)second.Handler!.PlatformView!;
			Assert.True(host.IsTransitioning);
			Assert.Contains(firstNode, host.Children);
			Assert.Equal(secondNode, host.Children[^1]);
			Assert.True(firstNode.Semantics.IsExcluded);
			// Taps wait for the transition.
			Assert.Equal(host, root.HitTestWindow(new Point(200, y)));

			host.Seek(0.5);
			// The first page shows (dimmed) on the left; the second covers the right, hiding the red under it.
			Assert.True(IsRed(Pixel(root, 10, y)));
			Assert.False(IsRed(Pixel(root, 390, y)));
			Assert.True(secondNode.TranslationX > 0 && secondNode.TranslationX < 400);
			Assert.True(firstNode.TranslationX < 0);

			host.Finish();
			Assert.False(host.IsTransitioning);
			Assert.DoesNotContain(firstNode, host.Children);
			Assert.Equal(0, secondNode.TranslationX);
			Assert.Equal(0, firstNode.TranslationX);
			Assert.False(firstNode.Semantics.IsExcluded);
			Assert.False(IsRed(Pixel(root, 10, y)));

			// Back: the second page slides off to the right over the first.
			_ = navigation.PopAsync(true);
			TestSkiaApplication.Settle(root);
			Assert.True(host.IsTransitioning);
			Assert.Equal(firstNode, host.Children[0]);
			Assert.Equal(secondNode, host.Children[^1]);
			host.Seek(0.5);
			Assert.True(IsRed(Pixel(root, 10, y)));
			Assert.False(IsRed(Pixel(root, 390, y)));

			host.Finish();
			Assert.Equal([firstNode], host.Children);
			Assert.True(IsRed(Pixel(root, 390, y)));
		}
		finally
		{
			SkiaPageHost.DefaultStyle = style;
		}
	}

	[Fact]
	public void UnanimatedNavigationSwapsAtOnce()
	{
		var first = new ContentPage();
		var navigation = new NavigationPage(first);
		var root = TestSkiaApplication.Instance.Open(() => navigation, 400, 600);
		var host = ((SkiaNavigationView)navigation.Handler!.PlatformView!).PageHost;

		var second = new ContentPage();
		_ = navigation.PushAsync(second, false);
		TestSkiaApplication.Settle(root);
		Assert.False(host.IsTransitioning);
		Assert.Equal([(SkiaView)second.Handler!.PlatformView!], host.Children);
	}

	[Fact]
	public void ShellPushesAndPopsWithinASection()
	{
		var style = SkiaPageHost.DefaultStyle;
		SkiaPageHost.DefaultStyle = SkiaPageTransitionStyle.Material;
		try
		{
			var home = new ContentPage { Title = "Home" };
			var shell = new Microsoft.Maui.Controls.Shell { Items = { new ShellContent { Content = home } } };
			var root = TestSkiaApplication.Instance.Open(() => shell, 400, 600);
			var host = ((SkiaShellView)shell.Handler!.PlatformView!).PageHost;
			var homeNode = (SkiaView)home.Handler!.PlatformView!;

			var detail = new ContentPage { Title = "Detail" };
			_ = shell.Navigation.PushAsync(detail, true);
			TestSkiaApplication.Settle(root);
			Assert.True(host.IsTransitioning);
			Assert.Contains(homeNode, host.Children);
			var detailNode = (SkiaView)detail.Handler!.PlatformView!;
			host.Seek(0.15);
			// Material's shared axis: the leaving page fades out first, both move the same way.
			Assert.True(homeNode.Opacity is > 0 and < 1);
			Assert.Equal(0, detailNode.Opacity);
			Assert.True(homeNode.TranslationX < 0 && detailNode.TranslationX > 0);
			host.Finish();
			Assert.Equal([detailNode], host.Children);
			Assert.Equal(1, detailNode.Opacity);

			_ = shell.Navigation.PopAsync(true);
			TestSkiaApplication.Settle(root);
			Assert.True(host.IsTransitioning);
			host.Finish();
			Assert.Equal([homeNode], host.Children);
		}
		finally
		{
			SkiaPageHost.DefaultStyle = style;
		}
	}
}
