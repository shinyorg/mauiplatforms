using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Handlers;
using SampleGallery.Pages;

namespace Platform.Maui.Skia.Tests.Accessibility;

/// <summary>Keyboard-only use: Tab order, roving arrows in groups, Escape and focus restore, Enter on tap views.</summary>
[Collection("Skia app")]
public class KeyboardTests
{
	static (SkiaRoot Root, SkiaView Content) Scene()
	{
		var host = new TestWindowHost(400, 600);
		var root = new SkiaRoot(host);
		host.Attach(root);
		root.OnHostResized();
		var content = new SkiaView();
		root.SetContent(content, null);
		return (root, content);
	}

	static SkiaButtonView Button(SkiaView parent, string text, double y)
	{
		var button = new SkiaButtonView { Text = text };
		parent.Add(button);
		button.Frame = new Rect(0, y, 100, 30);
		return button;
	}

	static string Tab(SkiaRoot root, bool back = false)
	{
		root.OnKeyDown("Tab", back ? SkiaKeyModifiers.Shift : SkiaKeyModifiers.None);
		return (root.FocusedView as SkiaButtonView)?.Text ?? root.FocusedView?.ToString() ?? "(none)";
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
		var group = new SkiaView();
		content.Add(group);
		group.Frame = new Rect(0, 40, 300, 40);
		var radios = new[] { "Small", "Medium", "Large" }.Select((t, i) =>
		{
			var radio = new SkiaRadioButtonView { Text = t, IsChecked = i == 1 };
			group.Add(radio);
			radio.Frame = new Rect(i * 100, 0, 100, 40);
			return radio;
		}).ToArray();
		var after = Button(content, "After", 100);
		root.UpdateLayout();
		root.Focus(before);
		root.OnKeyDown("Tab", SkiaKeyModifiers.None);
		Assert.Same(radios[1], root.FocusedView);
		root.OnKeyDown("Tab", SkiaKeyModifiers.None);
		Assert.Same(after, root.FocusedView);
		root.Focus(radios[1]);
		Assert.True(root.OnKeyDown("ArrowRight", SkiaKeyModifiers.None));
		Assert.Same(radios[2], root.FocusedView);
		Assert.True(root.OnKeyDown("Home", SkiaKeyModifiers.None));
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
		SkiaDialog.Show(root, "Title", null, [("Cancel", false), ("OK", true)], null, r => result = r);
		root.UpdateLayout();
		Assert.NotSame(opener, root.FocusedView);
		// The dialog traps Tab.
		for (var i = 0; i < 4; i++)
		{
			root.OnKeyDown("Tab", SkiaKeyModifiers.None);
			Assert.True(root.FocusedView is SkiaButtonView { Text: "Cancel" or "OK" });
		}
		Assert.True(root.OnKeyDown("Escape", SkiaKeyModifiers.None));
		Assert.Equal(false, result);
		Assert.Same(opener, root.FocusedView);
	}

	[Fact]
	public void EnterAndSpaceTapAViewWithATapGesture()
	{
		var (root, content) = Scene();
		var card = new SkiaView();
		content.Add(card);
		card.Frame = new Rect(0, 0, 200, 60);
		var taps = 0;
		card.Semantics.ActivatesOnTap = true;
		card.Semantics.Tap = () => ++taps > 0;
		card.IsFocusable = true;
		root.UpdateLayout();
		root.OnKeyDown("Tab", SkiaKeyModifiers.None);
		Assert.Same(card, root.FocusedView);
		root.OnKeyDown("Enter", SkiaKeyModifiers.None);
		root.OnKeyDown(" ", SkiaKeyModifiers.None);
		Assert.Equal(2, taps);
	}

	[Fact]
	public void ListItemsAreOneTabStopAndArrowsWalkTheItemsSource()
	{
		var root = TestSkiaApplication.Instance.Open(() => new AccessibilityConformancePage());
		var list = Find<SkiaItemsView>(root, v => v.AutomationId == "conf-list");
		var items = list.Children.OfType<SkiaItemContainer>().Where(c => c.ItemIndex >= 0).OrderBy(c => c.ItemIndex).ToList();
		Assert.All(items, i => Assert.True(i.IsFocusable));
		var order = root.TabOrder();
		Assert.Single(order, v => v is SkiaItemContainer c && list.IsAncestorOf(c));
		root.Focus(items[0]);
		for (var i = 0; i < 20; i++)
			root.OnKeyDown("ArrowDown", SkiaKeyModifiers.None);
		TestSkiaApplication.Settle(root);
		var focused = Assert.IsType<SkiaItemContainer>(root.FocusedView);
		Assert.Equal(20, focused.ItemIndex);
		root.OnKeyDown("End", SkiaKeyModifiers.None);
		TestSkiaApplication.Settle(root);
		Assert.Equal(199, Assert.IsType<SkiaItemContainer>(root.FocusedView).ItemIndex);
	}

	static T Find<T>(SkiaView view, Func<T, bool> match) where T : SkiaView
		=> view is T t && match(t) ? t : view.Children.Select(c => FindOrNull(c, match)).First(v => v is not null)!;

	static T? FindOrNull<T>(SkiaView view, Func<T, bool> match) where T : SkiaView
		=> view is T t && match(t) ? t : view.Children.Select(c => FindOrNull(c, match)).FirstOrDefault(v => v is not null);
}
