namespace SampleSingle;

public class App : Application
{
	protected override Window CreateWindow(IActivationState? activationState)
		=> new(new NavigationPage(new MainPage())) { Title = "MAUI Single Project" };
}
