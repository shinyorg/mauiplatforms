using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Platform.Maui.Skia.Tests.Accessibility;
using Platform.Maui.Themes;

namespace Platform.Maui.Skia.Tests.Controls;

/// <summary>Platform.Maui.Themes switching on a live page.</summary>
[Collection("Skia app")]
public class ThemeSwitchTests
{
	// With two themes merged at once, MAUI restyled every Border once per key of the new one, each time rebuilding the
	// merged resources for its stroke: a switch never finished. MauiThemes.Apply takes the old theme out first.
	[Fact]
	public void SwitchingThemesOnALivePageIsQuick()
	{
		var cards = new VerticalStackLayout();
		for (var i = 0; i < 4; i++)
			cards.Add(new Border { StyleClass = ["Card"], StrokeShape = new RoundRectangle(), Content = new Button { Text = "a", StyleClass = ["Outlined"] } });
		var root = TestSkiaApplication.Instance.Open(() => new ContentPage { Content = cards }, 400, 400);
		var app = Application.Current!;
		var finished = false;
		var worker = new Thread(() =>
		{
			foreach (var theme in new[] { MauiThemes.Material, MauiThemes.Fluent, null, MauiThemes.Cupertino })
				MauiThemes.Apply(theme, app);
			finished = true;
		});
		worker.Start();
		var done = worker.Join(TimeSpan.FromSeconds(10));
		if (!done)
			Environment.FailFast("MauiThemes.Apply did not finish in 10 s");
		Assert.True(finished);
		TestSkiaApplication.Settle(root);
		MauiThemes.Apply(null, app);
	}
}
