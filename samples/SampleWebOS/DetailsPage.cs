using Microsoft.Maui.Platform.Web.WebOS;

namespace SampleWebOS;

/// <summary>
/// A title: the artwork across the screen, what it is, and what to do with it. Back closes the options sheet first,
/// then returns to where the viewer was.
/// </summary>
public class DetailsPage : ContentPage
{
	readonly Queue<Action> _later = new();
	readonly Show _show;
	readonly Button _play;
	readonly Label _left = Theme.Text("", 22, Theme.Muted);
	VisualElement? _lastFocused;

	public DetailsPage(Show show)
	{
		_show = show;
		Title = show.Title;
		BackgroundColor = Theme.Background;
		NavigationPage.SetHasNavigationBar(this, false);

		_play = Theme.PrimaryButton("▶  Play");
		_play.Clicked += async (_, _) => await Navigation.PushAsync(new PlayerPage(show));
		var myList = Theme.SecondaryButton(HomePage.MyListText(show));
		myList.Clicked += (_, _) =>
		{
			Catalog.ToggleMyList(show);
			myList.Text = HomePage.MyListText(show);
		};
		var more = Theme.SecondaryButton("•••");
		SemanticProperties.SetDescription(more, "More options");
		more.Clicked += async (_, _) => await ShowOptionsAsync();
		foreach (var button in new[] { _play, myList, more })
			button.Focused += (s, _) => _lastFocused = (VisualElement)s!;

		var info = new VerticalStackLayout
		{
			Padding = new Thickness(Theme.Gutter, 150, Theme.Gutter, 0),
			Spacing = 20,
			Children =
			{
				Theme.Eyebrow(show.Genre),
				Theme.Text(show.Title, 96, bold: true),
				HomePage.MetaRow(show),
				new Label { Text = show.Description, FontSize = 28, TextColor = Theme.Muted, WidthRequest = 920, HorizontalOptions = LayoutOptions.Start, LineHeight = 1.3 },
				Theme.Text(show.Credit, 22, Theme.Faint),
				Cards.Spacer(12),
				new HorizontalStackLayout { Spacing = 20, Children = { _play, myList, more } },
				_left,
			},
		};

		// "More like this" is made once the page is up (Theme.BuildLater): the title opens sooner on a TV.
		var body = new VerticalStackLayout { Spacing = 56, Padding = new Thickness(0, 0, 0, 64), Children = { info } };
		_later.Enqueue(() => body.Add(Cards.Rail("More like this", Catalog.Similar(show).Select(s => Cards.Landscape(s, Open, v => _lastFocused = v, width: 352)))));

		Content = new Grid
		{
			Children =
			{
				new Image { Source = show.Art, Aspect = Aspect.AspectFill },
				Theme.Scrim(new Point(0, 0.5), new Point(0.75, 0.5), solidUntil: 0.1f, opacity: 0.92),
				Theme.Scrim(new Point(0.5, 1), new Point(0.5, 0.5)),
				new ScrollView
				{
					VerticalScrollBarVisibility = ScrollBarVisibility.Never,
					Content = body,
				},
			},
		};
	}

	async void Open(Show show) => await Navigation.PushAsync(new DetailsPage(show));

	async Task ShowOptionsAsync()
	{
		const string restart = "Start from the beginning", subtitles = "Audio & subtitles", forget = "Remove from Continue watching";
		string[] options = Catalog.Progress.ContainsKey(_show) ? [restart, subtitles, forget] : [restart, subtitles];
		switch (await DisplayActionSheetAsync(_show.Title, "Cancel", null, options))
		{
			case restart:
				Catalog.Progress.Remove(_show);
				await Navigation.PushAsync(new PlayerPage(_show));
				break;
			case subtitles:
				await Navigation.PushAsync(new SettingsPage());
				break;
			case forget:
				Catalog.Progress.Remove(_show);
				UpdateProgress();
				break;
		}
	}

	void UpdateProgress()
	{
		var inProgress = Catalog.Progress.TryGetValue(_show, out var progress);
		_play.Text = inProgress ? "▶  Resume" : "▶  Play";
		_left.Text = inProgress ? $"{Math.Ceiling(_show.Minutes * (1 - progress))} min left" : "";
		_left.IsVisible = inProgress;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		UpdateProgress();
		WebOSRemote.KeyPressed += OnKeyPressed;
		Theme.FocusSoon(_lastFocused ?? _play);
		Theme.BuildLater(this, _later);
	}

	protected override void OnDisappearing()
	{
		WebOSRemote.KeyPressed -= OnKeyPressed;
		base.OnDisappearing();
	}

	async void OnKeyPressed(object? sender, WebOSKeyEventArgs e)
	{
		if (e.Key is WebOSKey.Play or WebOSKey.PlayPause)
		{
			e.Handled = true;
			await Navigation.PushAsync(new PlayerPage(_show));
		}
	}
}
