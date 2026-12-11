using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Handlers;
using SampleGallery.Pages;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Accessibility;

/// <summary>
/// Dirty-region rendering stays exact while focus rings come and go and the theme turns high contrast: after each step
/// the retained (partially repainted) frame must equal a whole frame of the same scene, as SKIA_DEBUG_DAMAGE=verify
/// checks in a live session.
/// </summary>
[Collection("Skia app")]
public class DamageTests : IDisposable
{
	public void Dispose() => SkiaAccessibilitySettings.Update(increaseContrast: false, reduceMotion: false);

	static int Differences(SKSurface retained, SkiaRoot root)
	{
		using var partial = retained.Snapshot();
		using var whole = root.Snapshot(1);
		using var a = SKBitmap.FromImage(partial);
		using var b = SKBitmap.FromImage(whole);
		var count = 0;
		for (var y = 0; y < a.Height; y++)
		{
			for (var x = 0; x < a.Width; x++)
			{
				var p = a.GetPixel(x, y);
				var q = b.GetPixel(x, y);
				var delta = Math.Max(Math.Max(Math.Abs(p.Red - q.Red), Math.Abs(p.Green - q.Green)), Math.Abs(p.Blue - q.Blue));
				count += delta > 24 ? 1 : 0;
			}
		}
		return count;
	}

	[Fact]
	public void FocusRingsAndHighContrastRepaintExactly()
	{
		// Reduce motion: the scroll that follows focus jumps instead of animating between the two renders.
		SkiaAccessibilitySettings.ReduceMotion = true;
		var root = TestSkiaApplication.Instance.Open(() => new AccessibilityConformancePage(), 400, 800);
		using var surface = SKSurface.Create(new SKImageInfo(400, 800, SKColorType.Rgba8888, SKAlphaType.Premul));
		root.RenderFrameRetained(surface.Canvas, contentPreserved: false);

		void Step(string what, Action action)
		{
			action();
			TestSkiaApplication.Settle(root);
			var damage = root.RenderFrameRetained(surface.Canvas, contentPreserved: true);
			Assert.True(Differences(surface, root) == 0, $"{what}: the partial frame differs from a whole one (damage {damage.Bounds})");
		}

		for (var i = 0; i < 6; i++)
			Step($"Tab {i + 1}", () => root.OnKeyDown("Tab", SkiaKeyModifiers.None));
		var card = FindByAutomationId(root, "conf-tap-card");
		Step("focus on the tap card (the standard ring)", () => root.Focus(card));
		var item = FindByAutomationId(root, "conf-list").Children.OfType<SkiaItemContainer>().First(c => c.ItemIndex == 0);
		Step("focus on a list item", () => root.Focus(item));
		Step("arrow down in the list", () => root.OnKeyDown("ArrowDown", SkiaKeyModifiers.None));
		Step("high contrast on", () => SkiaAccessibilitySettings.IncreaseContrast = true);
		Step("Tab under high contrast (the wider ring)", () => root.OnKeyDown("Tab", SkiaKeyModifiers.None));
		Step("high contrast off", () => SkiaAccessibilitySettings.IncreaseContrast = false);
		Step("click clears the rings", () =>
		{
			root.OnPointerPressed(1, new Microsoft.Maui.Graphics.Point(5, 5), SkiaPointerDevice.Mouse, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
			root.OnPointerReleased(1, new Microsoft.Maui.Graphics.Point(5, 5), SkiaPointerDevice.Mouse, SkiaPointerButtons.Primary, SkiaKeyModifiers.None);
		});
	}

	static SkiaView FindByAutomationId(SkiaView view, string id)
		=> view.AutomationId == id ? view : view.Children.Select(c => FindOrNull(c, id)).First(v => v is not null)!;

	static SkiaView? FindOrNull(SkiaView view, string id)
		=> view.AutomationId == id ? view : view.Children.Select(c => FindOrNull(c, id)).FirstOrDefault(v => v is not null);
}
