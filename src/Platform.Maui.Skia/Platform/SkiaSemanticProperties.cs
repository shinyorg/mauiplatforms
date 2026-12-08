using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.Skia;

/// <summary>
/// Accessibility the Skia backend reads that .NET MAUI has no API for (yet): live regions, landmarks, an explicit role,
/// expanded state, required and invalid fields. Attached properties, set from XAML or code
/// (<c>SkiaSemanticProperties.SetLiveSetting(label, SkiaLiveSetting.Polite)</c>); every host bridge passes them on.
/// They are specific to this backend: other MAUI backends ignore them.
/// </summary>
public static class SkiaSemanticProperties
{
	/// <summary>Speaks the view's updates: Polite (after the screen reader finishes) or Assertive (at once).</summary>
	public static readonly BindableProperty LiveSettingProperty =
		BindableProperty.CreateAttached("SkiaLiveSetting", typeof(SkiaLiveSetting), typeof(SkiaSemanticProperties), SkiaLiveSetting.Off);

	/// <summary>A landmark the view marks (navigation, main, search ...), for landmark navigation.</summary>
	public static readonly BindableProperty LandmarkProperty =
		BindableProperty.CreateAttached("SkiaLandmark", typeof(SkiaLandmark), typeof(SkiaSemanticProperties), SkiaLandmark.None);

	/// <summary>The role the view reads as, winning over the control's own (None: no node of its own, its children still read).</summary>
	public static readonly BindableProperty RoleProperty =
		BindableProperty.CreateAttached("SkiaSemanticRole", typeof(SkiaSemanticRole?), typeof(SkiaSemanticProperties), null);

	/// <summary>Expanded (true) or collapsed (false), for a view that shows and hides content (an expander's header).</summary>
	public static readonly BindableProperty IsExpandedProperty =
		BindableProperty.CreateAttached("SkiaIsExpanded", typeof(bool?), typeof(SkiaSemanticProperties), null);

	/// <summary>A field the form needs filled in.</summary>
	public static readonly BindableProperty IsRequiredProperty =
		BindableProperty.CreateAttached("SkiaIsRequired", typeof(bool), typeof(SkiaSemanticProperties), false);

	/// <summary>The error of an invalid value (null or empty while valid).</summary>
	public static readonly BindableProperty ErrorTextProperty =
		BindableProperty.CreateAttached("SkiaErrorText", typeof(string), typeof(SkiaSemanticProperties), null);

	/// <summary>Keyboard Tab order: lower first, ties in reading order (.NET MAUI 11 has no TabIndex of its own).</summary>
	public static readonly BindableProperty TabIndexProperty =
		BindableProperty.CreateAttached("SkiaTabIndex", typeof(int), typeof(SkiaSemanticProperties), 0);

	/// <summary>False to leave the view out of the Tab order (it still takes focus by click or from code).</summary>
	public static readonly BindableProperty IsTabStopProperty =
		BindableProperty.CreateAttached("SkiaIsTabStop", typeof(bool), typeof(SkiaSemanticProperties), true);

	public static int GetTabIndex(BindableObject view) => (int)view.GetValue(TabIndexProperty);
	public static void SetTabIndex(BindableObject view, int value) => view.SetValue(TabIndexProperty, value);

	public static bool GetIsTabStop(BindableObject view) => (bool)view.GetValue(IsTabStopProperty);
	public static void SetIsTabStop(BindableObject view, bool value) => view.SetValue(IsTabStopProperty, value);

	public static SkiaLiveSetting GetLiveSetting(BindableObject view) => (SkiaLiveSetting)view.GetValue(LiveSettingProperty);
	public static void SetLiveSetting(BindableObject view, SkiaLiveSetting value) => view.SetValue(LiveSettingProperty, value);

	public static SkiaLandmark GetLandmark(BindableObject view) => (SkiaLandmark)view.GetValue(LandmarkProperty);
	public static void SetLandmark(BindableObject view, SkiaLandmark value) => view.SetValue(LandmarkProperty, value);

	public static SkiaSemanticRole? GetRole(BindableObject view) => (SkiaSemanticRole?)view.GetValue(RoleProperty);
	public static void SetRole(BindableObject view, SkiaSemanticRole? value) => view.SetValue(RoleProperty, value);

	public static bool? GetIsExpanded(BindableObject view) => (bool?)view.GetValue(IsExpandedProperty);
	public static void SetIsExpanded(BindableObject view, bool? value) => view.SetValue(IsExpandedProperty, value);

	public static bool GetIsRequired(BindableObject view) => (bool)view.GetValue(IsRequiredProperty);
	public static void SetIsRequired(BindableObject view, bool value) => view.SetValue(IsRequiredProperty, value);

	public static string? GetErrorText(BindableObject view) => (string?)view.GetValue(ErrorTextProperty);
	public static void SetErrorText(BindableObject view, string? value) => view.SetValue(ErrorTextProperty, value);

}

/// <summary>Accessibility calls on MAUI views that reach the Skia backend's bridges.</summary>
public static class SkiaSemanticExtensions
{
	/// <summary>
	/// Moves the screen reader's cursor to the view, as <c>SemanticExtensions.SetSemanticFocus</c> does on the native
	/// backends. MAUI's own extension expects a native view on iOS and Android (it throws for a drawn view) and does
	/// nothing on the other targets, so call this one in a Skia app. Returns false when no bridge took it.
	/// </summary>
	public static bool SetSkiaSemanticFocus(this IView view)
		=> view.Handler?.PlatformView is SkiaView { Root: { } root } node && root.RequestSemanticFocus(node);

	/// <summary>Speaks <paramref name="text"/> through the window's bridge (the active window when the view isn't in one).</summary>
	public static bool Announce(this IView view, string text, SkiaLiveSetting politeness = SkiaLiveSetting.Polite)
		=> view.Handler?.PlatformView is SkiaView { Root: { } root } && root.Announce(text, politeness);
}

/// <summary>
/// SemanticScreenReader for the Skia hosts: announcements go to the active window's accessibility bridge (through
/// <see cref="SkiaRoot.Announce"/> and <see cref="SkiaSemanticsMonitor.Requested"/>), and to the host's own
/// implementation when no bridge takes them.
/// </summary>
public sealed class SkiaSemanticScreenReader(Microsoft.Maui.Accessibility.ISemanticScreenReader? fallback) : Microsoft.Maui.Accessibility.ISemanticScreenReader
{
	public void Announce(string text)
	{
		if (string.IsNullOrEmpty(text))
			return;
		if (!TryAnnounce(text))
			fallback?.Announce(text);
	}

	/// <summary>Announces through the active window's bridge; false when there is none (or it didn't take it).</summary>
	public static bool TryAnnounce(string text, SkiaLiveSetting politeness = SkiaLiveSetting.Polite)
	{
		if (Microsoft.Maui.IPlatformApplication.Current is not SkiaMauiApplication app)
			return false;
		var window = app.ActiveWindow ?? app.Windows.FirstOrDefault();
		return window?.Handler?.PlatformView is SkiaRoot root && root.Announce(text, politeness);
	}
}
