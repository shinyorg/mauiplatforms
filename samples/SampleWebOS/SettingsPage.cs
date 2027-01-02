using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Platform.Web.WebOS;

namespace SampleWebOS;

/// <summary>
/// Settings, kept with Essentials' Preferences (the browser's storage). Up and down move between the rows; a switch
/// toggles with OK, the volume slider takes left and right.
/// </summary>
public class SettingsPage : ContentPage
{
	Switch? _first;

	public SettingsPage()
	{
		Title = "Settings";
		BackgroundColor = Theme.Background;
		NavigationPage.SetHasNavigationBar(this, false);

		var volume = new Slider(0, 100, Preferences.Default.Get("volume", 40))
		{
			WidthRequest = 460,
			MinimumTrackColor = Theme.Accent,
			MaximumTrackColor = Theme.SurfaceHigh,
			ThumbColor = Colors.White,
			VerticalOptions = LayoutOptions.Center,
		};
		var volumeLabel = Theme.Text($"Volume {volume.Value:0}", 28, bold: true);
		volume.ValueChanged += (_, e) =>
		{
			volumeLabel.Text = $"Volume {e.NewValue:0}";
			Preferences.Default.Set("volume", (int)Math.Round(e.NewValue));
		};

		Content = new ScrollView
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Never,
			Content = new VerticalStackLayout
			{
				Padding = new Thickness(Theme.Gutter, 72, Theme.Gutter, 64),
				Spacing = 20,
				Children =
				{
					Theme.Eyebrow("maui tv"),
					Theme.Text("Settings", 64, bold: true),
					Cards.Spacer(12),
					SwitchRow("subtitles", "Subtitles", "Show subtitles when a title has them", false),
					SwitchRow("audioDescription", "Audio description", "Narration of what happens on screen", false),
					SwitchRow("autoplay", "Autoplay next episode", "Start the next episode after a countdown", true),
					Row(volumeLabel, Theme.Text("Dialogue and effects", 22, Theme.Muted), volume),
					Cards.Spacer(12),
					Row(Theme.Text("About this TV", 28, bold: true), Theme.Text(AboutText(), 22, Theme.Muted), null),
				},
			},
		};
	}

	internal static string AboutText()
		=> $"{DeviceInfo.Idiom} · {DeviceInfo.Name} · {DeviceInfo.Model}{(WebOSRemote.IsWebOS ? " · webOS app" : " · in a browser")}\n"
			+ $"MAUI TV {AppInfo.VersionString} · .NET {Environment.Version}";

	View SwitchRow(string key, string title, string detail, bool defaultValue)
	{
		var toggle = new Switch { IsToggled = Preferences.Default.Get(key, defaultValue), OnColor = Theme.Accent, ThumbColor = Colors.White, VerticalOptions = LayoutOptions.Center };
		_first ??= toggle;
		toggle.Toggled += (_, e) => Preferences.Default.Set(key, e.Value);
		return Row(Theme.Text(title, 28, bold: true), Theme.Text(detail, 22, Theme.Muted), toggle);
	}

	static View Row(View title, View detail, View? control)
	{
		var grid = new Grid
		{
			ColumnSpacing = 32,
			ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
		};
		grid.Add(new VerticalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center, Children = { title, detail } });
		if (control is not null)
			grid.Add(control, 1);
		return new Border
		{
			BackgroundColor = Theme.Surface,
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 18 },
			Padding = new Thickness(36, 26),
			MaximumWidthRequest = 1240,
			HorizontalOptions = LayoutOptions.Start,
			WidthRequest = 1240,
			Content = grid,
		};
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		// Focus the first switch, so the arrows start in the list.
		if (_first is not null)
			Theme.FocusSoon(_first);
	}
}
