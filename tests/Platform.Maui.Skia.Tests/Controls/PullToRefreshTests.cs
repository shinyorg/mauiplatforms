using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Handlers;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>Pull to refresh moves the content down with the finger, holds it down while refreshing, then eases it back.</summary>
[Collection("Skia app")]
public class PullToRefreshTests
{
	static void Touch(SkiaRoot root, int kind, double y)
	{
		var p = new Point(200, y);
		if (kind == 0)
			root.OnPointerPressed(9, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
		else if (kind == 1)
			root.OnPointerMoved(9, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
		else
			root.OnPointerReleased(9, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
	}

	static void Animate(SkiaRoot root, Func<bool> until)
	{
		using var surface = SKSurface.Create(new SKImageInfo(400, 800));
		var deadline = DateTime.UtcNow.AddSeconds(3);
		do
		{
			root.RenderFrame(surface.Canvas);
			Thread.Sleep(8);
		}
		while (!until() && DateTime.UtcNow < deadline);
	}

	[Fact]
	public void ThePullPushesTheContentDownAndARefreshHoldsIt()
	{
		var stack = new VerticalStackLayout();
		for (var i = 0; i < 30; i++)
			stack.Add(new Rectangle { HeightRequest = 60, Fill = Colors.SteelBlue });
		var refreshes = 0;
		var refresh = new RefreshView { Content = new ScrollView { Content = stack } };
		refresh.Refreshing += (_, _) => refreshes++;
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = refresh }, 400, 800);
		var node = (SkiaRefreshView)refresh.Handler!.PlatformView!;

		// A short pull follows the finger (damped), then springs back.
		Touch(root, 0, 100);
		for (var i = 1; i <= 10; i++)
			Touch(root, 1, 100 + 8 * i);
		Assert.True(node.ContentHost.TranslationY is > 20 and < 72);
		Touch(root, 2, 180);
		Animate(root, () => node.ContentHost.TranslationY == 0);
		Assert.Equal(0, node.ContentHost.TranslationY);
		Assert.Equal(0, refreshes);

		// A long pull refreshes: the content stays down while it runs.
		Touch(root, 0, 100);
		for (var i = 1; i <= 10; i++)
			Touch(root, 1, 100 + 20 * i);
		Assert.True(node.ContentHost.TranslationY > 72);
		Touch(root, 2, 300);
		TestSkiaApplication.Settle(root);
		Assert.True(refresh.IsRefreshing);
		Assert.Equal(1, refreshes);
		Animate(root, () => node.ContentHost.TranslationY == 64);
		Assert.Equal(64, node.ContentHost.TranslationY);

		refresh.IsRefreshing = false;
		Animate(root, () => node.ContentHost.TranslationY == 0);
		Assert.Equal(0, node.ContentHost.TranslationY);
	}
}
