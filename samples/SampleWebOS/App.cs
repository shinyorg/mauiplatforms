using Microsoft.Maui.Platform.Web.WebOS;

namespace SampleWebOS;

public class App : Application
{
	public App()
	{
		UserAppTheme = AppTheme.Dark;
		Resources.Add(new Style(typeof(Label)) { Setters = { new Setter { Property = Label.FontFamilyProperty, Value = Theme.Font } } });
		Resources.Add(new Style(typeof(Button)) { Setters = { new Setter { Property = Button.FontFamilyProperty, Value = Theme.Font } } });
		Resources.Add(new Style(typeof(Entry)) { Setters = { new Setter { Property = Entry.FontFamilyProperty, Value = Theme.Font } } });
		// A white ring around the focused card or button (which also grows: Theme.GrowOnFocus).
		_ = WebOSRemote.SetFocusRingAsync(Colors.White, 4);
	}

	protected override Window CreateWindow(IActivationState? activationState)
		=> new(new NavigationPage(new HomePage()) { BarBackgroundColor = Theme.Background, BarTextColor = Theme.Foreground })
		{
			Title = "MAUI TV",
		};
}
