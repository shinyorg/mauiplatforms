using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Platform;

/// <summary>
/// A view that arms something on a press without capturing it (a long press opening a context menu) hears when the
/// press ends, whoever captured it: a tap lifting, or a scroll view taking the drag over. Before, only the capture
/// heard, and a long-press menu on text in a scroll view opened mid-scroll.
/// </summary>
[Collection("Impeller app")]
public class PointerEndTests
{
	static void Touch(ImpellerRoot root, int kind, double y)
	{
		var p = new Point(200, y);
		if (kind == 0)
			root.OnPointerPressed(7, p, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, ImpellerKeyModifiers.None);
		else if (kind == 1)
			root.OnPointerMoved(7, p, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, ImpellerKeyModifiers.None);
		else
			root.OnPointerReleased(7, p, ImpellerPointerDevice.Touch, ImpellerPointerButtons.Primary, ImpellerKeyModifiers.None);
	}

	static ImpellerRoot ScrollingPage()
	{
		var stack = new VerticalStackLayout();
		for (var i = 0; i < 40; i++)
			stack.Add(new Rectangle { HeightRequest = 60, Fill = Colors.SteelBlue });
		// Taps handled above the rows: the press is captured by the stack, not the row under the finger.
		stack.GestureRecognizers.Add(new TapGestureRecognizer());
		return TestImpellerApplication.Instance.Open(() => new ContentPage { Content = new ScrollView { Content = stack } }, 400, 800);
	}

	[Fact]
	public void AScrollTakingTheDragOver_EndsThePress()
	{
		var root = ScrollingPage();
		var ended = 0;
		Touch(root, 0, 400);
		root.WatchPointerEnd(7, () => ended++);

		for (var i = 1; i <= 12; i++)
			Touch(root, 1, 400 - 10 * i);
		Assert.Equal(1, ended);

		// The finger lifting later doesn't tell it again.
		Touch(root, 2, 280);
		Assert.Equal(1, ended);
	}

	[Fact]
	public void ATap_EndsThePressOnRelease()
	{
		var root = ScrollingPage();
		var ended = 0;
		Touch(root, 0, 400);
		root.WatchPointerEnd(7, () => ended++);
		Assert.Equal(0, ended);

		Touch(root, 2, 400);
		Assert.Equal(1, ended);
	}

	[Fact]
	public void ACanceledPress_EndsIt()
	{
		var root = ScrollingPage();
		var ended = 0;
		Touch(root, 0, 400);
		root.WatchPointerEnd(7, () => ended++);

		root.OnPointerCanceled(7);
		Assert.Equal(1, ended);
	}

	[Fact]
	public void WatchingAPressAlreadyOver_EndsAtOnce()
	{
		var root = ScrollingPage();
		var ended = 0;
		root.WatchPointerEnd(7, () => ended++);
		Assert.Equal(1, ended);
	}
}
