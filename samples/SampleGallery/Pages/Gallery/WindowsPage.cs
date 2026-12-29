using Microsoft.Maui.Controls;

namespace SampleGallery.Pages;

/// <summary>Application.OpenWindow: windows float inside the page, with their own title, size and lifecycle.</summary>
public class WindowsPage : SpecimenPage
{
	readonly List<Window> _opened = new();
	readonly Label _log = Muted("No events yet", 13);
	readonly Button _closeAll = new() { Text = "Close my windows", IsEnabled = false };
	int _count;

	public WindowsPage() : base("Multiple Windows",
		"Application.OpenWindow opens another window. In the browser it floats inside the page: drag it by its title "
		+ "bar, resize it from its corner, and close it. It follows Title, X, Y, Width and Height, reports moves and "
		+ "resizes back, and raises Activated, Deactivated and Destroying as on a desktop. On an iPad each window is a scene "
		+ "of its own, and on Android an activity in its own task (split screen, desktop windowing, recents).")
	{
		var open = new Button { Text = "Open a window" };
		open.Clicked += (_, _) => Open();
		_closeAll.Clicked += (_, _) =>
		{
			foreach (var window in _opened.ToList())
				Application.Current?.CloseWindow(window);
		};
		Specimen("Open and close windows", "Each window shows its own page, bound to its Window.", Row(12, open, _closeAll));
		Specimen("Lifecycle", "Events from the windows opened here.", _log);
	}

	void Open()
	{
		var number = ++_count;
		var size = new Label();
		size.SetBinding(Label.TextProperty, new MultiBinding
		{
			Bindings = { Binding.Create(static (Window w) => w.Width), Binding.Create(static (Window w) => w.Height), Binding.Create(static (Window w) => w.X), Binding.Create(static (Window w) => w.Y) },
			StringFormat = "{0:0} × {1:0} at {2:0}, {3:0}",
		});
		var bigger = new Button { Text = "Make it bigger" };
		var close = new Button { Text = "Close this window" };
		var page = new ContentPage
		{
			Content = new VerticalStackLayout
			{
				Padding = 20,
				Spacing = 12,
				Children = { new Label { Text = $"Window {number}", FontSize = 24, FontAttributes = FontAttributes.Bold }, size, bigger, close },
			},
		};
		var window = new Window(page) { Title = $"Window {number}", Width = 360, Height = 300, X = 460 + number * 30, Y = 90 + number * 30, MinimumWidth = 280, MinimumHeight = 220 };
		page.BindingContext = window;
		bigger.Clicked += (_, _) => { window.Width += 60; window.Height += 40; };
		close.Clicked += (_, _) => Application.Current?.CloseWindow(window);

		window.Activated += (_, _) => Log($"{window.Title}: Activated");
		window.Deactivated += (_, _) => Log($"{window.Title}: Deactivated");
		window.Destroying += (_, _) =>
		{
			Log($"{window.Title}: Destroying");
			_opened.Remove(window);
			_closeAll.IsEnabled = _opened.Count > 0;
		};
		_opened.Add(window);
		_closeAll.IsEnabled = true;
		Application.Current?.OpenWindow(window);
	}

	void Log(string entry)
	{
		var lines = _log.Text == "No events yet" ? new List<string>() : _log.Text.Split('\n').ToList();
		lines.Insert(0, $"{DateTime.Now:HH:mm:ss}  {entry}");
		_log.Text = string.Join('\n', lines.Take(8));
	}
}
