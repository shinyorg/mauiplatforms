using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn;
using Microsoft.Maui.Platform.Drawn.Automation;
using Microsoft.Maui.Platform.Drawn.Impeller;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Drawn;

/// <summary>What automation (DevFlow) sees of a window: what shows, which views a tap reaches, and drawn menus.</summary>
[Collection("Impeller app")]
public class DrawnAutomationTests
{
	static IDrawnAutomation Automation => ImpellerDrawnPlatform.Instance.Automation!;

	[Fact]
	public void AViewInAHiddenContainer_IsNotShown_AndATapDoesNotReachIt()
	{
		var shown = new Label { Text = "Narrow" };
		var hidden = new Label { Text = "Wide" };
		var page = new ContentPage
		{
			Content = new Grid
			{
				Children =
				{
					new VerticalStackLayout { Children = { shown } },
					new VerticalStackLayout { IsVisible = false, Children = { hidden } },
				},
			},
		};
		TestImpellerApplication.Instance.Open(() => page, 400, 800);
		var window = Automation.WindowOf(shown)!;

		Assert.True(window.IsShown(shown));
		Assert.False(window.IsShown(hidden));
		Assert.True(window.Reaches(shown, new Point(5, 5)));
		Assert.False(window.Reaches(hidden, new Point(5, 5)));
	}

	[Fact]
	public void AViewScrolledOutOfItsScrollView_IsNotShown()
	{
		var stack = new VerticalStackLayout();
		var first = new Label { Text = "First", HeightRequest = 40 };
		stack.Add(first);
		for (var i = 0; i < 60; i++)
			stack.Add(new BoxView { HeightRequest = 40 });
		var last = new Label { Text = "Last", HeightRequest = 40 };
		stack.Add(last);
		var page = new ContentPage { Content = new ScrollView { HeightRequest = 400, VerticalOptions = LayoutOptions.Start, Content = stack } };
		TestImpellerApplication.Instance.Open(() => page, 400, 800);
		var window = Automation.WindowOf(first)!;

		Assert.True(window.IsShown(first));
		Assert.False(window.IsShown(last));
	}

	[Fact]
	public void ATransparentAncestor_HidesAView()
	{
		var label = new Label { Text = "Ghost" };
		var page = new ContentPage { Content = new VerticalStackLayout { Opacity = 0, Children = { label } } };
		TestImpellerApplication.Instance.Open(() => page, 400, 800);

		Assert.False(Automation.WindowOf(label)!.IsShown(label));
	}

	[Fact]
	public void AnOpenMenu_IsListed_AndItsItemsInvoked()
	{
		var label = new Label { Text = "Body" };
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = label }, 400, 800);
		var window = Automation.WindowOf(label)!;
		var picked = new List<string>();
		Assert.Empty(window.OpenMenus);

		ImpellerMenu.Show(root,
		[
			new ImpellerMenuEntry { Text = "Copy", Shortcut = "⌘C", Invoked = () => picked.Add("Copy") },
			ImpellerMenuEntry.Separator,
			new ImpellerMenuEntry { Text = "Paste", IsEnabled = false, Invoked = () => picked.Add("Paste") },
			new ImpellerMenuEntry { Text = "Move to", Children = [new ImpellerMenuEntry { Text = "Archive", Invoked = () => picked.Add("Archive") }] },
		], new Point(50, 50));

		var menu = Assert.Single(window.OpenMenus);
		Assert.Equal(["Copy", "", "Paste", "Move to"], menu.Items.Select(i => i.Text));
		Assert.True(menu.Items[1].IsSeparator);
		Assert.False(menu.Items[2].IsEnabled);
		Assert.Equal("⌘C", menu.Items[0].Shortcut);
		Assert.Equal("Archive", Assert.Single(menu.Items[3].Items!).Text);

		Assert.False(window.InvokeMenuItem(["Paste"]));
		Assert.False(window.InvokeMenuItem(["Nope"]));
		Assert.Empty(picked);
		Assert.Single(window.OpenMenus);

		Assert.True(window.InvokeMenuItem(["move to", "archive"]));
		Assert.Equal(["Archive"], picked);
		Assert.Empty(window.OpenMenus);
	}

	[Fact]
	public void Escape_ClosesAnOpenMenu()
	{
		var label = new Label { Text = "Body" };
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = label }, 400, 800);
		var window = Automation.WindowOf(label)!;
		ImpellerMenu.Show(root, [new ImpellerMenuEntry { Text = "Copy" }], new Point(50, 50));

		window.KeyDown("Escape", DrawnKeyModifiers.None, null);
		window.KeyUp("Escape", DrawnKeyModifiers.None, null);

		Assert.Empty(window.OpenMenus);
	}

	[Fact]
	public void Escape_ClosesTheMenu_BeforeTheAppSeesIt()
	{
		var label = new Label { Text = "Body" };
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = label }, 400, 800);
		var window = Automation.WindowOf(label)!;
		var appEscapes = 0;
		EventHandler<ImpellerKeyEventArgs> closePage = (_, e) =>
		{
			if (e.Key == "Escape")
			{
				appEscapes++;
				e.Handled = true;
			}
		};
		ImpellerRoot.PreviewKeyDown += closePage;
		try
		{
			ImpellerMenu.Show(root, [new ImpellerMenuEntry { Text = "Copy" }], new Point(50, 50));
			root.Focus(null);

			window.KeyDown("Escape", DrawnKeyModifiers.None, null);
			Assert.Empty(window.OpenMenus);
			Assert.Equal(0, appEscapes);

			window.KeyDown("Escape", DrawnKeyModifiers.None, null);
			Assert.Equal(1, appEscapes);
		}
		finally
		{
			ImpellerRoot.PreviewKeyDown -= closePage;
		}
	}

	[Fact]
	public void PointerExited_EndsHover()
	{
		var entered = 0;
		var exited = 0;
		var box = new BoxView { HeightRequest = 100 };
		var pointer = new PointerGestureRecognizer();
		pointer.PointerEntered += (_, _) => entered++;
		pointer.PointerExited += (_, _) => exited++;
		box.GestureRecognizers.Add(pointer);
		TestImpellerApplication.Instance.Open(() => new ContentPage { Content = new VerticalStackLayout { Children = { box } } }, 400, 800);
		var window = Automation.WindowOf(box)!;

		window.PointerMoved(1, new Point(20, 20), DrawnPointerDevice.Mouse, DrawnPointerButtons.None, DrawnKeyModifiers.None);
		Assert.Equal(1, entered);
		window.PointerExited();
		Assert.Equal(1, exited);
	}
}
