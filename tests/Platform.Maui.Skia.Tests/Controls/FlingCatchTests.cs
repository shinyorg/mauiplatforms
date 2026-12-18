using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>
/// The touch that stops a gliding scroll view is the scroll view's alone, as on iOS and Android: the row under the
/// finger gets no tap from it (and no long press: a finger resting after stopping a flick opened a context menu).
/// </summary>
[Collection("Skia app")]
public class FlingCatchTests
{
	static void Touch(SkiaRoot root, int kind, double y, long id = 5)
	{
		var p = new Point(200, y);
		if (kind == 0)
			root.OnPointerPressed(id, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
		else if (kind == 1)
			root.OnPointerMoved(id, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
		else
			root.OnPointerReleased(id, p, SkiaPointerDevice.Touch, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
	}

	static void Frames(SkiaRoot root, int count)
	{
		using var surface = SKSurface.Create(new SKImageInfo(400, 800));
		for (var i = 0; i < count; i++)
		{
			root.RenderFrame(surface.Canvas);
			Thread.Sleep(8);
		}
	}

	static (SkiaRoot Root, SkiaScrollView Scroll, Func<int> Taps) List()
	{
		var taps = 0;
		var stack = new VerticalStackLayout();
		for (var i = 0; i < 200; i++)
		{
			var row = new Grid { HeightRequest = 60, Children = { new Rectangle { Fill = Colors.SteelBlue } } };
			var tap = new TapGestureRecognizer();
			tap.Tapped += (_, _) => taps++;
			row.GestureRecognizers.Add(tap);
			stack.Add(row);
		}
		var scroll = new ScrollView { Content = stack };
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = scroll }, 400, 800);
		return (root, (SkiaScrollView)scroll.Handler!.PlatformView!, () => taps);
	}

	[Fact]
	public void ATapOnAGlidingList_OnlyStopsIt()
	{
		var (root, node, taps) = List();

		// A flick: a quick drag up, let go while moving.
		Touch(root, 0, 600);
		for (var i = 1; i <= 8; i++)
		{
			Thread.Sleep(4);
			Touch(root, 1, 600 - 40 * i);
		}
		Touch(root, 2, 280);
		Frames(root, 6);
		var gliding = node.ScrollOffset.Y;
		Frames(root, 3);
		Assert.True(node.ScrollOffset.Y > gliding, "the list glides on after the flick");

		// A tap while it glides stops it, and isn't a tap on the row under the finger.
		Touch(root, 0, 400);
		var caught = node.ScrollOffset.Y;
		Touch(root, 2, 400);
		Frames(root, 6);
		Assert.Equal(caught, node.ScrollOffset.Y, 1);
		Assert.Equal(0, taps());

		// Once it's still, a tap is a tap.
		Touch(root, 0, 400);
		Touch(root, 2, 400);
		TestSkiaApplication.Settle(root);
		Assert.Equal(1, taps());
	}

	[Fact]
	public void ATapOnAStillList_IsATap()
	{
		var (root, _, taps) = List();
		Touch(root, 0, 400);
		Touch(root, 2, 400);
		TestSkiaApplication.Settle(root);
		Assert.Equal(1, taps());
	}
}
