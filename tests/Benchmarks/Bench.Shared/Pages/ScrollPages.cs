using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace Bench.Pages;

/// <summary>200 task rows in a ScrollView: scrolled by a fixed number of pixels each frame.</summary>
public class ScrollViewPage : ContentPage
{
	public ScrollViewPage()
	{
		Title = "ScrollView";
		var rows = new VerticalStackLayout { Spacing = 8, Padding = 16 };
		foreach (var task in BenchData.Tasks(200))
			rows.Add(MainPage.TaskRow(task));
		Scroller = new ScrollView { Content = rows };
		Content = Scroller;
	}

	public ScrollView Scroller { get; }
}

/// <summary>1000 items in a CollectionView: scrolled one item further each frame.</summary>
public class CollectionPage : ContentPage
{
	public CollectionPage()
	{
		Title = "CollectionView";
		Items = BenchData.Tasks(1000);
		List = new CollectionView
		{
			ItemsSource = Items,
			ItemTemplate = new DataTemplate(static () =>
			{
				var avatar = new Border
				{
					WidthRequest = 40,
					HeightRequest = 40,
					StrokeThickness = 0,
					StrokeShape = new Ellipse(),
				};
				avatar.SetBinding(VisualElement.BackgroundColorProperty, static (TaskItem t) => t.Color);
				var title = new Label { FontSize = 15, TextColor = BenchData.Text };
				title.SetBinding(Label.TextProperty, static (TaskItem t) => t.Title);
				var detail = new Label { FontSize = 12, TextColor = BenchData.Muted };
				detail.SetBinding(Label.TextProperty, static (TaskItem t) => t.Detail);
				var grid = new Grid
				{
					Padding = new Thickness(16, 8),
					ColumnSpacing = 12,
					ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
				};
				grid.Add(avatar, 0);
				grid.Add(new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center, Children = { title, detail } }, 1);
				return grid;
			}),
		};
		Content = List;
	}

	public IReadOnlyList<TaskItem> Items { get; }

	public CollectionView List { get; }
}

/// <summary>The page pushed by the navigation test: a form of moderate size.</summary>
public class DetailPage : ContentPage
{
	public DetailPage(TaskItem task)
	{
		Title = task.Title;
		var stack = new VerticalStackLayout
		{
			Spacing = 12,
			Padding = 16,
			Children =
			{
				new Label { Text = task.Title, FontSize = 24, FontAttributes = FontAttributes.Bold, TextColor = BenchData.Text },
				new Label { Text = task.Detail, FontSize = 14, TextColor = BenchData.Muted },
				new Entry { Placeholder = "Title", Text = task.Title },
				new Editor { Placeholder = "Notes", HeightRequest = 100 },
				new HorizontalStackLayout { Spacing = 10, Children = { new Label { Text = "Done", VerticalOptions = LayoutOptions.Center }, new Switch { IsToggled = task.Done } } },
				new DatePicker(),
				new Slider { Minimum = 0, Maximum = 10, Value = 3 },
				new Button { Text = "Save", BackgroundColor = BenchData.Accent, TextColor = Colors.White, CornerRadius = 12 },
			},
		};
		foreach (var sub in BenchData.Tasks(6))
			stack.Add(MainPage.TaskRow(sub));
		Content = new ScrollView { Content = stack };
		SizeChanged += OnSizeChanged;
	}

	/// <summary>Set once the page has its first sized layout and one dispatcher turn has passed.</summary>
	public TaskCompletionSource Shown { get; } = new();

	void OnSizeChanged(object? sender, EventArgs e)
	{
		if (Width <= 0)
			return;
		SizeChanged -= OnSizeChanged;
		Dispatcher.Dispatch(() => Shown.TrySetResult());
	}
}
