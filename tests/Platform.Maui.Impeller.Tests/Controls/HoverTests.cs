using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Controls;

/// <summary>
/// Mouse hover: the hover state repaints only the control the pointer enters or leaves (drawing needs a GPU, so this
/// checks the paint pass's damage), MAUI's PointerOver visual state and PointerGestureRecognizer's entered / moved /
/// exited.
/// </summary>
[Collection("Impeller app")]
public class HoverTests
{
	const int Width = 400;
	const int Height = 400;

	static ContentPage Page(params View[] views)
	{
		var stack = new VerticalStackLayout { Padding = 20, Spacing = 20 };
		foreach (var view in views)
			stack.Add(view);
		return new ContentPage { Content = stack };
	}

	static ImpellerView Find(ImpellerView view, string id)
		=> FindOrNull(view, id) ?? throw new InvalidOperationException($"no node {id}");

	static ImpellerView? FindOrNull(ImpellerView view, string id)
		=> view.AutomationId == id ? view : view.Children.Select(c => FindOrNull(c, id)).FirstOrDefault(v => v is not null);

	static Point Center(ImpellerView node)
	{
		var bounds = node.BoundsInRoot();
		return new Point(bounds.Center.X, bounds.Center.Y);
	}

	static void Move(ImpellerRoot root, Point at)
	{
		root.OnPointerMoved(0, at, ImpellerPointerDevice.Mouse, ImpellerPointerButtons.None, ImpellerKeyModifiers.None);
		TestImpellerApplication.Settle(root);
	}

	/// <summary>The device rectangles the next frame repaints (null: the whole window).</summary>
	static RenderRectI[]? Damage(ImpellerRoot root) => root.CollectDamage(1, Width, Height, contentPreserved: true, out _);

	static void AssertRepaintsOnly(RenderRectI[]? damage, Rect area)
	{
		Assert.NotNull(damage);
		Assert.NotEmpty(damage);
		// The margin every node's damage gets for antialiasing and its focus ring.
		var allowed = area.Inflate(6, 6);
		Assert.All(damage, r => Assert.True(allowed.Contains(new Rect(r.Left, r.Top, r.Width, r.Height)), $"damage [{r.Left},{r.Top} {r.Width}x{r.Height}] reaches outside {allowed}"));
	}

	[Fact]
	public void HoveringAButtonRepaintsOnlyTheButton()
	{
		var root = TestImpellerApplication.Instance.Open(() => Page(
			new Label { Text = "Above", AutomationId = "label" },
			new Button { Text = "Hover me", AutomationId = "button" },
			new Label { Text = "Below" }), Width, Height);
		Assert.Null(Damage(root)); // the first frame paints everything

		var button = Find(root, "button");
		var bounds = button.BoundsInRoot();
		Move(root, Center(button));
		Assert.True(button.IsPointerOver);
		AssertRepaintsOnly(Damage(root), bounds);

		// The pointer moves within the button: nothing repaints.
		Move(root, new Point(bounds.Center.X + 3, bounds.Center.Y));
		Assert.Empty(Damage(root)!);

		// Over the label (which draws no hover): only the button repaints, going back.
		Move(root, Center(Find(root, "label")));
		Assert.False(button.IsPointerOver);
		AssertRepaintsOnly(Damage(root), bounds);
	}

	[Fact]
	public void StateLayerOpacityFollowsTheStyle()
	{
		var style = new ImpellerControlStyle();
		Assert.Equal(0.08, style.StateLayerOpacity(enabled: true, pressed: false, hovered: true));
		Assert.Equal(0.16, style.StateLayerOpacity(enabled: true, pressed: true, hovered: true));
		Assert.Equal(0, style.StateLayerOpacity(enabled: false, pressed: false, hovered: true));

		var off = style with { HoverHighlight = false };
		Assert.Equal(0, off.StateLayerOpacity(enabled: true, pressed: false, hovered: true));
		Assert.Equal(0.16, off.StateLayerOpacity(enabled: true, pressed: true, hovered: true));
		Assert.True(ImpellerControlStyle.For(ImpellerControlLook.iOS, dark: false).HoverOpacity < style.HoverOpacity);
	}

	[Fact]
	public void PointerOverVisualStateFollowsThePointer()
	{
		Button? button = null;
		Border? border = null;
		var root = TestImpellerApplication.Instance.Open(() =>
		{
			button = new Button { Text = "Styled", AutomationId = "button" };
			VisualStateManager.SetVisualStateGroups(button, States(Colors.Red, Colors.Blue));
			// No background and no gesture recognizer of its own: the PointerOver state alone makes it hoverable.
			border = new Border { AutomationId = "border", HeightRequest = 40, StrokeThickness = 0, Content = new Label { Text = "Card" } };
			VisualStateManager.SetVisualStateGroups(border, States(Colors.Red, Colors.Blue));
			return Page(button, border);
		}, Width, Height);
		Assert.Equal(Colors.Red, button!.BackgroundColor);

		Move(root, Center(Find(root, "button")));
		Assert.Equal(Colors.Blue, button.BackgroundColor);

		var borderNode = Find(root, "border");
		Move(root, new Point(borderNode.BoundsInRoot().Right - 4, Center(borderNode).Y));
		Assert.Equal(Colors.Red, button.BackgroundColor);
		Assert.Equal(Colors.Blue, border!.BackgroundColor);

		root.OnPointerExitedWindow();
		Assert.Equal(Colors.Red, border.BackgroundColor);
	}

	[Fact]
	public void PointerGestureRecognizerSeesEnterMoveAndExit()
	{
		var events = new List<string>();
		var root = TestImpellerApplication.Instance.Open(() =>
		{
			var box = new BoxView { AutomationId = "box", HeightRequest = 60, Color = Colors.Gray };
			var pointer = new PointerGestureRecognizer();
			pointer.PointerEntered += (_, _) => events.Add("entered");
			pointer.PointerMoved += (_, _) => events.Add("moved");
			pointer.PointerExited += (_, _) => events.Add("exited");
			box.GestureRecognizers.Add(pointer);
			return Page(new Label { Text = "Elsewhere", AutomationId = "label" }, box);
		}, Width, Height);
		var box = Find(root, "box");

		Move(root, Center(box));
		Move(root, new Point(Center(box).X + 5, Center(box).Y));
		Move(root, Center(Find(root, "label")));

		Assert.Equal(["entered", "moved", "moved", "exited"], events);
	}

	[Fact]
	public void SelectedItemKeepsItsSelectedStateUnderThePointer()
	{
		Grid? item = null;
		var root = TestImpellerApplication.Instance.Open(() =>
		{
			item = new Grid { AutomationId = "item", HeightRequest = 40, BackgroundColor = Colors.White };
			var groups = States(Colors.White, Colors.LightGray);
			groups[0].States.Add(new VisualState
			{
				Name = VisualStateManager.CommonStates.Selected,
				Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Orange } },
			});
			VisualStateManager.SetVisualStateGroups(item, groups);
			return Page(item);
		}, Width, Height);
		VisualStateManager.GoToState(item!, VisualStateManager.CommonStates.Selected);

		Move(root, Center(Find(root, "item")));
		root.OnPointerExitedWindow();
		Assert.Equal(Colors.Orange, item!.BackgroundColor);
	}

	[Fact]
	public void SliderHighlightsOnlyItsThumb()
	{
		var root = TestImpellerApplication.Instance.Open(() => Page(new Slider { AutomationId = "slider", Minimum = 0, Maximum = 1, Value = 0 }), Width, Height);
		var slider = (ImpellerSliderView)Find(root, "slider");
		var bounds = slider.BoundsInRoot();
		Damage(root);

		Move(root, new Point(bounds.Right - 20, bounds.Center.Y));
		Assert.True(slider.IsPointerOver);
		Assert.False(slider.ThumbHovered);
		Assert.Empty(Damage(root)!);

		Move(root, new Point(bounds.X + 10, bounds.Center.Y));
		Assert.True(slider.ThumbHovered);
		AssertRepaintsOnly(Damage(root), bounds);

		root.OnPointerExitedWindow();
		Assert.False(slider.ThumbHovered);
	}

	static VisualStateGroupList States(Color normal, Color over)
	{
		var common = new VisualStateGroup { Name = "CommonStates" };
		common.States.Add(new VisualState { Name = VisualStateManager.CommonStates.Normal, Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = normal } } });
		common.States.Add(new VisualState { Name = VisualStateManager.CommonStates.PointerOver, Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = over } } });
		var groups = new VisualStateGroupList();
		groups.Add(common);
		return groups;
	}
}
