using Microsoft.Maui.Controls;

namespace SampleGallery;

public class App : Application
{
	public App()
	{
		Resources = new ResourceDictionary();
		// UXDivers Popups' theme and styles: the Shiny Shell demo's UXDivers dialogs are built from them.
		Resources.MergedDictionaries.Add(new UXDivers.Popups.Maui.Controls.DarkTheme());
		Resources.MergedDictionaries.Add(new UXDivers.Popups.Maui.Controls.PopupStyles());
		// The gallery's own styles, or the Platform.Maui.Themes theme picked last time; then the color tokens.
		GalleryThemes.Initialize(this);
		RequestedThemeChanged += (_, e) => Theme.Apply(Resources, e.RequestedTheme);
	}

	protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
	{
#if DRAWN
		// <BACKEND>_START_PAGE (SKIA_START_PAGE, IMPELLER_START_PAGE, MG_START_PAGE) opens one page alone:
		switch (Environment.GetEnvironmentVariable(Backend.EnvironmentPrefix + "_START_PAGE"))
		{
			// conformance: the accessibility conformance fixture (the host accessibility tests read it).
			case "conformance":
				return new Window(new Pages.AccessibilityConformancePage()) { Title = Pages.AccessibilityConformancePage.PageTitle };
			// shell: the Shell demo (flyout open), for checking the flyout where input can't be scripted.
			case "shell":
				return new Window(new Pages.DemoShell()) { Title = "Shell Demo" };
			// page-background: a window whose only page is colored by its BackgroundColor.
			case "page-background":
				return new Window(new Pages.PageBackgroundPage()) { Title = "Page Background" };
			// plain: a window whose only page sets no background (the theme's shows).
			case "plain":
				return new Window(new ContentPage { Content = new Label { Text = "A page with no background", Margin = new Microsoft.Maui.Thickness(24) } }) { Title = "Plain Page" };
		}
#endif
		var window = new Window(new MainShell()) { Title = Backend.GalleryTitle };
#if DRAWN
		// <BACKEND>_AUTH: a WebAuthenticator sign-in on a native head.
		GalleryAuth.StartFromEnvironment(window);
#endif
		// The animated app background picked on the Animated Backgrounds page, behind every page.
		AppBackground.Attach(window);
		return window;
	}
}
