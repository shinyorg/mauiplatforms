using Platform.Maui.Themes;

namespace SampleSingle;

public class App : Application
{
	public App()
	{
		// Platform.Maui.Themes: start in Cupertino; the page's picker switches theme while the app runs.
		MauiThemes.Apply(MauiThemes.Cupertino, this);
	}

	protected override Window CreateWindow(IActivationState? activationState)
		=> new(new NavigationPage(new MainPage())) { Title = "MAUI Single Project" };
}
