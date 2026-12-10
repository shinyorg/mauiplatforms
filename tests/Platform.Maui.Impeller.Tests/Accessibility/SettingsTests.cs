using Microsoft.Maui;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Text;
using Platform.Maui.Impeller.Tests.Text;

namespace Platform.Maui.Impeller.Tests.Accessibility;

/// <summary>The system preferences the hosts report, and the core honoring them.</summary>
[Collection("Impeller app")]
public class SettingsTests : IDisposable
{
	public void Dispose() => ImpellerAccessibilitySettings.Update(reduceMotion: false, increaseContrast: false, reduceTransparency: false, boldText: false, textScale: 1);

	[Fact]
	public void ReduceMotionTurnsMauiAnimationsOffAndDrawnTransitionsToZero()
	{
		var ticker = new TestTicker();
		Assert.True(ticker.IsSystemEnabled);
		var changes = 0;
		EventHandler count = (_, _) => changes++;
		ImpellerAccessibilitySettings.Changed += count;
		ImpellerAccessibilitySettings.ReduceMotion = true;
		ImpellerAccessibilitySettings.Changed -= count;
		Assert.Equal(1, changes);
		Assert.False(ticker.IsSystemEnabled);
		Assert.Equal(TimeSpan.Zero, ImpellerAccessibilitySettings.AnimationDuration(TimeSpan.FromMilliseconds(250)));
		ImpellerAccessibilitySettings.ReduceMotion = false;
		Assert.True(ticker.IsSystemEnabled);
		Assert.Equal(TimeSpan.FromMilliseconds(250), ImpellerAccessibilitySettings.AnimationDuration(TimeSpan.FromMilliseconds(250)));
	}

	[Fact]
	public void ScrollViewJumpsInsteadOfAnimatingUnderReduceMotion()
	{
		var host = new TestWindowHost(200, 200);
		var root = new ImpellerRoot(host);
		host.Attach(root);
		root.OnHostResized();
		var scroll = new Microsoft.Maui.Platform.Impeller.Controls.ImpellerScrollView();
		root.SetContent(scroll, null);
		var content = new ImpellerView();
		scroll.Add(content);
		content.Frame = new Microsoft.Maui.Graphics.Rect(0, 0, 200, 2000);
		scroll.Frame = new Microsoft.Maui.Graphics.Rect(0, 0, 200, 200);
		root.UpdateLayout();
		ImpellerAccessibilitySettings.ReduceMotion = true;
		scroll.ScrollTo(0, 500, animated: true);
		Assert.Equal(500, scroll.ScrollOffset.Y);
	}

	[Fact]
	public void IncreaseContrastSwitchesToHighContrastTokens()
	{
		Assert.Same(ImpellerTheme.Light, ImpellerTheme.Current);
		var themeChanges = 0;
		EventHandler count = (_, _) => themeChanges++;
		ImpellerTheme.Changed += count;
		ImpellerAccessibilitySettings.IncreaseContrast = true;
		ImpellerTheme.Changed -= count;
		Assert.Equal(1, themeChanges);
		Assert.Same(ImpellerTheme.HighContrastLight, ImpellerTheme.Current);
		Assert.True(ImpellerTheme.Current.FocusRingWidth > ImpellerTheme.Light.FocusRingWidth);
		ImpellerAccessibilitySettings.ReduceTransparency = true;
		Assert.True(ImpellerTheme.Current.Scrim.Alpha > ImpellerTheme.HighContrastLight.Scrim.Alpha);
	}

	[Fact]
	public void TextScaleGrowsAutoScalingTextOnly()
	{
		var style = TestFonts.Style(20);
		var fixedStyle = style with { AutoScale = false };
		var before = new TextLayout("Scaled text", style, new TextLayoutOptions()).Size;
		var generation = ImpellerFonts.Generation;
		ImpellerAccessibilitySettings.TextScale = 1.5;
		Assert.NotEqual(generation, ImpellerFonts.Generation);
		var after = new TextLayout("Scaled text", style, new TextLayoutOptions()).Size;
		var unscaled = new TextLayout("Scaled text", fixedStyle, new TextLayoutOptions()).Size;
		Assert.InRange(after.Width / before.Width, 1.4, 1.6);
		Assert.InRange(after.Height / before.Height, 1.3, 1.7);
		Assert.Equal(before.Width, unscaled.Width, 3);
	}

	[Fact]
	public void FontAutoScalingEnabledFalseOptsOut()
	{
		Assert.True(TextStyle.From(Microsoft.Maui.Font.OfSize(null, 14), RenderColors.Black).AutoScale);
		Assert.False(TextStyle.From(Microsoft.Maui.Font.OfSize(null, 14, enableScaling: false), RenderColors.Black).AutoScale);
	}

	[Fact]
	public void BoldTextMakesTextHeavier()
	{
		Assert.Equal(400, TestFonts.Style().ForAccessibility().FontWeight);
		ImpellerAccessibilitySettings.BoldText = true;
		Assert.Equal(600, TestFonts.Style().ForAccessibility().FontWeight);
		Assert.Equal(900, (TestFonts.Style() with { FontWeight = 800 }).ForAccessibility().FontWeight);
	}
}
