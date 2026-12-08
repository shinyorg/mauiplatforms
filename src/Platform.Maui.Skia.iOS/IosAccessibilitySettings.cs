using Foundation;
using UIKit;

namespace Microsoft.Maui.Platform.Skia.iOS;

/// <summary>
/// Feeds iOS's accessibility settings to <see cref="SkiaAccessibilitySettings"/>: Reduce Motion, Increase Contrast
/// (darker system colors), Reduce Transparency, Bold Text, VoiceOver, and the Dynamic Type size as a text scale (the
/// body style's size at the current content size category over its size at Large, the default), again whenever they
/// change.
/// </summary>
static class IosAccessibilitySettings
{
	static readonly List<NSObject> s_observers = new();

	public static void Start()
	{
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
		SkiaAccessibilitySettings.Update(
			reduceMotion: UIAccessibility.IsReduceMotionEnabled,
			increaseContrast: UIAccessibility.DarkerSystemColorsEnabled,
			reduceTransparency: UIAccessibility.IsReduceTransparencyEnabled,
			boldText: UIAccessibility.IsBoldTextEnabled,
			textScale: TextScale(),
			screenReader: UIAccessibility.IsVoiceOverRunning);
	}

	/// <summary>The body text size now over its size at the default category (Large): 1 by default, up to about 3.1.</summary>
	static double TextScale()
	{
		using var large = UITraitCollection.Create(UIContentSizeCategory.Large);
		var current = UIFont.GetPreferredFontForTextStyle(UIFontTextStyle.Body).PointSize;
		var standard = UIFont.GetPreferredFontForTextStyle(UIFontTextStyle.Body, large).PointSize;
		return standard > 0 ? current / standard : 1;
	}
}
