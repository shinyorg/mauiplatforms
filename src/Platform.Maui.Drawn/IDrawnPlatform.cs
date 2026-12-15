using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.Drawn;

/// <summary>
/// The backend-wide hooks a drawn control (or an adapter for someone else's control) needs beyond its own node.
/// Each backend adapter registers one; <see cref="DrawnPlatform.Current"/> is the app's.
/// </summary>
public interface IDrawnPlatform
{
	/// <summary>The backend's name: "Skia", "Impeller", "Maui.Graphics" or "Native".</summary>
	string Backend { get; }

	/// <summary>
	/// Every window's keys before the focused control sees them (as native platforms deliver accelerators). Null on
	/// backends without such a hook.
	/// </summary>
	event EventHandler<DrawnPreviewKeyEventArgs>? PreviewKey;

	/// <summary>True on Apple platforms (⌘ is the command key), including a browser on a Mac.</summary>
	bool IsApple { get; }

	/// <summary>
	/// Shows or hides the backend's own frame and focus ring around a text field (an Entry or Editor drawn inside a
	/// control's own border). <paramref name="target"/> is the field's handler or its platform view. False when it isn't a
	/// field this backend draws.
	/// </summary>
	bool SetFieldFrame(object target, bool visible);

	/// <summary>
	/// Lets a mouse drag a ScrollView's content (a carousel swiped with the mouse); by default only touch and pen drag it.
	/// <paramref name="target"/> is the ScrollView's handler or platform view. False when it isn't a scroll view of this backend.
	/// </summary>
	bool SetScrollMouseDrag(object target, bool allow);

	/// <summary>The host's video players and cameras, or null on a host without them (and on stock .NET MAUI).</summary>
	Media.IDrawnMediaPlatform? Media { get; }

	/// <summary>Test and tooling access to the backend's windows (null on stock .NET MAUI, which has its own).</summary>
	Automation.IDrawnAutomation? Automation { get; }
}

/// <summary>The app's <see cref="IDrawnPlatform"/>, and facts about the platform drawn controls run on.</summary>
public static class DrawnPlatform
{
	static IDrawnPlatform? s_current;

	/// <summary>The backend adapter the app set up (UseDrawnSkia, UseDrawnImpeller, UseDrawnGraphics or UseDrawnNative).</summary>
	public static IDrawnPlatform Current
		=> s_current ?? throw new InvalidOperationException("No drawn backend is set up: call UseDrawnSkia(), UseDrawnImpeller(), UseDrawnGraphics() or UseDrawnNative() on the MauiAppBuilder.");

	/// <summary>The current platform, or null before a backend adapter is set up.</summary>
	public static IDrawnPlatform? CurrentOrNull => s_current;

	/// <summary>True on Apple platforms (⌘ is the command key), including a browser on a Mac.</summary>
	public static bool IsApple => s_current?.IsApple ?? IsAppleOperatingSystem;

	internal static bool IsAppleOperatingSystem
		=> OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst() || OperatingSystem.IsTvOS();

	/// <summary>Called by a backend adapter when the app is set up.</summary>
	public static void SetCurrent(IDrawnPlatform platform) => s_current = platform;

	/// <summary>The app's backend adapter's handler factory, or null before one is set up.</summary>
	internal static IDrawnHandlerFactory? Factory { get; set; }

	/// <summary>The view's ancestors, nearest first.</summary>
	public static IEnumerable<Element> Ancestors(this Element element)
	{
		for (var parent = element.Parent; parent is not null; parent = parent.Parent)
			yield return parent;
	}
}
