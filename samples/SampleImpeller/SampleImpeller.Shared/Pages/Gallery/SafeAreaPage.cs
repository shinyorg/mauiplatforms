using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace SampleImpeller.Pages;

/// <summary>
/// SafeAreaEdges on a page without a navigation bar: the page's background (teal) always runs under the status bar,
/// notch, side rails and home indicator; the root layout's content (the violet card) stays inside the safe area by
/// default (a Layout is Container) and runs edge to edge with None. The floating button sits in its own stack at the
/// bottom corner (a Layout, so Container unless set): with an edge-to-edge page it still clears the home indicator, as
/// in the Telepathic app. The buttons switch the root layout's edges.
/// </summary>
class SafeAreaPage : ContentPage
{
	readonly Grid _root;
	readonly Label _mode;

	public SafeAreaPage(SafeAreaEdges rootEdges)
	{
		Title = "Safe Area";
		NavigationPage.SetHasNavigationBar(this, false);
		SafeAreaEdges = SafeAreaEdges.None;
		BackgroundColor = Color.FromArgb("#0E9F9A");

		_mode = new Label { FontSize = 15, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center };

		// None: a nested layout is Container by default and would pad itself where it reaches a bar (as in MAUI);
		// here only the root layout's setting decides.
		var corners = new Grid
		{
			SafeAreaEdges = SafeAreaEdges.None,
			RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) },
			Children =
			{
				Corner("top start", LayoutOptions.Start, 0),
				Corner("top end", LayoutOptions.End, 0),
				Corner("bottom start", LayoutOptions.Start, 2),
			},
		};

		var buttons = new VerticalStackLayout
		{
			Spacing = 8,
			VerticalOptions = LayoutOptions.Center,
			HorizontalOptions = LayoutOptions.Center,
			Children =
			{
				new Label { Text = "SafeAreaEdges of the root layout", FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center },
				_mode,
				Switch("Default (Container)", SafeAreaEdges.Default),
				Switch("None (edge to edge)", SafeAreaEdges.None),
				Switch("All", SafeAreaEdges.All),
				Switch("None at the top only", new SafeAreaEdges(SafeAreaRegions.Container, SafeAreaRegions.None, SafeAreaRegions.Container, SafeAreaRegions.Container)),
				BackButton(),
			},
		};
		Grid.SetRowSpan(buttons, 3);
		corners.Children.Add(buttons);

		var card = new Border
		{
			BackgroundColor = Color.FromArgb("#5B3FE0"),
			StrokeThickness = 0,
			StrokeShape = new RoundRectangle { CornerRadius = 0 },
			Content = corners,
		};

		// A floating action button in a stack of its own, at the bottom corner (Container by default).
		var fab = new Button { Text = "+", FontSize = 26, WidthRequest = 56, HeightRequest = 56, CornerRadius = 28, BackgroundColor = Color.FromArgb("#FFB020"), TextColor = Colors.Black };
		var fabStack = new VerticalStackLayout { HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 16, 16), Children = { fab } };

		_root = new Grid { Children = { card, fabStack } };
		Content = _root;
		Apply(rootEdges);
	}

	static Label Corner(string text, LayoutOptions horizontal, int row)
	{
		var label = new Label { Text = text, TextColor = Colors.White, BackgroundColor = Color.FromArgb("#40000000"), Padding = new Thickness(6, 2), HorizontalOptions = horizontal };
		Grid.SetRow(label, row);
		return label;
	}

	Button Switch(string text, SafeAreaEdges edges)
	{
		var button = new Button { Text = text, WidthRequest = 240 };
		button.Clicked += (_, _) => Apply(edges);
		return button;
	}

	Button BackButton()
	{
		var button = new Button { Text = "Back", WidthRequest = 240 };
		button.Clicked += (_, _) =>
		{
			if (Navigation.NavigationStack.Count > 1)
				_ = Navigation.PopAsync();
			else if (Parent?.Parent is FlyoutPage flyout)
				flyout.IsPresented = true;
		};
		return button;
	}

	void Apply(SafeAreaEdges edges)
	{
		_root.SafeAreaEdges = edges;
		_mode.Text = edges.ToString();
	}
}
