using Microsoft.Maui.Controls;

namespace SampleGraphics;

public class App : Application
{
	public App()
	{
		Resources = Theme.CreateResources();
		// UXDivers Popups' theme and styles: the Shiny Shell demo's UXDivers dialogs are built from them.
		Resources.MergedDictionaries.Add(new UXDivers.Popups.Maui.Controls.DarkTheme());
		Resources.MergedDictionaries.Add(new UXDivers.Popups.Maui.Controls.PopupStyles());
		Theme.Apply(Resources, RequestedTheme);
		RequestedThemeChanged += (_, e) => Theme.Apply(Resources, e.RequestedTheme);
	}

	protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
	{
		// MG_START_PAGE=conformance: the accessibility conformance fixture alone (the host accessibility tests read it).
		if (Environment.GetEnvironmentVariable("MG_START_PAGE") == "conformance")
			return new Window(new Pages.AccessibilityConformancePage()) { Title = Pages.AccessibilityConformancePage.PageTitle };
		// MG_START_PAGE=shell: the Shell demo (flyout open) alone, for checking the flyout where input can't be scripted.
		if (Environment.GetEnvironmentVariable("MG_START_PAGE") == "shell")
			return new Window(new Pages.DemoShell()) { Title = "Shell Demo" };
		var window = new Window(new MainShell()) { Title = "MAUI Graphics Gallery" };
		// The animated app background picked on the Animated Backgrounds page, behind every page.
		AppBackground.Attach(window);
		return window;
	}
}
