namespace SampleLibrary;

/// <summary>A control from the library: its image is a library MauiImage, its text comes from <see cref="Greeter"/>.</summary>
public class GreetingView : HorizontalStackLayout
{
	readonly Label _label = new() { VerticalOptions = LayoutOptions.Center, AutomationId = "LibraryGreeting" };

	public GreetingView()
	{
		Spacing = 12;
		HorizontalOptions = LayoutOptions.Center;
		Children.Add(new Image { Source = "library_badge.png", WidthRequest = 32, HeightRequest = 32, AutomationId = "LibraryBadge" });
		Children.Add(_label);
		Loaded += async (_, _) => _label.Text = await Greeter.GreetAsync("MAUI");
	}
}
