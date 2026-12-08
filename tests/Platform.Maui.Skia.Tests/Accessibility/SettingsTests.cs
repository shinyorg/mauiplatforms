using Microsoft.Maui;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Text;
using Platform.Maui.Skia.Tests.Text;

namespace Platform.Maui.Skia.Tests.Accessibility;

/// <summary>The system preferences the hosts report, and the core honoring them.</summary>
[Collection("Skia app")]
public class SettingsTests : IDisposable
{
	public void Dispose() => SkiaAccessibilitySettings.Update(reduceMotion: false, increaseContrast: false, reduceTransparency: false, boldText: false, textScale: 1);

	[Fact]
	public void ReduceMotionTurnsMauiAnimationsOffAndDrawnTransitionsToZero()
	{
		var ticker = new TestTicker();
		Assert.True(ticker.IsSystemEnabled);
		var changes = 0;
		EventHandler count = (_, _) => changes++;
		SkiaAccessibilitySettings.Changed += count;
		SkiaAccessibilitySettings.ReduceMotion = true;
		SkiaAccessibilitySettings.Changed -= count;
		Assert.Equal(1, changes);
		Assert.False(ticker.IsSystemEnabled);
		Assert.Equal(TimeSpan.Zero, SkiaAccessibilitySettings.AnimationDuration(TimeSpan.FromMilliseconds(250)));
		SkiaAccessibilitySettings.ReduceMotion = false;
		Assert.True(ticker.IsSystemEnabled);
		Assert.Equal(TimeSpan.FromMilliseconds(250), SkiaAccessibilitySettings.AnimationDuration(TimeSpan.FromMilliseconds(250)));
	}

	[Fact]
	public void ScrollViewJumpsInsteadOfAnimatingUnderReduceMotion()
	{
		var host = new TestWindowHost(200, 200);
		var root = new SkiaRoot(host);
		host.Attach(root);
		root.OnHostResized();
		var scroll = new Microsoft.Maui.Platform.Skia.Controls.SkiaScrollView();
		root.SetContent(scroll, null);
		var content = new SkiaView();
		scroll.Add(content);
		content.Frame = new Microsoft.Maui.Graphics.Rect(0, 0, 200, 2000);
		scroll.Frame = new Microsoft.Maui.Graphics.Rect(0, 0, 200, 200);
		root.UpdateLayout();
		SkiaAccessibilitySettings.ReduceMotion = true;
		scroll.ScrollTo(0, 500, animated: true);
		Assert.Equal(500, scroll.ScrollOffset.Y);
	}

	[Fact]
	public void IncreaseContrastSwitchesToHighContrastTokens()
	{
		Assert.Same(SkiaTheme.Light, SkiaTheme.Current);
		var themeChanges = 0;
		EventHandler count = (_, _) => themeChanges++;
		SkiaTheme.Changed += count;
		SkiaAccessibilitySettings.IncreaseContrast = true;
		SkiaTheme.Changed -= count;
		Assert.Equal(1, themeChanges);
		Assert.Same(SkiaTheme.HighContrastLight, SkiaTheme.Current);
		Assert.True(SkiaTheme.Current.FocusRingWidth > SkiaTheme.Light.FocusRingWidth);
		SkiaAccessibilitySettings.ReduceTransparency = true;
		Assert.True(SkiaTheme.Current.Scrim.Alpha > SkiaTheme.HighContrastLight.Scrim.Alpha);
	}

	[Fact]
	public void TextScaleGrowsAutoScalingTextOnly()
	{
		var style = TestFonts.Style(20);
		var fixedStyle = style with { AutoScale = false };
		var before = new TextLayout("Scaled text", style, new TextLayoutOptions()).Size;
		var generation = SkiaFonts.Generation;
		SkiaAccessibilitySettings.TextScale = 1.5;
		Assert.NotEqual(generation, SkiaFonts.Generation);
		var after = new TextLayout("Scaled text", style, new TextLayoutOptions()).Size;
		var unscaled = new TextLayout("Scaled text", fixedStyle, new TextLayoutOptions()).Size;
		Assert.InRange(after.Width / before.Width, 1.4, 1.6);
		Assert.InRange(after.Height / before.Height, 1.3, 1.7);
		Assert.Equal(before.Width, unscaled.Width, 3);
	}

	[Fact]
	public void FontAutoScalingEnabledFalseOptsOut()
	{
		Assert.True(TextStyle.From(Microsoft.Maui.Font.OfSize(null, 14), SkiaSharp.SKColors.Black).AutoScale);
		Assert.False(TextStyle.From(Microsoft.Maui.Font.OfSize(null, 14, enableScaling: false), SkiaSharp.SKColors.Black).AutoScale);
	}

	[Fact]
	public void BoldTextMakesTextHeavier()
	{
		Assert.Equal(400, TestFonts.Style().ForAccessibility().FontWeight);
		SkiaAccessibilitySettings.BoldText = true;
		Assert.Equal(600, TestFonts.Style().ForAccessibility().FontWeight);
		Assert.Equal(900, (TestFonts.Style() with { FontWeight = 800 }).ForAccessibility().FontWeight);
	}
}
