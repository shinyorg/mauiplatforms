using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace Bench.Pages;

/// <summary>
/// The page every head starts on, close to the telepathy main page: a header, a row of project cards, a chart drawn
/// with a GraphicsView, a list of tasks with check boxes and tag pills, and a floating add button.
/// </summary>
public class MainPage : ContentPage
{
	public MainPage()
	{
		BenchTrace.Mark("mainpage-ctor");
		Title = "Today";
		BackgroundColor = Colors.White;

		var projects = new HorizontalStackLayout { Spacing = 12, Padding = new Thickness(16, 0) };
		foreach (var project in BenchData.ProjectItems)
			projects.Add(ProjectCard(project));

		var tasks = new VerticalStackLayout { Spacing = 8, Padding = new Thickness(16, 0, 16, 96) };
		foreach (var task in BenchData.Tasks(14))
			tasks.Add(TaskRow(task));

		var content = new VerticalStackLayout
		{
			Spacing = 16,
			Padding = new Thickness(0, 12, 0, 0),
			Children =
			{
				new Label { Text = "Good morning", FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = BenchData.Text, Margin = new Thickness(16, 0) },
				new Label { Text = "You have 14 tasks today across 6 projects.", FontSize = 15, TextColor = BenchData.Muted, Margin = new Thickness(16, 0) },
				Section("Projects"),
				new ScrollView { Orientation = ScrollOrientation.Horizontal, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, Content = projects },
				Section("This week"),
				new Border
				{
					Margin = new Thickness(16, 0),
					Padding = 12,
					BackgroundColor = BenchData.Surface,
					StrokeThickness = 0,
					StrokeShape = new RoundRectangle { CornerRadius = 16 },
					Content = new GraphicsView { HeightRequest = 140, Drawable = new WeekChart() },
				},
				Section("Tasks"),
				tasks,
			},
		};

		var add = new Button
		{
			Text = "+",
			FontSize = 28,
			WidthRequest = 60,
			HeightRequest = 60,
			CornerRadius = 30,
			BackgroundColor = BenchData.Accent,
			TextColor = Colors.White,
			HorizontalOptions = LayoutOptions.End,
			VerticalOptions = LayoutOptions.End,
			Margin = 20,
			AutomationId = "AddButton",
		};

		Content = new Grid { Children = { new ScrollView { Content = content }, add } };

		SizeChanged += OnSizeChanged;
	}

	void OnSizeChanged(object? sender, EventArgs e)
	{
		if (Width <= 0)
			return;
		SizeChanged -= OnSizeChanged;
		// The first sized layout, then one dispatcher turn: the frame is being drawn (as in the telepathy benchmark).
		Dispatcher.Dispatch(BenchDriver.OnFirstFrame);
	}

	static Label Section(string text) => new()
	{
		Text = text,
		FontSize = 18,
		FontAttributes = FontAttributes.Bold,
		TextColor = BenchData.Text,
		Margin = new Thickness(16, 8, 16, 0),
	};

	static View ProjectCard(ProjectItem project) => new Border
	{
		WidthRequest = 180,
		Padding = 14,
		BackgroundColor = BenchData.Surface,
		StrokeThickness = 0,
		StrokeShape = new RoundRectangle { CornerRadius = 18 },
		Content = new VerticalStackLayout
		{
			Spacing = 8,
			Children =
			{
				new BoxView { Color = project.Color, WidthRequest = 28, HeightRequest = 28, CornerRadius = 14, HorizontalOptions = LayoutOptions.Start },
				new Label { Text = project.Name, FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = BenchData.Text, LineBreakMode = LineBreakMode.TailTruncation },
				new Label { Text = project.Detail, FontSize = 13, TextColor = BenchData.Muted },
				new ProgressBar { Progress = project.Progress, ProgressColor = project.Color },
			},
		},
	};

	internal static View TaskRow(TaskItem task)
	{
		var tag = new Border
		{
			Padding = new Thickness(10, 3),
			StrokeThickness = 0,
			BackgroundColor = task.Color.WithAlpha(0.15f),
			StrokeShape = new RoundRectangle { CornerRadius = 10 },
			VerticalOptions = LayoutOptions.Center,
			Content = new Label { Text = task.Tag, FontSize = 12, TextColor = task.Color },
		};
		var grid = new Grid
		{
			ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
			ColumnSpacing = 10,
			Padding = new Thickness(10, 8),
		};
		grid.Add(new CheckBox { IsChecked = task.Done, Color = task.Color, VerticalOptions = LayoutOptions.Center }, 0);
		grid.Add(new VerticalStackLayout
		{
			Spacing = 2,
			Children =
			{
				new Label { Text = task.Title, FontSize = 15, TextColor = BenchData.Text, TextDecorations = task.Done ? TextDecorations.Strikethrough : TextDecorations.None },
				new Label { Text = task.Detail, FontSize = 12, TextColor = BenchData.Muted },
			},
		}, 1);
		grid.Add(tag, 2);
		return new Border
		{
			BackgroundColor = Colors.White,
			Stroke = BenchData.Surface,
			StrokeThickness = 1,
			StrokeShape = new RoundRectangle { CornerRadius = 12 },
			Content = grid,
		};
	}

	sealed class WeekChart : IDrawable
	{
		static readonly string[] Days = ["M", "T", "W", "T", "F", "S", "S"];

		public void Draw(ICanvas canvas, RectF rect)
		{
			var max = BenchData.Week.Max();
			var slot = rect.Width / BenchData.Week.Length;
			var chartHeight = rect.Height - 20;
			canvas.FontSize = 11;
			canvas.FontColor = BenchData.Muted;
			for (var i = 0; i < BenchData.Week.Length; i++)
			{
				var h = chartHeight * BenchData.Week[i] / max;
				var x = rect.X + i * slot + slot * 0.25f;
				canvas.FillColor = i == 3 ? BenchData.Accent : BenchData.Accent.WithAlpha(0.35f);
				canvas.FillRoundedRectangle(x, rect.Y + chartHeight - h, slot * 0.5f, h, 6);
				canvas.DrawString(Days[i], rect.X + i * slot, rect.Bottom - 16, slot, 16, HorizontalAlignment.Center, VerticalAlignment.Center);
			}
		}
	}
}
