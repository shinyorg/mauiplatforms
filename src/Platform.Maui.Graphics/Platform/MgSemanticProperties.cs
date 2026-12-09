using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.MauiGraphics;

/// <summary>
/// Accessibility the Mg backend reads that .NET MAUI has no API for (yet): live regions, landmarks, an explicit role,
/// expanded state, required and invalid fields. Attached properties, set from XAML or code
/// (<c>MgSemanticProperties.SetLiveSetting(label, MgLiveSetting.Polite)</c>); every host bridge passes them on.
/// They are specific to this backend: other MAUI backends ignore them.
/// </summary>
public static class MgSemanticProperties
{
	/// <summary>Speaks the view's updates: Polite (after the screen reader finishes) or Assertive (at once).</summary>
	public static readonly BindableProperty LiveSettingProperty =
		BindableProperty.CreateAttached("MgLiveSetting", typeof(MgLiveSetting), typeof(MgSemanticProperties), MgLiveSetting.Off);

	/// <summary>A landmark the view marks (navigation, main, search ...), for landmark navigation.</summary>
	public static readonly BindableProperty LandmarkProperty =
		BindableProperty.CreateAttached("MgLandmark", typeof(MgLandmark), typeof(MgSemanticProperties), MgLandmark.None);

	/// <summary>The role the view reads as, winning over the control's own (None: no node of its own, its children still read).</summary>
	public static readonly BindableProperty RoleProperty =
		BindableProperty.CreateAttached("MgSemanticRole", typeof(MgSemanticRole?), typeof(MgSemanticProperties), null);

	/// <summary>Expanded (true) or collapsed (false), for a view that shows and hides content (an expander's header).</summary>
	public static readonly BindableProperty IsExpandedProperty =
		BindableProperty.CreateAttached("MgIsExpanded", typeof(bool?), typeof(MgSemanticProperties), null);

	/// <summary>A field the form needs filled in.</summary>
	public static readonly BindableProperty IsRequiredProperty =
		BindableProperty.CreateAttached("MgIsRequired", typeof(bool), typeof(MgSemanticProperties), false);

	/// <summary>The error of an invalid value (null or empty while valid).</summary>
	public static readonly BindableProperty ErrorTextProperty =
		BindableProperty.CreateAttached("MgErrorText", typeof(string), typeof(MgSemanticProperties), null);

	/// <summary>Keyboard Tab order: lower first, ties in reading order (.NET MAUI 11 has no TabIndex of its own).</summary>
	public static readonly BindableProperty TabIndexProperty =
		BindableProperty.CreateAttached("MgTabIndex", typeof(int), typeof(MgSemanticProperties), 0);

	/// <summary>False to leave the view out of the Tab order (it still takes focus by click or from code).</summary>
	public static readonly BindableProperty IsTabStopProperty =
		BindableProperty.CreateAttached("MgIsTabStop", typeof(bool), typeof(MgSemanticProperties), true);

	public static int GetTabIndex(BindableObject view) => (int)view.GetValue(TabIndexProperty);
	public static void SetTabIndex(BindableObject view, int value) => view.SetValue(TabIndexProperty, value);

	public static bool GetIsTabStop(BindableObject view) => (bool)view.GetValue(IsTabStopProperty);
	public static void SetIsTabStop(BindableObject view, bool value) => view.SetValue(IsTabStopProperty, value);

	public static MgLiveSetting GetLiveSetting(BindableObject view) => (MgLiveSetting)view.GetValue(LiveSettingProperty);
	public static void SetLiveSetting(BindableObject view, MgLiveSetting value) => view.SetValue(LiveSettingProperty, value);

	public static MgLandmark GetLandmark(BindableObject view) => (MgLandmark)view.GetValue(LandmarkProperty);
	public static void SetLandmark(BindableObject view, MgLandmark value) => view.SetValue(LandmarkProperty, value);

	public static MgSemanticRole? GetRole(BindableObject view) => (MgSemanticRole?)view.GetValue(RoleProperty);
	public static void SetRole(BindableObject view, MgSemanticRole? value) => view.SetValue(RoleProperty, value);

	public static bool? GetIsExpanded(BindableObject view) => (bool?)view.GetValue(IsExpandedProperty);
	public static void SetIsExpanded(BindableObject view, bool? value) => view.SetValue(IsExpandedProperty, value);

	public static bool GetIsRequired(BindableObject view) => (bool)view.GetValue(IsRequiredProperty);
	public static void SetIsRequired(BindableObject view, bool value) => view.SetValue(IsRequiredProperty, value);

	public static string? GetErrorText(BindableObject view) => (string?)view.GetValue(ErrorTextProperty);
	public static void SetErrorText(BindableObject view, string? value) => view.SetValue(ErrorTextProperty, value);

}

/// <summary>Accessibility calls on MAUI views that reach the Mg backend's bridges.</summary>
public static class MgSemanticExtensions
{
	/// <summary>
	/// Moves the screen reader's cursor to the view, as <c>SemanticExtensions.SetSemanticFocus</c> does on the native
	/// backends. MAUI's own extension expects a native view on iOS and Android (it throws for a drawn view) and does
	/// nothing on the other targets, so call this one in a Mg app. Returns false when no bridge took it.
	/// </summary>
	public static bool SetMgSemanticFocus(this IView view)
		=> view.Handler?.PlatformView is MgView { Root: { } root } node && root.RequestSemanticFocus(node);

	/// <summary>Speaks <paramref name="text"/> through the window's bridge (the active window when the view isn't in one).</summary>
	public static bool Announce(this IView view, string text, MgLiveSetting politeness = MgLiveSetting.Polite)
		=> view.Handler?.PlatformView is MgView { Root: { } root } && root.Announce(text, politeness);
}

/// <summary>
/// SemanticScreenReader for the Mg hosts: announcements go to the active window's accessibility bridge (through
/// <see cref="MgRoot.Announce"/> and <see cref="MgSemanticsMonitor.Requested"/>), and to the host's own
/// implementation when no bridge takes them.
/// </summary>
public sealed class MgSemanticScreenReader(Microsoft.Maui.Accessibility.ISemanticScreenReader? fallback) : Microsoft.Maui.Accessibility.ISemanticScreenReader
{
	public void Announce(string text)
	{
		if (string.IsNullOrEmpty(text))
			return;
		if (!TryAnnounce(text))
			fallback?.Announce(text);
	}

	/// <summary>Announces through the active window's bridge; false when there is none (or it didn't take it).</summary>
	public static bool TryAnnounce(string text, MgLiveSetting politeness = MgLiveSetting.Polite)
	{
		if (Microsoft.Maui.IPlatformApplication.Current is not MgMauiApplication app)
			return false;
		var window = app.ActiveWindow ?? app.Windows.FirstOrDefault();
		return window?.Handler?.PlatformView is MgRoot root && root.Announce(text, politeness);
	}
}
