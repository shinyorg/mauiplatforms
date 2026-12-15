using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using SkiaSharp;

namespace Platform.Maui.Skia.Tests.Accessibility;

/// <summary>
/// The picture cache (unchanged subtrees recorded once and replayed) never shows a stale picture: after each change,
/// a frame drawn with the cache equals one drawn without it.
/// </summary>
[Collection("Skia app")]
public class PictureCacheTests
{
	static int Differences(SKImage a, SKImage b)
	{
		using var x = SKBitmap.FromImage(a);
		using var y = SKBitmap.FromImage(b);
		var count = 0;
		for (var j = 0; j < x.Height; j++)
		{
			for (var i = 0; i < x.Width; i++)
			{
				var p = x.GetPixel(i, j);
				var q = y.GetPixel(i, j);
				var delta = Math.Max(Math.Max(Math.Abs(p.Red - q.Red), Math.Abs(p.Green - q.Green)), Math.Abs(p.Blue - q.Blue));
				count += delta > 24 ? 1 : 0;
			}
		}
		return count;
	}

	[Fact]
	public void CachedFramesMatchUncachedFrames()
	{
		var title = new Label { Text = "Title", FontSize = 24 };
		var rows = Enumerable.Range(0, 40).Select(i => new Border
		{
			Padding = 8,
			BackgroundColor = Colors.White,
			Shadow = new Shadow { Radius = 6, Offset = new Point(0, 2), Brush = Colors.Black, Opacity = 0.3f },
			Content = new HorizontalStackLayout
			{
				Spacing = 8,
				Children = { new BoxView { Color = Colors.Teal, WidthRequest = 20, HeightRequest = 20 }, new Label { Text = $"Row {i}" } },
			},
		}).ToList();
		var stack = new VerticalStackLayout { Spacing = 6 };
		foreach (var row in rows)
			stack.Children.Add(row);
		var scroll = new ScrollView { Content = stack };
		var hidden = new Label { Text = "Shown later", IsVisible = false };
		var page = new ContentPage { Content = new Grid { RowDefinitions = new RowDefinitionCollection(new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star)), Children = { title, hidden, scroll } } };
		Grid.SetRow(hidden, 1);
		Grid.SetRow(scroll, 2);

		var root = TestSkiaApplication.Instance.Open(() => page, 400, 800);
		using var surface = SKSurface.Create(new SKImageInfo(400, 800, SKColorType.Rgba8888, SKAlphaType.Premul));
		root.RenderFrameRetained(surface.Canvas, contentPreserved: false);

		void Frame(string what, bool whole = false)
		{
			TestSkiaApplication.Settle(root);
			var damage = root.RenderFrameRetained(surface.Canvas, contentPreserved: !whole);
			using var cached = surface.Snapshot();
			SKImage? reference = null;
			SkiaView.WithoutPictures(() => reference = root.Snapshot(1));
			using (reference)
				Assert.True(Differences(cached, reference!) == 0, $"{what}: the cached frame differs from an uncached one (damage {damage.Bounds})");
		}

		// Whole frames of an unchanged scene (as while scrolling): everything on screen gets recorded.
		for (var i = 0; i < 4; i++)
			Frame($"idle {i}", whole: true);
		Assert.True(root.Children.Any(HasPicture), "nothing was recorded after four unchanged frames");

		void Step(string what, Action change)
		{
			change();
			Frame(what);
			Frame(what + ", next whole frame", whole: true);
			Frame(what + ", recorded again", whole: true);
			Frame(what + ", replayed", whole: true);
		}

		Step("a deep label's text", () => ((Label)((HorizontalStackLayout)rows[1].Content!).Children[1]).Text = "Changed row");
		Step("a deep box's color", () => ((BoxView)((HorizontalStackLayout)rows[2].Content!).Children[0]).Color = Colors.OrangeRed);
		Step("a hidden label shown", () => hidden.IsVisible = true);
		Step("a row's background", () => rows[0].BackgroundColor = Colors.LightYellow);
		Step("scrolled", () => _ = scroll.ScrollToAsync(0, 300, false));
		Step("a row scrolled into view changed", () => ((Label)((HorizontalStackLayout)rows[20].Content!).Children[1]).Text = "Row twenty");
		Step("a row removed", () => stack.Children.RemoveAt(19));
		Step("a row added", () => stack.Children.Insert(19, new Label { Text = "Inserted", BackgroundColor = Colors.Pink }));
		Step("scrolled back", () => _ = scroll.ScrollToAsync(0, 0, false));
		Step("the title's size", () => title.FontSize = 32);
	}

	static bool HasPicture(SkiaView view) => view.HasCachedPicture || view.Children.Any(HasPicture);
}
