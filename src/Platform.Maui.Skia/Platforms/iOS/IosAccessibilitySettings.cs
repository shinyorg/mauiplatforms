using System.Collections.Concurrent;
using Foundation;
using UIKit;

namespace Microsoft.Maui.Platform.Skia.iOS;

/// <summary>
/// Feeds iOS's accessibility settings to <see cref="SkiaAccessibilitySettings"/>: Reduce Motion, Increase Contrast
/// (darker system colors), Reduce Transparency, Bold Text, VoiceOver, and the Dynamic Type size as a text scale (the
/// body style's size at the current content size category over its size at Large, the default), again whenever they
/// change. Each font size scales as UIFontMetrics scales it (<see cref="ScaledSize"/>), as in MAUI's native backend.
/// </summary>
static class IosAccessibilitySettings
{
	static readonly List<NSObject> s_observers = new();
	static readonly ConcurrentDictionary<double, double> s_scaledSizes = new();

	public static void Start()
	{
		SkiaAccessibilitySettings.FontSizeScaler = ScaledSize;
		Read();
		if (s_observers.Count > 0)
			return;
		var center = NSNotificationCenter.DefaultCenter;
		foreach (var name in new[]
		{
			UIApplication.ReduceMotionStatusDidChangeNotification,
			UIApplication.DarkerSystemColorsStatusDidChangeNotification,
			UIApplication.ReduceTransparencyStatusDidChangeNotification,
			UIApplication.BoldTextStatusDidChangeNotification,
			UIApplication.VoiceOverStatusDidChangeNotification,
			UIApplication.ContentSizeCategoryChangedNotification,
		})
		{
			s_observers.Add(center.AddObserver(name, _ => Read()));
		}
	}

	static void Read()
	{
		s_scaledSizes.Clear();
		SkiaAccessibilitySettings.Update(
			reduceMotion: UIAccessibility.IsReduceMotionEnabled,
			increaseContrast: UIAccessibility.DarkerSystemColorsEnabled,
			reduceTransparency: UIAccessibility.IsReduceTransparencyEnabled,
			boldText: UIAccessibility.IsBoldTextEnabled,
			textScale: TextScale(),
			screenReader: UIAccessibility.IsVoiceOverRunning);
	}

	/// <summary>
	/// The size a font of <paramref name="size"/> points is drawn at under the current content size category, as MAUI's
	/// FontManager scales it (UIFontMetrics.DefaultMetrics.GetScaledFont): not one factor for every size (at XXL body
	/// text grows 17 to 20 but 14 to 17), and rounded to whole points. It depends on the size alone, not the font.
	/// </summary>
	static double ScaledSize(double size) => s_scaledSizes.GetOrAdd(size, static s =>
	{
		var font = UIFont.SystemFontOfSize((nfloat)s);
		return UIFontMetrics.DefaultMetrics.GetScaledFont(font!)?.PointSize ?? s;
	});

	/// <summary>The body text size now over its size at the default category (Large): 1 by default, up to about 3.1.</summary>
	static double TextScale()
	{
		using var large = UITraitCollection.Create(UIContentSizeCategory.Large);
		var current = UIFont.GetPreferredFontForTextStyle(UIFontTextStyle.Body)?.PointSize ?? 0;
		var standard = UIFont.GetPreferredFontForTextStyle(UIFontTextStyle.Body, large)?.PointSize ?? 0;
		return standard > 0 ? current / standard : 1;
	}
}
