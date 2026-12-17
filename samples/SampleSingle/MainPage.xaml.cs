using Platform.Maui.Themes;

namespace SampleSingle;

public partial class MainPage : ContentPage
{
	int _count;

	public MainPage()
	{
		InitializeComponent();
		PlatformLabel.Text = $"Running on {DeviceInfo.Current.Platform}";

		foreach (var theme in MauiThemes.All)
			ThemePicker.Items.Add(theme.Name);
		ThemePicker.SelectedIndex = MauiThemes.Current is { } current ? MauiThemes.All.ToList().IndexOf(current) : -1;
		ThemeDescription.Text = MauiThemes.Current?.Description;
	}

	void OnCounterClicked(object? sender, EventArgs e)
	{
		_count++;
		CounterButton.Text = _count == 1 ? "Clicked 1 time" : $"Clicked {_count} times";
	}

	// Switches the whole app's theme: every page restyles, light and dark included.
	void OnThemePicked(object? sender, EventArgs e)
	{
		if (ThemePicker.SelectedIndex < 0)
			return;
		var theme = MauiThemes.All[ThemePicker.SelectedIndex];
		MauiThemes.Apply(theme);
		ThemeDescription.Text = theme.Description;
	}
}
