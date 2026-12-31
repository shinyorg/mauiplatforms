using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Platform.Maui.Skia.Tests.Accessibility;

namespace Platform.Maui.Skia.Tests.Platform;

/// <summary>
/// A drag from outside the app (Finder, Explorer, the Files app, another app), as a window host drives it with
/// <see cref="SkiaExternalDrag"/>: DragOver and DragLeave go to the nearest view under the pointer with a drop
/// recognizer, its accepted operation is what the host shows the platform, and the drop hands over the text and the
/// files under "Files", as MAUI Web does.
/// </summary>
[Collection("Skia app")]
public class ExternalDragTests
{
	// The page, 400 x 400: an outer drop target (accepts Move) filling it, an inner one (accepts Copy) at its top-left
	// 0..200, a view that refuses drops (DragOver sets None) at the bottom-right 200..400, and a view without a drop
	// recognizer of its own at the top-right 200..400 x 0..200 that sits in the outer one.
	sealed class Page
	{
		public readonly List<string> Events = [];
		public DropEventArgs? Dropped;
		public readonly SkiaRoot Root;

		public Page()
		{
			var outer = new Grid { WidthRequest = 400, HeightRequest = 400 };
			outer.GestureRecognizers.Add(Recognizer("outer", DataPackageOperation.Move));

			var inner = new Rectangle { WidthRequest = 200, HeightRequest = 200, HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start, Fill = Colors.SteelBlue };
			inner.GestureRecognizers.Add(Recognizer("inner", DataPackageOperation.Copy));

			var refusing = new Rectangle { WidthRequest = 200, HeightRequest = 200, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End, Fill = Colors.Tomato };
			refusing.GestureRecognizers.Add(Recognizer("refusing", DataPackageOperation.None));

			var plain = new Rectangle { WidthRequest = 200, HeightRequest = 200, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Start, Fill = Colors.Gold };

			outer.Add(inner);
			outer.Add(refusing);
			outer.Add(plain);
			Root = TestSkiaApplication.Instance.Open(() => new ContentPage
			{
				Content = new VerticalStackLayout { Children = { outer, new Rectangle { HeightRequest = 200, Fill = Colors.Gray } } },
			}, 400, 800);
		}

		DropGestureRecognizer Recognizer(string name, DataPackageOperation accepts)
		{
			var drop = new DropGestureRecognizer { AllowDrop = true };
			drop.DragOver += (_, e) =>
			{
				Events.Add($"over {name}");
				e.AcceptedOperation = accepts;
			};
			drop.DragLeave += (_, _) => Events.Add($"leave {name}");
			drop.Drop += (_, e) =>
			{
				Events.Add($"drop {name}");
				Dropped = e;
			};
			return drop;
		}
	}

	[Fact]
	public void Over_GivesTheNearestAcceptingTargetsOperation()
	{
		var page = new Page();
		var drag = new SkiaExternalDrag(page.Root, "hello");

		Assert.Equal(DataPackageOperation.Copy, drag.Over(new Point(100, 100)));
		// A view with no drop recognizer of its own: the outer one under it takes the drag.
		Assert.Equal(DataPackageOperation.Move, drag.Over(new Point(300, 100)));
		Assert.Equal(DataPackageOperation.None, drag.Over(new Point(300, 300)));
		// Below the outer target: nothing there takes drops.
		Assert.Equal(DataPackageOperation.None, drag.Over(new Point(200, 500)));
		drag.Leave();
	}

	[Fact]
	public void MovingBetweenTargets_LeavesTheOldOne()
	{
		var page = new Page();
		var drag = new SkiaExternalDrag(page.Root);

		drag.Over(new Point(100, 100));
		drag.Over(new Point(120, 120));
		drag.Over(new Point(300, 100));
		drag.Over(new Point(300, 300));
		drag.Leave();

		Assert.Equal(["over inner", "over inner", "leave inner", "over outer", "leave outer", "over refusing", "leave refusing"], page.Events);
	}

	[Fact]
	public async Task Drop_DeliversTextAndFiles()
	{
		var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"external-drop-{Guid.NewGuid():N}.txt");
		await File.WriteAllTextAsync(path, "file body");
		try
		{
			var page = new Page();
			var drag = new SkiaExternalDrag(page.Root);
			drag.Over(new Point(100, 100));

			var dropped = await drag.Drop(new Point(100, 100), "some text", [SkiaDroppedFile.FromPath(path, "text/plain")]);

			Assert.True(dropped);
			Assert.Equal("drop inner", page.Events[^1]);
			var data = page.Dropped!.Data;
			Assert.Equal("some text", await data.GetTextAsync());
			var files = Assert.IsAssignableFrom<IReadOnlyList<SkiaDroppedFile>>(data.Properties[SkiaDroppedFile.PropertyKey]);
			var file = Assert.Single(files);
			Assert.Equal(System.IO.Path.GetFileName(path), file.FileName);
			Assert.Equal("text/plain", file.ContentType);
			Assert.Equal(9, file.Size);
			Assert.Equal(path, file.FullPath);
			await using var stream = await file.OpenReadAsync();
			using var reader = new StreamReader(stream);
			Assert.Equal("file body", await reader.ReadToEndAsync());
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public async Task Drop_UsesWhatWasKnownOnEnter_WhenTheHostGivesNothingMore()
	{
		var page = new Page();
		var drag = new SkiaExternalDrag(page.Root, "entered text");

		Assert.True(await drag.Drop(new Point(300, 100)));

		Assert.Equal("drop outer", page.Events[^1]);
		Assert.Equal("entered text", await page.Dropped!.Data.GetTextAsync());
		Assert.False(page.Dropped.Data.Properties.ContainsKey(SkiaDroppedFile.PropertyKey));
	}

	[Fact]
	public async Task Drop_IsRefused_WhenNothingAccepts()
	{
		var page = new Page();
		var drag = new SkiaExternalDrag(page.Root, "text");

		Assert.False(await drag.Drop(new Point(300, 300)));
		Assert.False(await drag.Drop(new Point(200, 500)));

		Assert.Null(page.Dropped);
		Assert.DoesNotContain(page.Events, e => e.StartsWith("drop", StringComparison.Ordinal));
		// The refusing target heard the drag end.
		Assert.Equal("leave refusing", page.Events[^1]);
	}
}
