using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Platform.Web.WebOS;

namespace SampleWebOS;

/// <summary>
/// A pretend player: the remote's media keys play, pause, skip back and forward and stop; OK presses the focused
/// control and Back (or Stop) returns to the title, remembering how far the viewer got.
/// </summary>
public class PlayerPage : ContentPage
{
	const int Skip = 10;

	readonly Show _show;
	readonly int _duration;
	readonly IDispatcherTimer _timer;
	readonly Label _state = Theme.Eyebrow("Now playing");
	readonly Label _elapsed = Theme.Text("", 24, Theme.Muted);
	readonly Label _remaining = Theme.Text("", 24, Theme.Muted);
	readonly Grid _track = new() { HeightRequest = 8, VerticalOptions = LayoutOptions.Center };
	readonly BoxView _fill = new() { Color = Theme.Accent, CornerRadius = 4, HorizontalOptions = LayoutOptions.Start };
	readonly Button _playPause = Theme.PrimaryButton("");
	readonly Border _paused;
	readonly BoxView _dim = new() { Color = Colors.Black, Opacity = 0, InputTransparent = true };
	int _position;
	bool _playing;

	public PlayerPage(Show show)
	{
		_show = show;
		_duration = show.Minutes * 60;
		_position = (int)(Catalog.Progress.GetValueOrDefault(show) * _duration);
		Title = show.Title;
		BackgroundColor = Colors.Black;
		NavigationPage.SetHasNavigationBar(this, false);

		_track.Add(new BoxView { Color = Color.FromRgba(255, 255, 255, 0.25), CornerRadius = 4 });
		_track.Add(_fill);
		_track.SizeChanged += (_, _) => UpdateTime();

		var back = Theme.SecondaryButton($"−{Skip}s");
		back.Clicked += (_, _) => Seek(-Skip);
		var forward = Theme.SecondaryButton($"+{Skip}s");
		forward.Clicked += (_, _) => Seek(Skip);
		_playPause.WidthRequest = 220;
		_playPause.Clicked += (_, _) => SetPlaying(!_playing);

		_paused = new Border
		{
			WidthRequest = 168,
			HeightRequest = 168,
			HorizontalOptions = LayoutOptions.Center,
			VerticalOptions = LayoutOptions.Center,
			StrokeThickness = 3,
			BackgroundColor = Color.FromRgba(255, 255, 255, 0.18),
			Stroke = new SolidColorBrush(Color.FromRgba(255, 255, 255, 0.6)),
			StrokeShape = new Ellipse(),
			InputTransparent = true,
			Content = new Label { Text = "▶", FontSize = 72, TextColor = Colors.White, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(10, 0, 0, 0) },
		};

		var time = new Grid
		{
			ColumnSpacing = 28,
			ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
		};
		time.Add(_elapsed);
		time.Add(_track, 1);
		time.Add(_remaining, 2);

		var controls = new VerticalStackLayout
		{
			VerticalOptions = LayoutOptions.End,
			Padding = new Thickness(Theme.Gutter, 0, Theme.Gutter, 64),
			Spacing = 22,
			Children =
			{
				_state,
				Theme.Text(show.Title, 56, bold: true),
				time,
				Cards.Spacer(4),
				new HorizontalStackLayout { Spacing = 20, HorizontalOptions = LayoutOptions.Center, Children = { back, _playPause, forward } },
				new Label { Text = "The play, pause, rewind, fast-forward and stop keys on the remote work too", FontSize = 20, TextColor = Theme.Faint, HorizontalOptions = LayoutOptions.Center },
			},
		};

		Content = new Grid
		{
			Children =
			{
				new Image { Source = show.Art, Aspect = Aspect.AspectFill },
				_dim,
				Theme.Scrim(new Point(0.5, 1), new Point(0.5, 0.45)),
				_paused,
				controls,
			},
		};

		_timer = Dispatcher.CreateTimer();
		_timer.Interval = TimeSpan.FromSeconds(1);
		_timer.Tick += (_, _) => Tick();
		SetPlaying(true);
	}

	void Tick()
	{
		if (!_playing)
			return;
		_position = Math.Min(_duration, _position + 1);
		UpdateTime();
		if (_position >= _duration)
			SetPlaying(false);
	}

	void Seek(int seconds)
	{
		_position = Math.Clamp(_position + seconds, 0, _duration);
		UpdateTime();
	}

	void SetPlaying(bool playing)
	{
		_playing = playing;
		_state.Text = playing ? "NOW PLAYING" : "PAUSED";
		_playPause.Text = playing ? "Pause" : "▶  Play";
		_paused.IsVisible = !playing;
		_dim.Opacity = playing ? 0 : 0.45;
		UpdateTime();
	}

	void UpdateTime()
	{
		_elapsed.Text = Format(_position);
		_remaining.Text = "−" + Format(_duration - _position);
		if (_track.Width > 0)
			_fill.WidthRequest = _track.Width * _position / _duration;
	}

	static string Format(int seconds) => seconds >= 3600
		? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}"
		: $"{seconds / 60}:{seconds % 60:00}";

	protected override void OnAppearing()
	{
		base.OnAppearing();
		WebOSRemote.KeyPressed += OnKeyPressed;
		_timer.Start();
		Theme.FocusSoon(_playPause);
	}

	protected override void OnDisappearing()
	{
		WebOSRemote.KeyPressed -= OnKeyPressed;
		_timer.Stop();
		if (_position > 0 && _position < _duration)
			Catalog.Progress[_show] = (double)_position / _duration;
		base.OnDisappearing();
	}

	async void OnKeyPressed(object? sender, WebOSKeyEventArgs e)
	{
		e.Handled = e.Key is WebOSKey.Play or WebOSKey.Pause or WebOSKey.PlayPause or WebOSKey.Rewind or WebOSKey.FastForward or WebOSKey.Stop;
		switch (e.Key)
		{
			case WebOSKey.Play:
				SetPlaying(true);
				break;
			case WebOSKey.Pause:
				SetPlaying(false);
				break;
			case WebOSKey.PlayPause:
				SetPlaying(!_playing);
				break;
			case WebOSKey.Rewind:
				Seek(-Skip);
				break;
			case WebOSKey.FastForward:
				Seek(Skip);
				break;
			case WebOSKey.Stop:
				await Navigation.PopAsync();
				break;
		}
	}
}
