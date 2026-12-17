namespace Platform.Maui.Themes;

/// <summary>
/// The resource keys the applied theme writes into the application's resources. Colors follow light and dark, so use
/// them as dynamic resources: <c>{DynamicResource Theme.Primary}</c> in XAML, or
/// <c>view.SetDynamicResource(Label.TextColorProperty, ThemeKeys.Primary)</c>. Each color also has a SolidColorBrush
/// under its key plus <see cref="BrushSuffix"/> (for Border.Stroke, Background).
/// </summary>
public static class ThemeKeys
{
	public const string BrushSuffix = ".Brush";

	public const string Background = "Theme.Background";
	public const string Surface = "Theme.Surface";
	public const string SurfaceContainer = "Theme.SurfaceContainer";
	public const string SurfaceVariant = "Theme.SurfaceVariant";
	public const string OnSurface = "Theme.OnSurface";
	public const string OnSurfaceVariant = "Theme.OnSurfaceVariant";
	public const string Outline = "Theme.Outline";
	public const string OutlineVariant = "Theme.OutlineVariant";
	public const string Primary = "Theme.Primary";
	public const string OnPrimary = "Theme.OnPrimary";
	public const string PrimaryContainer = "Theme.PrimaryContainer";
	public const string OnPrimaryContainer = "Theme.OnPrimaryContainer";
	public const string Secondary = "Theme.Secondary";
	public const string OnSecondary = "Theme.OnSecondary";
	public const string Error = "Theme.Error";
	public const string OnError = "Theme.OnError";
	public const string Success = "Theme.Success";
	public const string Warning = "Theme.Warning";
	public const string Scrim = "Theme.Scrim";
	public const string NavigationBar = "Theme.NavigationBar";
	public const string OnNavigationBar = "Theme.OnNavigationBar";
	public const string TabBar = "Theme.TabBar";
	public const string TabBarSelected = "Theme.TabBarSelected";
	public const string TabBarUnselected = "Theme.TabBarUnselected";
	public const string SwitchOn = "Theme.SwitchOn";
	public const string SwitchThumb = "Theme.SwitchThumb";
	public const string SliderThumb = "Theme.SliderThumb";
	public const string ActivityIndicator = "Theme.ActivityIndicator";
	public const string Disabled = "Theme.Disabled";
	public const string OnDisabled = "Theme.OnDisabled";

	// Not colors: fixed for the theme.
	public const string FontFamily = "Theme.FontFamily";
	public const string EmphasisFontFamily = "Theme.EmphasisFontFamily";
	public const string DisplaySize = "Theme.FontSize.Display";
	public const string HeadlineSize = "Theme.FontSize.Headline";
	public const string TitleSize = "Theme.FontSize.Title";
	public const string SubtitleSize = "Theme.FontSize.Subtitle";
	public const string BodySize = "Theme.FontSize.Body";
	public const string CaptionSize = "Theme.FontSize.Caption";
	public const string ButtonRadius = "Theme.Radius.Button";
	public const string CardRadius = "Theme.Radius.Card";
	public const string ControlRadius = "Theme.Radius.Control";

	/// <summary>The brush key of a color key.</summary>
	public static string Brush(string colorKey) => colorKey + BrushSuffix;
}
