using Android.Content;
using Android.App;
using Android.Content.Res;
using Android.Provider;
using Android.Views.Accessibility;

namespace Microsoft.Maui.Platform.Impeller.Android;

/// <summary>
/// Feeds Android's accessibility settings to <see cref="ImpellerAccessibilitySettings"/>: animations off (the animator
/// duration scale at 0, Settings › Accessibility › Remove animations), high-contrast text, the font size (font scale),
/// bold text (font weight adjustment, API 31), contrast (API 34), and whether TalkBack or another spoken-feedback
/// service runs. Read at start, on every configuration change and when accessibility services come and go.
/// </summary>
static class AndroidAccessibilitySettings
{
	static AccessibilityManager? s_manager;
	static Listener? s_listener;

	public static void Start(Context context)
	{
		Read(context, context.Resources?.Configuration);
		if (s_listener is not null)
			return;
		s_manager = context.GetSystemService(Context.AccessibilityService) as AccessibilityManager;
		s_listener = new Listener(context.ApplicationContext ?? context);
		s_manager?.AddAccessibilityStateChangeListener(s_listener);
		s_manager?.AddTouchExplorationStateChangeListener(s_listener);
	}

	/// <summary>The activity's configuration changed (font scale, bold text, contrast).</summary>
	public static void OnConfigurationChanged(Context context, Configuration? configuration) => Read(context, configuration);

	static void Read(Context context, Configuration? configuration)
	{
		var resolver = context.ContentResolver;
		var animatorScale = resolver is null ? 1f : Settings.Global.GetFloat(resolver, Settings.Global.AnimatorDurationScale, 1f);
		var highContrastText = resolver is not null && Settings.Secure.GetInt(resolver, "high_text_contrast_enabled", 0) == 1;
		var contrast = false;
		if (OperatingSystem.IsAndroidVersionAtLeast(34) && context.GetSystemService(Context.UiModeService) is UiModeManager uiMode)
			contrast = uiMode.Contrast > 0.5f;
		var bold = OperatingSystem.IsAndroidVersionAtLeast(31) && configuration is { FontWeightAdjustment: > 0 };
		var manager = s_manager ?? context.GetSystemService(Context.AccessibilityService) as AccessibilityManager;
		ImpellerAccessibilitySettings.Update(
			reduceMotion: animatorScale == 0,
			increaseContrast: highContrastText || contrast,
			boldText: bold,
			textScale: configuration?.FontScale is > 0 and var scale ? scale : 1,
			screenReader: manager is { IsEnabled: true, IsTouchExplorationEnabled: true });
	}

	sealed class Listener(Context context) : Java.Lang.Object, AccessibilityManager.IAccessibilityStateChangeListener, AccessibilityManager.ITouchExplorationStateChangeListener
	{
		public void OnAccessibilityStateChanged(bool enabled) => Read(context, context.Resources?.Configuration);

		public void OnTouchExplorationStateChanged(bool enabled) => Read(context, context.Resources?.Configuration);
	}
}
