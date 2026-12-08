using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Handlers;
using Platform.Maui.Skia.Tests.Accessibility;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Shell;

/// <summary>
/// Shell flyout items: the native MAUI default look per platform (BaseShellItem.CreateDefaultFlyoutItemCell and the
/// platforms' default flyout widths), and app item templates / FlyoutItem*Style classes turning rows into real views.
/// </summary>
[Collection("Skia app")]
public class FlyoutItemTests
{
	[Fact]
	public void AndroidLookMatchesMauisAndroidDefaultTemplate()
	{
		var light = SkiaFlyoutItemStyle.For(SkiaFlyoutItemLook.Android, dark: false);
		var dark = SkiaFlyoutItemStyle.For(SkiaFlyoutItemLook.Android, dark: true);
		Assert.Equal(50, light.RowHeight);
		Assert.Equal(54, light.IconColumnWidth);
		Assert.Equal(24, light.IconSize);
		Assert.Equal(500, light.FontWeight);
		Assert.Equal(500, light.SelectedFontWeight);
		Assert.Equal(14, light.FontSize);
		Assert.False(light.TintIcons);
		Assert.Equal(0, light.HighlightCornerRadius);
		Assert.Equal(0, light.RowInset);
		Assert.Equal(0, light.ListPadding);
		// "Selected": black at 10% in light, white at 10% in dark; text black at 87% / white.
		Assert.Equal(new SKColor(0, 0, 0, 0x1A), light.SelectedBackground);
		Assert.Equal(new SKColor(255, 255, 255, 0x1A), dark.SelectedBackground);
		Assert.Equal(new SKColor(0, 0, 0, 0xDE), light.TextColor);
		Assert.Equal(SKColors.White, dark.TextColor);
		Assert.Equal(light.TextColor, light.SelectedTextColor);
		// The icon centered in the 54 column, the title 20 after it, with or without an icon.
		Assert.Equal((15d, 74d), light.Columns(0, hasIcon: true));
		Assert.Equal(74, light.Columns(0, hasIcon: false).TextX);
	}

	[Fact]
	public void IosLookMatchesMauisIosDefaultTemplate()
	{
		var style = SkiaFlyoutItemStyle.For(SkiaFlyoutItemLook.iOS, dark: false);
		Assert.Equal(44, style.RowHeight);
		Assert.Equal(50, style.IconColumnWidth);
		Assert.Equal(22, style.IconSize);
		Assert.Equal(700, style.FontWeight);
		Assert.Equal(new SKColor(0, 0, 0, 0x1A), style.SelectedBackground);
		Assert.Equal((14d, 50d), style.Columns(0, hasIcon: true));
	}

	[Fact]
	public void DrawnLookKeepsTheBackendsInsetPill()
	{
		var style = SkiaFlyoutItemStyle.For(SkiaFlyoutItemLook.Drawn, dark: false);
		Assert.Equal(22, style.HighlightCornerRadius);
		Assert.True(style.TintIcons);
		Assert.Null(style.SelectedBackground);
		// No fixed icon column: the title moves to the icon's place when there is none.
		Assert.Equal((24d, 58d), style.Columns(8, hasIcon: true));
		Assert.Equal(24, style.Columns(8, hasIcon: false).TextX);
	}

	[Theory]
	[InlineData(SkiaFlyoutItemLook.Android, 412, 915, 336)] // Pixel 8: 412 - 56 = 356, at most 6 × 56
	[InlineData(SkiaFlyoutItemLook.Android, 360, 780, 304)]
	[InlineData(SkiaFlyoutItemLook.Android, 915, 412, 336)] // landscape: the shorter side
	[InlineData(SkiaFlyoutItemLook.iOS, 400, 800, 320)] // 80% of the shorter side
	[InlineData(SkiaFlyoutItemLook.iOS, 440, 956, 352)]
	[InlineData(SkiaFlyoutItemLook.iOS, 1024, 1366, 320)] // iPad
	[InlineData(SkiaFlyoutItemLook.Drawn, 1280, 800, 300)]
	public void DefaultPaneWidthFollowsThePlatform(SkiaFlyoutItemLook look, double width, double height, double expected)
		=> Assert.Equal(expected, SkiaFlyoutItemStyle.For(look, dark: false).DefaultPaneWidth(new Size(width, height)), 3);

	static Microsoft.Maui.Controls.Shell CreateShell(Action<Microsoft.Maui.Controls.Shell>? configure = null)
	{
		var shell = new Microsoft.Maui.Controls.Shell { FlyoutBehavior = FlyoutBehavior.Flyout, FlyoutIsPresented = true };
		shell.Items.Add(new ShellContent { Title = "One", Route = "one", ContentTemplate = new DataTemplate(() => new ContentPage()) });
		shell.Items.Add(new ShellContent { Title = "Two", Route = "two", ContentTemplate = new DataTemplate(() => new ContentPage()) });
		configure?.Invoke(shell);
		return shell;
	}

	static SkiaShellView ShellNode(SkiaRoot root) => Find<SkiaShellView>(root.Content!)!;

	static T? Find<T>(SkiaView node) where T : SkiaView
		=> node as T ?? node.Children.Select(Find<T>).FirstOrDefault(found => found is not null);

	[Fact]
	public void DefaultRowsAreDrawnWithoutViews()
	{
		var root = TestSkiaApplication.Instance.Open(() => CreateShell());
		var node = ShellNode(root);
		Assert.Empty(node.Items.Children);
		// The drawn look's default pane width on a desktop host.
		Assert.Equal(300, node.Pane.Frame.Width);
	}

	[Fact]
	public void ItemTemplateRowsAreRealViewsStackedInTheList()
	{
		var root = TestSkiaApplication.Instance.Open(() => CreateShell(shell => shell.ItemTemplate = new DataTemplate(() =>
		{
			var label = new Label { HeightRequest = 60 };
			label.SetBinding(Label.TextProperty, static (BaseShellItem item) => item.Title);
			return label;
		})));
		var rows = ShellNode(root).Items.Children;
		Assert.Equal(2, rows.Count);
		Assert.Equal(60, rows[0].Frame.Height, 1);
		Assert.Equal(rows[0].Frame.Bottom, rows[1].Frame.Y, 1);
	}

	[Fact]
	public void FlyoutItemLabelStyleClassTurnsDefaultRowsIntoStyledViews()
	{
		var shell = CreateShell(shell =>
		{
			var labelStyle = new Style(typeof(Label)) { Class = FlyoutItem.LabelStyle };
			labelStyle.Setters.Add(new Setter { Property = Label.TextColorProperty, Value = Colors.Red });
			shell.Resources.Add(labelStyle);
		});
		var root = TestSkiaApplication.Instance.Open(() => shell);
		var rows = ShellNode(root).Items.Children;
		Assert.Equal(2, rows.Count);
		var grids = shell.LogicalChildrenOfType<Grid>().ToList();
		Assert.Equal(2, grids.Count);
		var label = grids[0].Children.OfType<Label>().Single();
		Assert.Equal("One", label.Text);
		Assert.Equal(Colors.Red, label.TextColor);
		Assert.Equal(SkiaTheme.Current.FlyoutItem.RowHeight, rows[0].Frame.Height, 1);
	}
}

static class LogicalChildren
{
	public static IEnumerable<T> LogicalChildrenOfType<T>(this Element element)
		=> ((IElementController)element).LogicalChildren.OfType<T>();
}
