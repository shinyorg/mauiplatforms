using Microsoft.Maui.Controls;

namespace SampleImpeller;

public class App : Application
{
	public App()
	{
		Resources = Theme.CreateResources();
		Theme.Apply(Resources, RequestedTheme);
		RequestedThemeChanged += (_, e) => Theme.Apply(Resources, e.RequestedTheme);
	}

	protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
	{
		// IMPELLER_START_PAGE=conformance: the accessibility conformance fixture alone (the host accessibility tests read it).
		if (Environment.GetEnvironmentVariable("IMPELLER_START_PAGE") == "conformance")
			return new Window(new Pages.AccessibilityConformancePage()) { Title = Pages.AccessibilityConformancePage.PageTitle };
		return new Window(new MainShell()) { Title = "MAUI Impeller Gallery" };
	}
}
