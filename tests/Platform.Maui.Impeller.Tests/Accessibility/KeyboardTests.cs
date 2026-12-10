using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Handlers;
using SampleImpeller.Pages;

namespace Platform.Maui.Impeller.Tests.Accessibility;

/// <summary>Keyboard-only use: Tab order, roving arrows in groups, Escape and focus restore, Enter on tap views.</summary>
[Collection("Impeller app")]
public class KeyboardTests
{
	static (ImpellerRoot Root, ImpellerView Content) Scene()
	{
		var host = new TestWindowHost(400, 600);
		var root = new ImpellerRoot(host);
		host.Attach(root);
		root.OnHostResized();
		var content = new ImpellerView();
		root.SetContent(content, null);
		return (root, content);
	}

	static ImpellerButtonView Button(ImpellerView parent, string text, double y)
	{
		var button = new ImpellerButtonView { Text = text };
		parent.Add(button);
		button.Frame = new Rect(0, y, 100, 30);
		return button;
	}

	static string Tab(ImpellerRoot root, bool back = false)
	{
		root.OnKeyDown("Tab", back ? ImpellerKeyModifiers.Shift : ImpellerKeyModifiers.None);
		return (root.FocusedView as ImpellerButtonView)?.Text ?? root.FocusedView?.ToString() ?? "(none)";
	}

	[Fact]
	public void TabFollowsTabIndexThenReadingOrderAndSkipsNonStops()
	{
		var (root, content) = Scene();
		var third = Button(content, "Third", 0);
		var first = Button(content, "First", 40);
		var second = Button(content, "Second", 80);
		var skipped = Button(content, "Skipped", 120);
		var plain = Button(content, "Plain", 160);
		third.TabIndex = 3;
		first.TabIndex = 1;
		second.TabIndex = 2;
		skipped.IsTabStop = false;
		plain.TabIndex = 3;
		root.UpdateLayout();
		Assert.Equal(["First", "Second", "Third", "Plain", "First"], new[] { Tab(root), Tab(root), Tab(root), Tab(root), Tab(root) });
		Assert.Equal("Plain", Tab(root, back: true));
		Assert.True(root.ShowFocusRings);
	}

	[Fact]
	public void ArrowKeysMoveAndCheckInsideARadioGroupWhichIsOneTabStop()
	{
		var (root, content) = Scene();
		var before = Button(content, "Before", 0);
		var group = new ImpellerView();
		content.Add(group);
		group.Frame = new Rect(0, 40, 300, 40);
		var radios = new[] { "Small", "Medium", "Large" }.Select((t, i) =>
		{
			var radio = new ImpellerRadioButtonView { Text = t, IsChecked = i == 1 };
			group.Add(radio);
			radio.Frame = new Rect(i * 100, 0, 100, 40);
			return radio;
		}).ToArray();
		var after = Button(content, "After", 100);
		root.UpdateLayout();
		root.Focus(before);
		root.OnKeyDown("Tab", ImpellerKeyModifiers.None);
		Assert.Same(radios[1], root.FocusedView);
		root.OnKeyDown("Tab", ImpellerKeyModifiers.None);
		Assert.Same(after, root.FocusedView);
		root.Focus(radios[1]);
		Assert.True(root.OnKeyDown("ArrowRight", ImpellerKeyModifiers.None));
		Assert.Same(radios[2], root.FocusedView);
		Assert.True(root.OnKeyDown("Home", ImpellerKeyModifiers.None));
		Assert.Same(radios[0], root.FocusedView);
	}

	[Fact]
	public void EscapeClosesTheDialogAndFocusGoesBack()
	{
		var (root, content) = Scene();
		var opener = Button(content, "Open", 0);
		root.UpdateLayout();
		root.Focus(opener);
		object? result = "pending";
		ImpellerDialog.Show(root, "Title", null, [("Cancel", false), ("OK", true)], null, r => result = r);
		root.UpdateLayout();
		Assert.NotSame(opener, root.FocusedView);
		// The dialog traps Tab.
		for (var i = 0; i < 4; i++)
		{
			root.OnKeyDown("Tab", ImpellerKeyModifiers.None);
			Assert.True(root.FocusedView is ImpellerButtonView { Text: "Cancel" or "OK" });
		}
		Assert.True(root.OnKeyDown("Escape", ImpellerKeyModifiers.None));
		Assert.Equal(false, result);
		Assert.Same(opener, root.FocusedView);
	}

	[Fact]
	public void EnterAndSpaceTapAViewWithATapGesture()
	{
		var (root, content) = Scene();
		var card = new ImpellerView();
		content.Add(card);
		card.Frame = new Rect(0, 0, 200, 60);
		var taps = 0;
		card.Semantics.ActivatesOnTap = true;
		card.Semantics.Tap = () => ++taps > 0;
		card.IsFocusable = true;
		root.UpdateLayout();
		root.OnKeyDown("Tab", ImpellerKeyModifiers.None);
		Assert.Same(card, root.FocusedView);
		root.OnKeyDown("Enter", ImpellerKeyModifiers.None);
		root.OnKeyDown(" ", ImpellerKeyModifiers.None);
		Assert.Equal(2, taps);
	}

	[Fact]
	public void ListItemsAreOneTabStopAndArrowsWalkTheItemsSource()
	{
		var root = TestImpellerApplication.Instance.Open(() => new AccessibilityConformancePage());
		var list = Find<ImpellerItemsView>(root, v => v.AutomationId == "conf-list");
		var items = list.Children.OfType<ImpellerItemContainer>().Where(c => c.ItemIndex >= 0).OrderBy(c => c.ItemIndex).ToList();
		Assert.All(items, i => Assert.True(i.IsFocusable));
		var order = root.TabOrder();
		Assert.Single(order, v => v is ImpellerItemContainer c && list.IsAncestorOf(c));
		root.Focus(items[0]);
		for (var i = 0; i < 20; i++)
			root.OnKeyDown("ArrowDown", ImpellerKeyModifiers.None);
		TestImpellerApplication.Settle(root);
		var focused = Assert.IsType<ImpellerItemContainer>(root.FocusedView);
		Assert.Equal(20, focused.ItemIndex);
		root.OnKeyDown("End", ImpellerKeyModifiers.None);
		TestImpellerApplication.Settle(root);
		Assert.Equal(199, Assert.IsType<ImpellerItemContainer>(root.FocusedView).ItemIndex);
	}

	static T Find<T>(ImpellerView view, Func<T, bool> match) where T : ImpellerView
		=> view is T t && match(t) ? t : view.Children.Select(c => FindOrNull(c, match)).First(v => v is not null)!;

	static T? FindOrNull<T>(ImpellerView view, Func<T, bool> match) where T : ImpellerView
		=> view is T t && match(t) ? t : view.Children.Select(c => FindOrNull(c, match)).FirstOrDefault(v => v is not null);
}
