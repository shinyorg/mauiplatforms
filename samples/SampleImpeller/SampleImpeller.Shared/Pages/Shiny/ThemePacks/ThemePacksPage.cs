using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Themes;

namespace SampleImpeller.Pages.Shiny;

/// <summary>
/// The four Shiny theme packs (Shiny.Maui.Controls.Themes.Aurora / Material / Ocean / Terminal) and the
/// built-in Basic theme. The controls sample switches them from its flyout menu; here a page does it, with a
/// few themed controls underneath so the change shows without leaving the page. The theme stays applied
/// to every other Shiny page until another one is picked.
/// </summary>
public sealed class ThemePacksPage : ContentPage
{
	static readonly (string Name, Func<IShinyTheme> Create)[] Themes =
	[
		("Basic", () => new BasicTheme()),
		("Ocean", () => new OceanTheme()),
		("Material", () => new MaterialTheme()),
		("Terminal", () => new TerminalTheme()),
		("Aurora", () => new AuroraTheme()),
	];

	readonly List<(string Name, Button Button)> buttons = new();

	public ThemePacksPage()
	{
		this.Title = "Theme Packs";
		this.AutomationId = "ThemePacksPage";

		var picker = new HorizontalStackLayout { Spacing = 8 };
		foreach (var (name, create) in Themes)
		{
			var button = new Button { Text = name, AutomationId = $"theme-{name.ToLowerInvariant()}" };
			button.Clicked += (_, _) => this.Select(name, create);
			picker.Add(button);
			this.buttons.Add((name, button));
		}

		var progress = new global::Shiny.Maui.Controls.ProgressBar { Value = 62, Maximum = 100, HeightRequest = 8 };

		this.Content = new ScrollView
		{
			Content = new VerticalStackLayout
			{
				Padding = 24,
				Spacing = 16,
				Children =
				{
					new Label { Text = "Theme packs", FontSize = 22, FontAttributes = FontAttributes.Bold },
					new Label
					{
						Text = "Each pack is a NuGet package of Shiny design tokens with light and dark palettes. ShinyThemeManager.SetTheme applies one to every Shiny control in the app at once.",
						FontSize = 14
					},
					picker,
					new BoxView { HeightRequest = 1, Color = Colors.LightGray },
					new Label { Text = "Preview", FontAttributes = FontAttributes.Bold },
					new TextEntry { Placeholder = "A themed text entry" },
					new HorizontalStackLayout
					{
						Spacing = 8,
						Children =
						{
							new PillView { Text = "Info", Type = PillType.Info },
							new PillView { Text = "Success", Type = PillType.Success },
							new PillView { Text = "Warning", Type = PillType.Warning },
							new PillView { Text = "Critical", Type = PillType.Critical },
						}
					},
					progress,
					new ShinyButton { Text = "A themed button", HorizontalOptions = LayoutOptions.Start },
				}
			}
		};

		this.Mark(ShinyThemeManager.CurrentTheme switch
		{
			OceanTheme => "Ocean",
			MaterialTheme => "Material",
			TerminalTheme => "Terminal",
			AuroraTheme => "Aurora",
			_ => "Basic"
		});
	}

	void Select(string name, Func<IShinyTheme> create)
	{
		ShinyThemeManager.SetTheme(create());
		this.Mark(name);
	}

	void Mark(string selected)
	{
		foreach (var (name, button) in this.buttons)
		{
			button.Opacity = name == selected ? 1 : 0.55;
			button.FontAttributes = name == selected ? FontAttributes.Bold : FontAttributes.None;
		}
	}
}
