using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// Accessibility the Impeller backend reads that .NET MAUI has no API for (yet): live regions, landmarks, an explicit role,
/// expanded state, required and invalid fields. Attached properties, set from XAML or code
/// (<c>ImpellerSemanticProperties.SetLiveSetting(label, ImpellerLiveSetting.Polite)</c>); every host bridge passes them on.
/// They are specific to this backend: other MAUI backends ignore them.
/// </summary>
public static class ImpellerSemanticProperties
{
	/// <summary>Speaks the view's updates: Polite (after the screen reader finishes) or Assertive (at once).</summary>
	public static readonly BindableProperty LiveSettingProperty =
		BindableProperty.CreateAttached("ImpellerLiveSetting", typeof(ImpellerLiveSetting), typeof(ImpellerSemanticProperties), ImpellerLiveSetting.Off);

	/// <summary>A landmark the view marks (navigation, main, search ...), for landmark navigation.</summary>
	public static readonly BindableProperty LandmarkProperty =
		BindableProperty.CreateAttached("ImpellerLandmark", typeof(ImpellerLandmark), typeof(ImpellerSemanticProperties), ImpellerLandmark.None);

	/// <summary>The role the view reads as, winning over the control's own (None: no node of its own, its children still read).</summary>
	public static readonly BindableProperty RoleProperty =
		BindableProperty.CreateAttached("ImpellerSemanticRole", typeof(ImpellerSemanticRole?), typeof(ImpellerSemanticProperties), null);

	/// <summary>Expanded (true) or collapsed (false), for a view that shows and hides content (an expander's header).</summary>
	public static readonly BindableProperty IsExpandedProperty =
		BindableProperty.CreateAttached("ImpellerIsExpanded", typeof(bool?), typeof(ImpellerSemanticProperties), null);

	/// <summary>A field the form needs filled in.</summary>
	public static readonly BindableProperty IsRequiredProperty =
		BindableProperty.CreateAttached("ImpellerIsRequired", typeof(bool), typeof(ImpellerSemanticProperties), false);

	/// <summary>The error of an invalid value (null or empty while valid).</summary>
	public static readonly BindableProperty ErrorTextProperty =
		BindableProperty.CreateAttached("ImpellerErrorText", typeof(string), typeof(ImpellerSemanticProperties), null);

	/// <summary>Keyboard Tab order: lower first, ties in reading order (.NET MAUI 11 has no TabIndex of its own).</summary>
	public static readonly BindableProperty TabIndexProperty =
		BindableProperty.CreateAttached("ImpellerTabIndex", typeof(int), typeof(ImpellerSemanticProperties), 0);

	/// <summary>False to leave the view out of the Tab order (it still takes focus by click or from code).</summary>
	public static readonly BindableProperty IsTabStopProperty =
		BindableProperty.CreateAttached("ImpellerIsTabStop", typeof(bool), typeof(ImpellerSemanticProperties), true);

	public static int GetTabIndex(BindableObject view) => (int)view.GetValue(TabIndexProperty);
	public static void SetTabIndex(BindableObject view, int value) => view.SetValue(TabIndexProperty, value);

	public static bool GetIsTabStop(BindableObject view) => (bool)view.GetValue(IsTabStopProperty);
	public static void SetIsTabStop(BindableObject view, bool value) => view.SetValue(IsTabStopProperty, value);

	public static ImpellerLiveSetting GetLiveSetting(BindableObject view) => (ImpellerLiveSetting)view.GetValue(LiveSettingProperty);
	public static void SetLiveSetting(BindableObject view, ImpellerLiveSetting value) => view.SetValue(LiveSettingProperty, value);

	public static ImpellerLandmark GetLandmark(BindableObject view) => (ImpellerLandmark)view.GetValue(LandmarkProperty);
	public static void SetLandmark(BindableObject view, ImpellerLandmark value) => view.SetValue(LandmarkProperty, value);

	public static ImpellerSemanticRole? GetRole(BindableObject view) => (ImpellerSemanticRole?)view.GetValue(RoleProperty);
	public static void SetRole(BindableObject view, ImpellerSemanticRole? value) => view.SetValue(RoleProperty, value);

	public static bool? GetIsExpanded(BindableObject view) => (bool?)view.GetValue(IsExpandedProperty);
	public static void SetIsExpanded(BindableObject view, bool? value) => view.SetValue(IsExpandedProperty, value);

	public static bool GetIsRequired(BindableObject view) => (bool)view.GetValue(IsRequiredProperty);
	public static void SetIsRequired(BindableObject view, bool value) => view.SetValue(IsRequiredProperty, value);

	public static string? GetErrorText(BindableObject view) => (string?)view.GetValue(ErrorTextProperty);
	public static void SetErrorText(BindableObject view, string? value) => view.SetValue(ErrorTextProperty, value);

}

/// <summary>Accessibility calls on MAUI views that reach the Impeller backend's bridges.</summary>
public static class ImpellerSemanticExtensions
{
	/// <summary>
	/// Moves the screen reader's cursor to the view, as <c>SemanticExtensions.SetSemanticFocus</c> does on the native
	/// backends. MAUI's own extension expects a native view on iOS and Android (it throws for a drawn view) and does
	/// nothing on the other targets, so call this one in a Impeller app. Returns false when no bridge took it.
	/// </summary>
	public static bool SetImpellerSemanticFocus(this IView view)
		=> view.Handler?.PlatformView is ImpellerView { Root: { } root } node && root.RequestSemanticFocus(node);

	/// <summary>Speaks <paramref name="text"/> through the window's bridge (the active window when the view isn't in one).</summary>
	public static bool Announce(this IView view, string text, ImpellerLiveSetting politeness = ImpellerLiveSetting.Polite)
		=> view.Handler?.PlatformView is ImpellerView { Root: { } root } && root.Announce(text, politeness);
}

/// <summary>
/// SemanticScreenReader for the Impeller hosts: announcements go to the active window's accessibility bridge (through
/// <see cref="ImpellerRoot.Announce"/> and <see cref="ImpellerSemanticsMonitor.Requested"/>), and to the host's own
/// implementation when no bridge takes them.
/// </summary>
public sealed class ImpellerSemanticScreenReader(Microsoft.Maui.Accessibility.ISemanticScreenReader? fallback) : Microsoft.Maui.Accessibility.ISemanticScreenReader
{
	public void Announce(string text)
	{
		if (string.IsNullOrEmpty(text))
			return;
		if (!TryAnnounce(text))
			fallback?.Announce(text);
	}

	/// <summary>Announces through the active window's bridge; false when there is none (or it didn't take it).</summary>
	public static bool TryAnnounce(string text, ImpellerLiveSetting politeness = ImpellerLiveSetting.Polite)
	{
		if (Microsoft.Maui.IPlatformApplication.Current is not ImpellerMauiApplication app)
			return false;
		var window = app.ActiveWindow ?? app.Windows.FirstOrDefault();
		return window?.Handler?.PlatformView is ImpellerRoot root && root.Announce(text, politeness);
	}
}
