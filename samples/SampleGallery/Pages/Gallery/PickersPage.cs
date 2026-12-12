using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace SampleGallery.Pages;

public class PickersPage : ContentPage
{
	public PickersPage()
	{
		Title = "Pickers";

		var dateLabel = new Label { Text = "Selected date: (none)", FontSize = 14 };
		var datePicker = new DatePicker { Date = DateTime.Today };
		datePicker.DateSelected += (s, e) => dateLabel.Text = $"Selected date: {e.NewDate:D}";

		var timeLabel = new Label { Text = $"Selected time: {DateTime.Now:hh\\:mm tt}", FontSize = 14 };
		var timePicker = new TimePicker { Time = DateTime.Now.TimeOfDay };

		var pickerLabel = new Label { Text = "Selected: (none)", FontSize = 14 };
		var picker = new Picker { Title = "Pick a color" };
		picker.Items.Add("Red");
		picker.Items.Add("Green");
		picker.Items.Add("Blue");
		picker.Items.Add("Orange");
		picker.Items.Add("Purple");
		picker.SelectedIndexChanged += (s, e) =>
		{
			if (picker.SelectedIndex >= 0)
				pickerLabel.Text = $"Selected: {picker.Items[picker.SelectedIndex]}";
		};

		var searchResults = new Label { Text = "Search results will appear here...", FontSize = 14, TextColor = Colors.Gray };
		var searchBar = new SearchBar { Placeholder = "Search fruits..." };
		var fruits = new[] { "Apple", "Banana", "Cherry", "Date", "Elderberry", "Fig", "Grape", "Honeydew", "Kiwi", "Lemon", "Mango" };
		searchBar.TextChanged += (s, e) =>
		{
			if (string.IsNullOrWhiteSpace(e.NewTextValue))
			{
				searchResults.Text = "Search results will appear here...";
				return;
			}
			var matches = fruits.Where(f => f.Contains(e.NewTextValue, StringComparison.OrdinalIgnoreCase));
			searchResults.Text = matches.Any()
				? $"Found: {string.Join(", ", matches)}"
				: "No matches found.";
		};

		Content = new ScrollView
		{
			Content = new VerticalStackLayout
			{
				Spacing = 10,
				Padding = new Thickness(24),
				Children =
				{
					new Label { Text = "Pickers & Search", FontSize = 24, FontAttributes = FontAttributes.Bold },
					new BoxView { HeightRequest = 2, Color = Colors.DodgerBlue },

					new Label { Text = "DatePicker", FontSize = 16, FontAttributes = FontAttributes.Bold },
					datePicker,
					dateLabel,

					new BoxView { HeightRequest = 1, Color = Colors.LightGray },

					new Label { Text = "TimePicker", FontSize = 16, FontAttributes = FontAttributes.Bold },
					timePicker,
					timeLabel,

					new BoxView { HeightRequest = 1, Color = Colors.LightGray },

					new Label { Text = "Picker (Dropdown)", FontSize = 16, FontAttributes = FontAttributes.Bold },
					picker,
					pickerLabel,
#if DRAWN
					BuildFramelessPicker(),
					BuildFramelessEntry(),
#endif

					new BoxView { HeightRequest = 1, Color = Colors.LightGray },

					new Label { Text = "SearchBar", FontSize = 16, FontAttributes = FontAttributes.Bold },
					searchBar,
					searchResults,
				}
			}
		};
	}
#if DRAWN

	// A picker inside the app's own Border: ShowFrame false drops the drawn field's frame, as a borderless native
	// picker (UITextField.BorderStyle None, a null Android background) would.
	static View BuildFramelessPicker()
	{
		var picker = new Picker { Title = "Frameless, in a Border", ItemsSource = new[] { "Low", "Medium", "High" } };
		BackendViewProperties.SetShowFrame(picker, false);
		return new Border
		{
			Stroke = Colors.DodgerBlue,
			StrokeThickness = 1,
			StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(4, 0),
			Content = picker,
		};
	}

	// An Entry in the same Border, its frame (UITextField's box on iOS, the EditText underline on Android, the outlined
	// box elsewhere) dropped the same way. A theme drops every field's frame with its control style's WithoutFieldFrames().
	static View BuildFramelessEntry()
	{
		var entry = new Entry { Placeholder = "Frameless Entry, in a Border" };
		BackendViewProperties.SetShowFrame(entry, false);
		return new Border
		{
			Stroke = Colors.DodgerBlue,
			StrokeThickness = 1,
			StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
			Padding = new Thickness(4, 0),
			Content = entry,
		};
	}
#endif
}
