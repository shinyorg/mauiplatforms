using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia.Handlers;
using Microsoft.Maui.Platform.Skia;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;
using iOSSwipe = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.SwipeView;
using AndroidSwipe = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.SwipeView;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>
/// SwipeTransitionMode: Reveal uncovers the items where they sit, Drag attaches them to the content's edge so they
/// slide in with it. MAUI reports Reveal off iOS and Android, so the iOS and Android platform-specifics are honored.
/// </summary>
[Collection("Skia app")]
public class SwipeTransitionTests
{
	const double Width = 400;

	static (SwipeView Swipe, SkiaSwipeView Node) Open(Action<SwipeView>? configure = null)
	{
		var swipe = new SwipeView
		{
			HeightRequest = 80,
			LeftItems = [new SwipeItem { Text = "A", BackgroundColor = Colors.Green }, new SwipeItem { Text = "B", BackgroundColor = Colors.Red }],
			RightItems = [new SwipeItem { Text = "C", BackgroundColor = Colors.Blue }],
			Content = new Label { Text = "Row" },
		};
		configure?.Invoke(swipe);
		TestSkiaApplication.Instance.Open(() => new ContentPage { Content = new VerticalStackLayout { Children = { swipe } } }, (int)Width, 300);
		return (swipe, (SkiaSwipeView)swipe.Handler!.PlatformView!);
	}

	[Fact]
	public void RevealIsTheDefaultAndUncoversItemsFromTheEdge()
	{
		var (_, node) = Open();
		Assert.Equal(SwipeTransitionMode.Reveal, node.TransitionMode);
		node.Offset = 30;
		var items = node.ItemBounds().ToList();
		Assert.Equal(0, items[0].Bounds.X, 3);
		Assert.Equal(80, items[1].Bounds.X, 3);
	}

	[Fact]
	public void DragFromTheiOSPlatformSpecificAttachesLeftItemsToTheContent()
	{
		var (_, node) = Open(s => iOSSwipe.SetSwipeTransitionMode(s, SwipeTransitionMode.Drag));
		Assert.Equal(SwipeTransitionMode.Drag, node.TransitionMode);
		node.Offset = 30;
		var items = node.ItemBounds().ToList();
		// The last left item ends at the content's left edge; the strip slides in with it.
		Assert.Equal(30, items[1].Bounds.Right, 3);
		Assert.Equal(-130, items[0].Bounds.X, 3);
	}

	[Fact]
	public void DragFromTheAndroidPlatformSpecificAttachesRightItemsToTheContent()
	{
		var (_, node) = Open(s => AndroidSwipe.SetSwipeTransitionMode(s, SwipeTransitionMode.Drag));
		node.Offset = -50;
		var item = node.ItemBounds().Single();
		Assert.Equal(Width - 50, item.Bounds.X, 3);
		Assert.Equal(80, item.Bounds.Width, 3);
	}

	[Fact]
	public void TheiOSPlatformSpecificWinsOverAndroids()
	{
		var (_, node) = Open(s =>
		{
			AndroidSwipe.SetSwipeTransitionMode(s, SwipeTransitionMode.Drag);
			iOSSwipe.SetSwipeTransitionMode(s, SwipeTransitionMode.Reveal);
		});
		Assert.Equal(SwipeTransitionMode.Reveal, node.TransitionMode);
	}

	[Fact]
	public void ChangingTheModeWhileShownTakesEffect()
	{
		var (swipe, node) = Open();
		iOSSwipe.SetSwipeTransitionMode(swipe, SwipeTransitionMode.Drag);
		Assert.Equal(SwipeTransitionMode.Drag, node.TransitionMode);
		node.Offset = 200;
		// Past the items' width they stretch to fill the strip, in both modes.
		var items = node.ItemBounds().ToList();
		Assert.Equal(0, items[0].Bounds.X, 3);
		Assert.Equal(200, items[1].Bounds.Right, 3);
	}

	static SKColor Pixel(Microsoft.Maui.Platform.Skia.SkiaRoot root, double x, double y)
	{
		using var image = root.Snapshot(1);
		using var bitmap = SKBitmap.FromImage(image);
		return bitmap.GetPixel((int)x, (int)y);
	}

	static bool IsGreen(SKColor c) => c.Green > 100 && c.Red < 120 && c.Blue < 140 && c.Green > c.Red + 40;

	static bool IsRed(SKColor c) => c.Red > 150 && c.Green < 80 && c.Blue < 80;

	[Fact]
	public void DragShowsTheItemNearestTheContentFirst()
	{
		// Reveal: 30 px in, the first item (green) is uncovered at the edge. Drag: the strip's last item (red) rides
		// against the content and is the one that shows.
		var reveal = Open();
		reveal.Node.Offset = 30;
		var y = reveal.Node.BoundsInRoot().Center.Y;
		Assert.True(IsGreen(Pixel(reveal.Node.Root!, 15, y)));

		var drag = Open(s => iOSSwipe.SetSwipeTransitionMode(s, SwipeTransitionMode.Drag));
		drag.Node.Offset = 30;
		var pixel = Pixel(drag.Node.Root!, 15, drag.Node.BoundsInRoot().Center.Y);
		Assert.True(IsRed(pixel), pixel.ToString());
	}
}
