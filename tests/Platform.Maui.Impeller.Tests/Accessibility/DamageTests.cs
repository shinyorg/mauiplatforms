using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Handlers;
using SampleImpeller.Pages;

namespace Platform.Maui.Impeller.Tests.Accessibility;

/// <summary>
/// Dirty-region rendering stays exact while focus rings come and go and the theme turns high contrast. The Skia
/// backend's version compares a retained frame with a whole one pixel for pixel; drawing with Impeller needs a GPU, so
/// this one checks the paint pass itself (<see cref="ImpellerRoot.CollectDamage"/>): after each step, the area of the
/// view that lost the ring and of the view that gained it must be inside what the next frame repaints.
/// </summary>
[Collection("Impeller app")]
public class DamageTests : IDisposable
{
	const int Width = 400;
	const int Height = 800;

	public void Dispose() => ImpellerAccessibilitySettings.Update(increaseContrast: false, reduceMotion: false);

	/// <summary>The device rectangles the next frame repaints (null: the whole window).</summary>
	static RenderRectI[]? Damage(ImpellerRoot root) => root.CollectDamage(1, Width, Height, contentPreserved: true, out _);

	/// <summary>Whether every point of <paramref name="area"/> (on a 2px grid, edges included) is repainted.</summary>
	static bool Covers(RenderRectI[]? damage, Rect area)
	{
		if (damage is null)
			return true;
		var left = (int)Math.Floor(Math.Max(0, area.Left));
		var top = (int)Math.Floor(Math.Max(0, area.Top));
		var right = (int)Math.Ceiling(Math.Min(Width, area.Right)) - 1;
		var bottom = (int)Math.Ceiling(Math.Min(Height, area.Bottom)) - 1;
		if (right < left || bottom < top)
			return true;
		var xs = Enumerable.Range(0, (right - left) / 2 + 1).Select(i => left + i * 2).Append(right);
		var ys = Enumerable.Range(0, (bottom - top) / 2 + 1).Select(i => top + i * 2).Append(bottom).ToList();
		return xs.All(x => ys.All(y => damage.Any(r => r.Contains(x, y))));
	}

	[Fact]
	public void FocusRingsAndHighContrastRepaintTheirViews()
	{
		// Reduce motion: the scroll that follows focus jumps instead of animating between frames.
		ImpellerAccessibilitySettings.ReduceMotion = true;
		var root = TestImpellerApplication.Instance.Open(() => new AccessibilityConformancePage(), Width, Height);
		Assert.Null(Damage(root)); // the first frame paints everything
		Assert.NotNull(Damage(root)); // and nothing changed since

		var partial = 0;
		void Step(string what, Action action)
		{
			var before = root.FocusedView;
			var beforeArea = before?.BoundsInRoot();
			action();
			TestImpellerApplication.Settle(root);
			var damage = Damage(root);
			partial += damage is null ? 0 : 1;
			var described = damage is null ? "full" : string.Join(" ", damage.Select(r => $"[{r.Left},{r.Top} {r.Width}x{r.Height}]"));
			if (beforeArea is { } lost && before?.Root == root)
				Assert.True(Covers(damage, lost), $"{what}: the view that lost focus ({lost}) isn't repainted (damage {described})");
			if (root.FocusedView is { } now && now != before)
				Assert.True(Covers(damage, now.BoundsInRoot()), $"{what}: the view that gained focus ({now.BoundsInRoot()}) isn't repainted (damage {described})");
		}

		// Tab to the tap card (the standard ring on a drawn view), then on to the list (one stop, a ring per item): Tab
		// scrolls the focused view into view, so each ring is on screen when it's checked.
		var card = FindByAutomationId(root, "conf-tap-card");
		var tabs = 0;
		while (root.FocusedView != card && tabs < 80)
		{
			tabs++;
			Step($"Tab {tabs}", () => root.OnKeyDown("Tab", ImpellerKeyModifiers.None));
		}
		Assert.Same(card, root.FocusedView);
		Assert.True(new Rect(0, 0, Width, Height).Contains(card.BoundsInRoot()), "Tab scrolled the card into view");
		while (root.FocusedView is not ImpellerItemContainer && tabs < 160)
		{
			tabs++;
			Step($"Tab {tabs}", () => root.OnKeyDown("Tab", ImpellerKeyModifiers.None));
		}
		var item = Assert.IsType<ImpellerItemContainer>(root.FocusedView);
		Step("arrow down in the list", () => root.OnKeyDown("ArrowDown", ImpellerKeyModifiers.None));
		Assert.NotSame(item, root.FocusedView);
		Assert.True(partial > 0, "every focus step repainted the whole window: the check would prove nothing");

		ImpellerAccessibilitySettings.IncreaseContrast = true;
		TestImpellerApplication.Settle(root);
		Assert.Null(Damage(root)); // a theme change repaints the window
		Step("Tab under high contrast (the wider ring)", () => root.OnKeyDown("Tab", ImpellerKeyModifiers.None));
		ImpellerAccessibilitySettings.IncreaseContrast = false;
		TestImpellerApplication.Settle(root);
		Assert.Null(Damage(root));

		var focused = root.FocusedView;
		Assert.NotNull(focused);
		var ring = focused!.BoundsInRoot();
		root.OnPointerPressed(1, new Point(5, 5), ImpellerPointerDevice.Mouse, ImpellerPointerButtons.Primary, ImpellerKeyModifiers.None);
		root.OnPointerReleased(1, new Point(5, 5), ImpellerPointerDevice.Mouse, ImpellerPointerButtons.Primary, ImpellerKeyModifiers.None);
		TestImpellerApplication.Settle(root);
		Assert.False(root.ShowFocusRings);
		Assert.True(Covers(Damage(root), ring), $"click: the ring's view ({ring}) isn't repainted when the rings hide");
	}

	static ImpellerView FindByAutomationId(ImpellerView view, string id)
		=> view.AutomationId == id ? view : view.Children.Select(c => FindOrNull(c, id)).First(v => v is not null)!;

	static ImpellerView? FindOrNull(ImpellerView view, string id)
		=> view.AutomationId == id ? view : view.Children.Select(c => FindOrNull(c, id)).FirstOrDefault(v => v is not null);
}
