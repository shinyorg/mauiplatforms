namespace SampleSingle;

public partial class MainPage : ContentPage
{
	int _count;

	public MainPage()
	{
		InitializeComponent();
		PlatformLabel.Text = $"Running on {DeviceInfo.Current.Platform}";
	}

	void OnCounterClicked(object? sender, EventArgs e)
	{
		_count++;
		CounterButton.Text = _count == 1 ? "Clicked 1 time" : $"Clicked {_count} times";
	}
}
