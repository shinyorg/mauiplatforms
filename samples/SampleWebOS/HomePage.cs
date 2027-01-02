using Microsoft.Maui.Platform.Web.WebOS;

namespace SampleWebOS;

/// <summary>
/// The home screen: a featured title, then rows of titles. Arrows move focus (a row scrolls sideways as focus moves
/// along it), OK opens a title, and the colour keys are shortcuts. Back from here leaves the app.
/// </summary>
public class HomePage : ContentPage
{
	readonly VerticalStackLayout _rails = new() { Spacing = 40 };
	readonly VerticalStackLayout _page;
	// The rows below the first screen, made once it's up (Theme.BuildLater).
	readonly Queue<Action> _later = new();
	readonly Button _play;
	readonly Button _myList;
	readonly Label _clock = Theme.Text("", 28, Theme.Muted);
	View? _myListRail;
	int _myListVersion;
	VisualElement? _lastFocused;
	IDispatcherTimer? _clockTimer;

	public HomePage()
	{
		Title = "Home";
		BackgroundColor = Theme.Background;
		NavigationPage.SetHasNavigationBar(this, false);

		var featured = Catalog.NorthernLights;
		_play = Theme.PrimaryButton("▶  Play");
		_play.Clicked += (_, _) => Open(new PlayerPage(featured));
		_myList = Theme.SecondaryButton(MyListText(featured));
		_myList.Clicked += (_, _) =>
		{
			Catalog.ToggleMyList(featured);
			_myList.Text = MyListText(featured);
			UpdateMyListRail();
		};
		var details = Theme.SecondaryButton("Details");
		details.Clicked += (_, _) => OpenShow(featured);
		foreach (var button in new[] { _play, _myList, details })
			button.Focused += (s, _) => _lastFocused = (VisualElement)s!;

		_page = new VerticalStackLayout();
		var hero = new Grid
		{
			HeightRequest = 800,
			Children =
			{
				new Image { Source = featured.Art, Aspect = Aspect.AspectFill },
				Theme.Scrim(new Point(0, 0.5), new Point(0.62, 0.5), opacity: 0.85),
				Theme.Scrim(new Point(0.5, 1), new Point(0.5, 0.62)),
				Theme.Scrim(new Point(0.5, 0), new Point(0.5, 0.2), opacity: 0.6),
				TopBar(),
				new VerticalStackLayout
				{
					VerticalOptions = LayoutOptions.End,
					Margin = new Thickness(Theme.Gutter, 0, 0, 56),
					Spacing = 18,
					Children =
					{
						Theme.Eyebrow("Featured documentary"),
						Theme.Text(featured.Title, 96, bold: true),
						MetaRow(featured),
						new Label { Text = featured.Description, FontSize = 26, TextColor = Theme.Muted, WidthRequest = 900, HorizontalOptions = LayoutOptions.Start, MaxLines = 3, LineHeight = 1.25 },
						Cards.Spacer(6),
						new HorizontalStackLayout { Spacing = 20, Children = { _play, _myList, details } },
					},
				},
			},
		};

		_rails.Add(Cards.Rail("Continue watching", Catalog.Progress.Keys.Select(s => Cards.Landscape(s, OpenShow, Remember))));
		_page.Add(hero);
		_page.Add(_rails);
		Content = new ScrollView
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Never,
			Content = _page,
		};
		_later.Enqueue(() => _rails.Add(Cards.Rail("Trending now", Catalog.Trending.Select(s => Cards.Poster(s, OpenShow, Remember)))));
		_later.Enqueue(() => _rails.Add(Cards.Rail("Nature & Earth", Catalog.NatureAndEarth.Select(s => Cards.Landscape(s, OpenShow, Remember)))));
		_later.Enqueue(() => _rails.Add(Cards.Rail("Among the stars", Catalog.AmongTheStars.Select(s => Cards.Landscape(s, OpenShow, Remember)))));
		_later.Enqueue(() => _page.Add(Footer()));
	}

	static Grid Footer()
	{
		var device = $"{DeviceInfo.Idiom} · {DeviceInfo.Name} · {DeviceInfo.Model}{(WebOSRemote.IsWebOS ? " · webOS app" : " · in a browser")}";
		var footer = new Grid
		{
			Padding = new Thickness(Theme.Gutter, 48, Theme.Gutter, 56),
			ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
		};
		footer.Add(Cards.KeyHints((Cards.Red, "Surprise me"), (Cards.Green, "Search"), (Cards.Yellow, "Settings"), (Cards.Blue, "About")));
		footer.Add(new Label { Text = device, FontSize = 20, TextColor = Theme.Faint, VerticalOptions = LayoutOptions.Center }, 1);
		return footer;
	}

	View TopBar()
	{
		var bar = new Grid
		{
			VerticalOptions = LayoutOptions.Start,
			Padding = new Thickness(Theme.Gutter, 40),
			ColumnSpacing = 56,
			ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
		};
		var brand = new HorizontalStackLayout
		{
			Spacing = 6,
			VerticalOptions = LayoutOptions.Center,
			Children = { Theme.Text("maui", 36, bold: true), Theme.Text("tv", 36, Theme.Accent, bold: true) },
		};
		var home = Theme.NavButton("Home", selected: true);
		var search = Theme.NavButton("Search", selected: false);
		search.Clicked += (_, _) => Open(new SearchPage());
		var settings = Theme.NavButton("Settings", selected: false);
		settings.Clicked += (_, _) => Open(new SettingsPage());
		foreach (var button in new[] { home, search, settings })
			button.Focused += (s, _) => _lastFocused = (VisualElement)s!;
		bar.Add(brand);
		bar.Add(new HorizontalStackLayout { Spacing = 12, VerticalOptions = LayoutOptions.Center, Children = { home, search, settings } }, 1);
		_clock.VerticalOptions = LayoutOptions.Center;
		bar.Add(_clock, 2);
		return bar;
	}

	internal static View MetaRow(Show show) => new HorizontalStackLayout
	{
		Spacing = 18,
		Children = { Theme.Text(show.Meta, 24, Theme.Muted), Theme.Chip(show.Rating), Theme.Chip("4K"), Theme.Chip("HDR") },
	};

	internal static string MyListText(Show show) => Catalog.MyList.Contains(show) ? "✓  In My List" : "+  My List";

	void Remember(VisualElement view) => _lastFocused = view;

	void OpenShow(Show show) => Open(new DetailsPage(show));

	async void Open(Page page) => await Navigation.PushAsync(page);

	void UpdateMyListRail()
	{
		_myListVersion = Catalog.MyListVersion;
		if (_lastFocused is not null && IsIn(_lastFocused, _myListRail))
			_lastFocused = null;
		if (_myListRail is not null)
			_rails.Remove(_myListRail);
		_myListRail = null;
		if (Catalog.MyList.Count > 0)
		{
			_myListRail = Cards.Rail("My List", Catalog.MyList.Select(s => Cards.Landscape(s, OpenShow, Remember)));
			_rails.Insert(1, _myListRail);
		}
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		WebOSRemote.KeyPressed += OnKeyPressed;
		_myList.Text = MyListText(Catalog.NorthernLights);
		// Back from a title whose My List button changed the list: the row is made again.
		if (_myListVersion != Catalog.MyListVersion)
			UpdateMyListRail();
		UpdateClock();
		if (_clockTimer is null)
		{
			_clockTimer = Dispatcher.CreateTimer();
			_clockTimer.Interval = TimeSpan.FromSeconds(15);
			_clockTimer.Tick += (_, _) => UpdateClock();
		}
		_clockTimer.Start();
		// Focus where the viewer left off (or on Play), once the page is on screen.
		Theme.FocusSoon(_lastFocused ?? _play);
		Theme.BuildLater(this, _later);
	}

	static bool IsIn(Element view, Element? container)
	{
		for (Element? e = view; e is not null && container is not null; e = e.Parent)
		{
			if (e == container)
				return true;
		}
		return false;
	}

	protected override void OnDisappearing()
	{
		WebOSRemote.KeyPressed -= OnKeyPressed;
		_clockTimer?.Stop();
		base.OnDisappearing();
	}

	void UpdateClock() => _clock.Text = DateTime.Now.ToString("t");

	async void OnKeyPressed(object? sender, WebOSKeyEventArgs e)
	{
		switch (e.Key)
		{
			case WebOSKey.Red:
				e.Handled = true;
				OpenShow(Catalog.All[Random.Shared.Next(Catalog.All.Length)]);
				break;
			case WebOSKey.Green:
				e.Handled = true;
				Open(new SearchPage());
				break;
			case WebOSKey.Yellow:
				e.Handled = true;
				Open(new SettingsPage());
				break;
			case WebOSKey.Blue:
				e.Handled = true;
				await DisplayAlertAsync("About this TV", SettingsPage.AboutText(), "OK");
				break;
		}
	}
}
