namespace SampleWebOS;

/// <summary>Search as you type (the TV shows its keyboard when the field takes focus); Down moves into the results.</summary>
public class SearchPage : ContentPage
{
	const int Columns = 4;
	readonly Entry _query;
	readonly Label _count = Theme.Text("", 24, Theme.Muted);
	readonly VerticalStackLayout _results = new() { Spacing = 40 };

	public SearchPage()
	{
		Title = "Search";
		BackgroundColor = Theme.Background;
		NavigationPage.SetHasNavigationBar(this, false);

		_query = new Entry
		{
			Placeholder = "Titles, genres, narrators",
			FontSize = 34,
			HeightRequest = 88,
			WidthRequest = 1100,
			HorizontalOptions = LayoutOptions.Start,
			TextColor = Theme.Foreground,
			PlaceholderColor = Theme.Faint,
			BackgroundColor = Theme.SurfaceHigh,
		};
		_query.TextChanged += (_, _) => Update();

		Content = new ScrollView
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Never,
			Content = new VerticalStackLayout
			{
				Padding = new Thickness(0, 72, 0, 64),
				Spacing = 32,
				Children =
				{
					new VerticalStackLayout
					{
						Padding = new Thickness(Theme.Gutter, 0),
						Spacing = 24,
						Children = { Theme.Eyebrow("maui tv"), Theme.Text("Search", 64, bold: true), _query, _count },
					},
					_results,
				},
			},
		};
		Update();
	}

	void Update()
	{
		var text = _query.Text?.Trim() ?? "";
		var matches = Catalog.All.Where(s => text.Length == 0
			|| s.Title.Contains(text, StringComparison.OrdinalIgnoreCase)
			|| s.Genre.Contains(text, StringComparison.OrdinalIgnoreCase)
			|| s.Credit.Contains(text, StringComparison.OrdinalIgnoreCase)).ToList();
		_count.Text = text.Length == 0 ? "Everything to watch" : matches.Count switch
		{
			0 => $"Nothing matches “{text}”",
			1 => "1 title",
			var n => $"{n} titles",
		};

		_results.Clear();
		var width = (1920 - 2 * Theme.Gutter - (Columns - 1) * 32) / Columns;
		foreach (var chunk in matches.Chunk(Columns))
		{
			var row = new HorizontalStackLayout { Spacing = 32, Padding = new Thickness(Theme.Gutter, 0) };
			foreach (var show in chunk)
				row.Add(Cards.Landscape(show, Open, width: width));
			_results.Add(row);
		}
	}

	async void Open(Show show) => await Navigation.PushAsync(new DetailsPage(show));

	protected override void OnAppearing()
	{
		base.OnAppearing();
		Theme.FocusSoon(_query);
	}
}
