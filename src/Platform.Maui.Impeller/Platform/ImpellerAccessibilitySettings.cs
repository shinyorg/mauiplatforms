using Microsoft.Maui.Animations;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// The system's accessibility preferences, as the host reads them (macOS NSWorkspace, iOS UIAccessibility, Android
/// Settings and Configuration, the browser's media queries; Linux and Windows hosts: to do). The core honors them:
/// MAUI animations and the drawn transitions finish at once under <see cref="ReduceMotion"/>, <see cref="ImpellerTheme"/>
/// switches to its high-contrast tokens under <see cref="IncreaseContrast"/>, and text grows by <see cref="TextScale"/>
/// (and gets heavier with <see cref="BoldText"/>) wherever the font allows auto scaling (FontAutoScalingEnabled).
/// Process-wide; set on the UI thread. Apps can read them too (and set them, to test a page under each).
/// </summary>
public static class ImpellerAccessibilitySettings
{
	static bool s_reduceMotion;
	static bool s_increaseContrast;
	static bool s_reduceTransparency;
	static bool s_boldText;
	static double s_textScale = 1;
	static bool s_screenReader;

	/// <summary>Animations and motion effects should be cut or replaced by fades.</summary>
	public static bool ReduceMotion { get => s_reduceMotion; set => Set(ref s_reduceMotion, value, contentChanged: false); }

	/// <summary>Stronger contrast (macOS Increase Contrast, iOS Darker System Colors, Android high-contrast text, forced colors on the web).</summary>
	public static bool IncreaseContrast { get => s_increaseContrast; set => Set(ref s_increaseContrast, value, contentChanged: true); }

	/// <summary>Translucent surfaces should be opaque.</summary>
	public static bool ReduceTransparency { get => s_reduceTransparency; set => Set(ref s_reduceTransparency, value, contentChanged: true); }

	/// <summary>Text should be heavier (iOS Bold Text, Android font weight adjustment).</summary>
	public static bool BoldText { get => s_boldText; set => Set(ref s_boldText, value, contentChanged: true); }

	/// <summary>The system's text size factor (iOS Dynamic Type, Android font scale, the browser's text size), 1 by default.</summary>
	public static double TextScale
	{
		get => s_textScale;
		set
		{
			var scale = double.IsFinite(value) && value > 0 ? Math.Clamp(value, 0.5, 4) : 1;
			if (Math.Abs(scale - s_textScale) < 0.001)
				return;
			s_textScale = scale;
			Raise(contentChanged: true);
		}
	}

	static Func<double, double>? s_fontSizeScaler;

	/// <summary>
	/// The size text of a given size is drawn at under the system's text size, for platforms that don't scale every
	/// size by one factor: iOS Dynamic Type grows small text less than body text, and rounds to whole points
	/// (UIFontMetrics), as MAUI's native backend scales fonts. Null (the default): the size times <see cref="TextScale"/>.
	/// Set by the host; it is only asked while <see cref="TextScale"/> isn't 1, so it may assume the system's text size
	/// isn't the default.
	/// </summary>
	public static Func<double, double>? FontSizeScaler
	{
		get => s_fontSizeScaler;
		set
		{
			if (s_fontSizeScaler == value)
				return;
			s_fontSizeScaler = value;
			if (Math.Abs(s_textScale - 1) >= 0.001)
				Raise(contentChanged: true);
		}
	}

	/// <summary>The size text of <paramref name="size"/> is drawn at under the system's text size (<see cref="FontSizeScaler"/>).</summary>
	public static double ScaleFontSize(double size)
	{
		if (Math.Abs(s_textScale - 1) < 0.001 || !(size > 0))
			return size;
		var scaled = s_fontSizeScaler?.Invoke(size) ?? size * s_textScale;
		return double.IsFinite(scaled) && scaled > 0 ? scaled : size * s_textScale;
	}

	/// <summary>A screen reader is running (VoiceOver, TalkBack, NVDA ...), where the host can tell.</summary>
	public static bool IsScreenReaderRunning { get => s_screenReader; set => Set(ref s_screenReader, value, contentChanged: false); }

	/// <summary>Raised after any setting changed (on the thread that set it). Windows relayout and repaint as needed.</summary>
	public static event EventHandler? Changed;

	/// <summary>A duration for a drawn transition: zero under <see cref="ReduceMotion"/>.</summary>
	public static TimeSpan AnimationDuration(TimeSpan duration) => s_reduceMotion ? TimeSpan.Zero : duration;

	/// <summary>Sets several at once, raising <see cref="Changed"/> once (hosts call it when the system's settings change).</summary>
	public static void Update(bool? reduceMotion = null, bool? increaseContrast = null, bool? reduceTransparency = null, bool? boldText = null, double? textScale = null, bool? screenReader = null)
	{
		var before = (s_reduceMotion, s_increaseContrast, s_reduceTransparency, s_boldText, s_textScale, s_screenReader);
		s_reduceMotion = reduceMotion ?? s_reduceMotion;
		s_increaseContrast = increaseContrast ?? s_increaseContrast;
		s_reduceTransparency = reduceTransparency ?? s_reduceTransparency;
		s_boldText = boldText ?? s_boldText;
		s_textScale = textScale is { } scale && double.IsFinite(scale) && scale > 0 ? Math.Clamp(scale, 0.5, 4) : s_textScale;
		s_screenReader = screenReader ?? s_screenReader;
		if (before == (s_reduceMotion, s_increaseContrast, s_reduceTransparency, s_boldText, s_textScale, s_screenReader))
			return;
		var contentChanged = before.Item2 != s_increaseContrast || before.Item3 != s_reduceTransparency || before.Item4 != s_boldText || Math.Abs(before.Item5 - s_textScale) >= 0.001;
		Raise(contentChanged);
	}

	static void Set(ref bool field, bool value, bool contentChanged)
	{
		if (field == value)
			return;
		field = value;
		Raise(contentChanged);
	}

	static void Raise(bool contentChanged)
	{
		// Text sizes and theme tokens changed: cached layouts and measures go (ImpellerFonts' generation), and every window
		// re-resolves its theme colors, relayouts and repaints.
		if (contentChanged)
		{
			ImpellerFonts.InvalidateForSettings();
			ImpellerTheme.RaiseChanged();
		}
		Changed?.Invoke(null, EventArgs.Empty);
	}
}

/// <summary>
/// Base of the hosts' MAUI tickers: under <see cref="ImpellerAccessibilitySettings.ReduceMotion"/> it reports the system's
/// animations as off, so MAUI's AnimationManager finishes every animation at once (as it does on Android when the
/// animator duration scale is 0).
/// </summary>
public abstract class ImpellerTicker : Ticker
{
	protected ImpellerTicker()
	{
		SystemEnabled = !ImpellerAccessibilitySettings.ReduceMotion;
		ImpellerAccessibilitySettings.Changed += (_, _) => SystemEnabled = !ImpellerAccessibilitySettings.ReduceMotion;
	}
}
