using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Controls;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>
/// Mouse hover: the hover state layer on the drawn controls (repainting only the control the pointer enters or
/// leaves), MAUI's PointerOver visual state and PointerGestureRecognizer's entered / moved / exited.
/// </summary>
[Collection("Skia app")]
public class HoverTests
{
	static ContentPage Page(params View[] views)
	{
		var stack = new VerticalStackLayout { Padding = 20, Spacing = 20 };
		foreach (var view in views)
			stack.Add(view);
		return new ContentPage { Content = stack };
	}

	static SkiaView Find(SkiaView view, string id)
		=> FindOrNull(view, id) ?? throw new InvalidOperationException($"no node {id}");

	static SkiaView? FindOrNull(SkiaView view, string id)
		=> view.AutomationId == id ? view : view.Children.Select(c => FindOrNull(c, id)).FirstOrDefault(v => v is not null);

	static Point Center(SkiaView node)
	{
		var bounds = node.BoundsInRoot();
		return new Point(bounds.Center.X, bounds.Center.Y);
	}

	static void Move(SkiaRoot root, Point at)
	{
		root.OnPointerMoved(0, at, SkiaPointerDevice.Mouse, SkiaPointerButtons.None, SkiaKeyModifiers.None);
		TestSkiaApplication.Settle(root);
	}

	static SKColor Pixel(SKSurface surface, Point at)
	{
		using var image = surface.Snapshot();
		using var bitmap = SKBitmap.FromImage(image);
		return bitmap.GetPixel((int)at.X, (int)at.Y);
	}

	[Fact]
	public void HoveringAButtonWashesItAndRepaintsOnlyTheButton()
	{
		var root = TestSkiaApplication.Instance.Open(() => Page(
			new Label { Text = "Above", AutomationId = "label" },
			new Button { Text = "Hover me", AutomationId = "button" },
			new Label { Text = "Below" }), 400, 400);
		using var surface = SKSurface.Create(new SKImageInfo(400, 400, SKColorType.Rgba8888, SKAlphaType.Premul));
		root.RenderFrameRetained(surface.Canvas, contentPreserved: false);

		var button = Find(root, "button");
		// A corner of the button: inside its fill, clear of the label.
		var bounds = button.BoundsInRoot();
		var probe = new Point(bounds.X + 12, bounds.Center.Y);
		var before = Pixel(surface, probe);

		Move(root, Center(button));
		Assert.True(button.IsPointerOver);
		var damage = root.RenderFrameRetained(surface.Canvas, contentPreserved: true);
		Assert.False(damage.IsFull);
		Assert.False(damage.IsEmpty);
		// Only the button repaints (with the margin every node's damage gets for antialiasing and its focus ring).
		var inflated = SKRectI.Ceiling(bounds.Inflate(6, 6).ToSKRect());
		Assert.True(inflated.Contains(damage.Bounds), $"damage {damage.Bounds} reaches outside the button {inflated}");
		var hovered = Pixel(surface, probe);
		Assert.NotEqual(before, hovered);

		// The pointer moves within the button: nothing repaints.
		Move(root, new Point(bounds.Center.X + 3, bounds.Center.Y));
		Assert.True(root.RenderFrameRetained(surface.Canvas, contentPreserved: true).IsEmpty);

		// Over the label: the button goes back, and the label (which draws no hover) doesn't repaint.
		Move(root, Center(Find(root, "label")));
		Assert.False(button.IsPointerOver);
		damage = root.RenderFrameRetained(surface.Canvas, contentPreserved: true);
		Assert.True(inflated.Contains(damage.Bounds), $"damage {damage.Bounds} reaches outside the button {inflated}");
		Assert.Equal(before, Pixel(surface, probe));
	}

	[Fact]
	public void HoverHighlightOffLeavesTheButtonAlone()
	{
		var light = SkiaTheme.Light;
		SkiaTheme.Light = light with { Controls = light.Controls with { HoverHighlight = false } };
		try
		{
			var root = TestSkiaApplication.Instance.Open(() => Page(new Button { Text = "Hover me", AutomationId = "button" }), 400, 200);
			using var surface = SKSurface.Create(new SKImageInfo(400, 200, SKColorType.Rgba8888, SKAlphaType.Premul));
			root.RenderFrameRetained(surface.Canvas, contentPreserved: false);
			var button = Find(root, "button");
			var bounds = button.BoundsInRoot();
			var probe = new Point(bounds.X + 12, bounds.Center.Y);
			var before = Pixel(surface, probe);

			Move(root, Center(button));
			Assert.True(button.IsPointerOver);
			root.RenderFrameRetained(surface.Canvas, contentPreserved: true);
			Assert.Equal(before, Pixel(surface, probe));
		}
		finally
		{
			SkiaTheme.Light = light;
		}
	}

	[Fact]
	public void StateLayerOpacityFollowsTheStyle()
	{
		var style = new SkiaControlStyle();
		Assert.Equal(0.08, style.StateLayerOpacity(enabled: true, pressed: false, hovered: true));
		Assert.Equal(0.16, style.StateLayerOpacity(enabled: true, pressed: true, hovered: true));
		Assert.Equal(0, style.StateLayerOpacity(enabled: false, pressed: false, hovered: true));
		Assert.Equal(0, style.StateLayerOpacity(enabled: true, pressed: false, hovered: false));

		var off = style with { HoverHighlight = false };
		Assert.Equal(0, off.StateLayerOpacity(enabled: true, pressed: false, hovered: true));
		Assert.Equal(0.16, off.StateLayerOpacity(enabled: true, pressed: true, hovered: true));
		Assert.Equal(0, off.HoverLayerOpacity);

		// iOS (the iPad pointer) washes more faintly than Material.
		Assert.True(SkiaControlStyle.For(SkiaControlLook.iOS, dark: false).HoverOpacity < style.HoverOpacity);
	}

	[Fact]
	public void PointerOverVisualStateFollowsThePointer()
	{
		var normal = Colors.Red;
		var over = Colors.Blue;
		Button? button = null;
		Border? border = null;
		var root = TestSkiaApplication.Instance.Open(() =>
		{
			button = new Button { Text = "Styled", AutomationId = "button" };
			VisualStateManager.SetVisualStateGroups(button, States(normal, over));
			// No background and no gesture recognizer of its own: the PointerOver state alone makes it hoverable.
			border = new Border { AutomationId = "border", HeightRequest = 40, StrokeThickness = 0, Content = new Label { Text = "Card" } };
			VisualStateManager.SetVisualStateGroups(border, States(normal, over));
			return Page(button, border);
		}, 400, 400);
		Assert.Equal(normal, button!.BackgroundColor);

		Move(root, Center(Find(root, "button")));
		Assert.Equal(over, button.BackgroundColor);
		Assert.Equal(VisualStateManager.CommonStates.PointerOver, CommonState(button));

		var borderNode = Find(root, "border");
		Move(root, new Point(borderNode.BoundsInRoot().Right - 4, Center(borderNode).Y));
		Assert.Equal(normal, button.BackgroundColor);
		Assert.Equal(VisualStateManager.CommonStates.Normal, CommonState(button));
		Assert.Equal(over, border!.BackgroundColor);

		root.OnPointerExitedWindow();
		Assert.Equal(normal, border.BackgroundColor);
	}

	[Fact]
	public void DisabledViewStaysDisabledUnderThePointer()
	{
		Button? button = null;
		var root = TestSkiaApplication.Instance.Open(() =>
		{
			button = new Button { Text = "Off", AutomationId = "button", IsEnabled = false };
			var groups = States(Colors.Red, Colors.Blue);
			groups[0].States.Add(new VisualState { Name = VisualStateManager.CommonStates.Disabled });
			VisualStateManager.SetVisualStateGroups(button, groups);
			return Page(button);
		}, 400, 200);

		Move(root, Center(Find(root, "button")));
		Assert.Equal(VisualStateManager.CommonStates.Disabled, CommonState(button!));
	}

	[Fact]
	public void PointerGestureRecognizerSeesEnterMoveAndExit()
	{
		var events = new List<string>();
		var root = TestSkiaApplication.Instance.Open(() =>
		{
			var box = new BoxView { AutomationId = "box", HeightRequest = 60, Color = Colors.Gray };
			var pointer = new PointerGestureRecognizer();
			pointer.PointerEntered += (_, _) => events.Add("entered");
			pointer.PointerMoved += (_, _) => events.Add("moved");
			pointer.PointerExited += (_, _) => events.Add("exited");
			box.GestureRecognizers.Add(pointer);
			return Page(new Label { Text = "Elsewhere", AutomationId = "label" }, box);
		}, 400, 400);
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
		var root = TestSkiaApplication.Instance.Open(() =>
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
		}, 400, 200);
		VisualStateManager.GoToState(item!, VisualStateManager.CommonStates.Selected);

		var node = Find(root, "item");
		Move(root, Center(node));
		root.OnPointerExitedWindow();
		Assert.Equal(VisualStateManager.CommonStates.Selected, CommonState(item!));
		Assert.Equal(Colors.Orange, item!.BackgroundColor);
	}

	[Fact]
	public void StepperHighlightsTheHalfUnderThePointer()
	{
		var root = TestSkiaApplication.Instance.Open(() => Page(new Stepper { AutomationId = "stepper", Minimum = 0, Maximum = 10, Value = 5 }), 400, 200);
		using var surface = SKSurface.Create(new SKImageInfo(400, 200, SKColorType.Rgba8888, SKAlphaType.Premul));
		root.RenderFrameRetained(surface.Canvas, contentPreserved: false);
		var stepper = Find(root, "stepper");
		var bounds = stepper.BoundsInRoot();
		// Probes clear of the − and + glyphs: near each half's outer edge.
		var minus = new Point(bounds.X + 8, bounds.Center.Y);
		var plus = new Point(bounds.X + 96, bounds.Center.Y);
		var minusBefore = Pixel(surface, minus);
		var plusBefore = Pixel(surface, plus);

		Move(root, minus);
		root.RenderFrameRetained(surface.Canvas, contentPreserved: true);
		Assert.NotEqual(minusBefore, Pixel(surface, minus));
		Assert.Equal(plusBefore, Pixel(surface, plus));

		Move(root, plus);
		root.RenderFrameRetained(surface.Canvas, contentPreserved: true);
		Assert.Equal(minusBefore, Pixel(surface, minus));
		Assert.NotEqual(plusBefore, Pixel(surface, plus));
	}

	[Fact]
	public void SliderHighlightsOnlyItsThumb()
	{
		var root = TestSkiaApplication.Instance.Open(() => Page(new Slider { AutomationId = "slider", Minimum = 0, Maximum = 1, Value = 0 }), 400, 200);
		var slider = (SkiaSliderView)Find(root, "slider");
		var bounds = slider.BoundsInRoot();

		Move(root, new Point(bounds.Right - 20, bounds.Center.Y));
		Assert.True(slider.IsPointerOver);
		Assert.False(slider.ThumbHovered);

		// The thumb sits at the start (Value 0).
		Move(root, new Point(bounds.X + 10, bounds.Center.Y));
		Assert.True(slider.ThumbHovered);

		root.OnPointerExitedWindow();
		Assert.False(slider.ThumbHovered);
	}

	static string? CommonState(VisualElement element)
		=> VisualStateManager.GetVisualStateGroups(element).First(g => g.Name == "CommonStates").CurrentState?.Name;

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
