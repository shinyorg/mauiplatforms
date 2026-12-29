using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Layout;

/// <summary>
/// A tab strip's shape (Shiny's DockTabStrip): a horizontal ScrollView spanning a Star row and a 1px rule's row, beside an
/// Auto column of buttons, in a group's Auto row. MAUI's Grid sizes that Star row from the ScrollView's size before it
/// measures it; laid out once, the strip came out as tall as the buttons and its tabs were cut.
/// </summary>
[Collection("Impeller app")]
public class GridStarRowTests
{
	const double TabHeight = 30;

	static (Grid Group, Grid Strip, ScrollView Scroller) TabStrip()
	{
		var tab = new Border
		{
			Padding = new Thickness(12, 6),
			StrokeThickness = 0,
			MinimumHeightRequest = TabHeight,
			Content = new Label { Text = "Solution Explorer", FontSize = 12 },
		};
		var scroller = new ScrollView
		{
			Orientation = ScrollOrientation.Horizontal,
			MinimumHeightRequest = TabHeight,
			Content = new HorizontalStackLayout { Children = { tab } },
		};
		var tools = new HorizontalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { new BoxView { WidthRequest = 22, HeightRequest = 22 } } };
		var strip = new Grid
		{
			ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
			RowDefinitions = { new RowDefinition(GridLength.Star), new RowDefinition(new GridLength(1)) },
		};
		var rule = new BoxView { HeightRequest = 1 };
		strip.Add(rule, 0, 1);
		Grid.SetColumnSpan(rule, 2);
		strip.Add(scroller, 0, 0);
		Grid.SetRowSpan(scroller, 2);
		strip.Add(tools, 1, 0);
		var group = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
		group.Add(strip, 0, 0);
		group.Add(new Label { Text = "Panel" }, 0, 1);
		return (group, strip, scroller);
	}

	[Fact]
	public void AStarRowSpannedByAScrollViewBesideAnAutoColumnFitsItInOnePass()
	{
		var host = new ContentView();
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = host }, 400, 300);
		var (group, strip, scroller) = TabStrip();
		host.Content = group;
		// One layout pass, as the app does when the strip is added; Settle would lay out six times.
		TestDispatcherProvider.Dispatcher.Pump();
		root.UpdateLayout();

		// The ScrollView spans the rule's row too: the strip is as tall as the tabs.
		Assert.True(scroller.Frame.Height >= TabHeight, $"tabs {scroller.Frame.Height} tall, need {TabHeight}");
		Assert.True(strip.Frame.Height >= TabHeight, $"strip {strip.Frame.Height} tall, its tabs need {TabHeight}");
	}
}
