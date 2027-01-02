using AppKit;
using Foundation;

namespace Microsoft.Maui.Platform.Impeller.MacOS;

/// <summary>
/// Feeds the system's accessibility display options (System Settings › Accessibility › Display: Reduce motion,
/// Increase contrast, Reduce transparency) and VoiceOver's state to <see cref="ImpellerAccessibilitySettings"/>, and
/// again whenever they change. macOS has no system-wide text size, so the text scale stays 1.
/// </summary>
static class MacAccessibilitySettings
{
	static NSObject? s_observer;

	public static void Start()
	{
		Read();
		s_observer ??= NSWorkspace.SharedWorkspace.NotificationCenter.AddObserver(
			new NSString("NSWorkspaceAccessibilityDisplayOptionsDidChangeNotification"), _ => Read());
	}

	static void Read()
	{
		var workspace = NSWorkspace.SharedWorkspace;
		ImpellerAccessibilitySettings.Update(
			reduceMotion: workspace.AccessibilityDisplayShouldReduceMotion,
			increaseContrast: workspace.AccessibilityDisplayShouldIncreaseContrast,
			reduceTransparency: workspace.AccessibilityDisplayShouldReduceTransparency,
			screenReader: workspace.VoiceOverEnabled);
	}
}
