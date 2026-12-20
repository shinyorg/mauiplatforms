using System.Collections.ObjectModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Handlers;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Controls;

/// <summary>Changing a CollectionView's items leaves the rows in view where they are, in the views they had.</summary>
[Collection("Impeller app")]
public class CollectionViewUpdateTests
{
	sealed class Item(int id, double height)
	{
		public int Id => id;
		public double Height => height;
	}

	sealed class Scene
	{
		public required ImpellerRoot Root;
		public required CollectionView List;
		public required ObservableCollection<Item> Items;
		public int Binds;

		public ImpellerItemsView Node => (ImpellerItemsView)List.Handler!.PlatformView!;

		public Dictionary<int, (double Top, ImpellerItemContainer View)> Rows()
			=> Node.Children.OfType<ImpellerItemContainer>()
				.ToDictionary(c => Items[c.ItemIndex].Id, c => (c.Frame.Y - Node.ScrollOffset.Y, c));

		public void Settle() => TestImpellerApplication.Settle(Root);

		public void ScrollTo(double y)
		{
			Node.ScrollTo(0, y, false);
			Settle();
		}
	}

	// Uneven rows, the first one unlike the rest: the estimate from it is wrong for nearly all of them.
	static double HeightOf(int id) => id == 0 ? 30 : 60 + id * 7 % 40;

	static Scene Open(int count = 200)
	{
		Scene? scene = null;
		var items = new ObservableCollection<Item>(Enumerable.Range(0, count).Select(i => new Item(i, HeightOf(i))));
		var list = new CollectionView
		{
			SelectionMode = SelectionMode.Single,
			ItemTemplate = new DataTemplate(() =>
			{
				var view = new Grid();
				view.BindingContextChanged += (_, _) =>
				{
					if (view.BindingContext is Item item)
					{
						view.HeightRequest = item.Height;
						if (scene is not null)
							scene.Binds++;
					}
				};
				return view;
			}),
			ItemsSource = items,
		};
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = list });
		return scene = new Scene { Root = root, List = list, Items = items };
	}

	static void AssertStayed(Scene scene, Dictionary<int, (double Top, ImpellerItemContainer View)> before, params int[] except)
	{
		var after = scene.Rows();
		var inView = before.Where(r => r.Value.Top is >= 0 and < 700 && !except.Contains(r.Key)).ToList();
		Assert.NotEmpty(inView);
		foreach (var (id, row) in inView)
		{
			Assert.Equal(row.Top, after[id].Top, 0.5);
			Assert.Same(row.View, after[id].View);
		}
	}

	static int MiddleId(Scene scene) => scene.Rows().Where(r => r.Value.Top > 200).MinBy(r => r.Value.Top).Key;

	[Fact]
	public void ReplacingARowKeepsTheRestAndRebindsOnlyIt()
	{
		var scene = Open();
		scene.ScrollTo(5000);
		var before = scene.Rows();
		var id = MiddleId(scene);
		var view = before[id].View;
		scene.Binds = 0;

		scene.Items[id] = new Item(id, HeightOf(id));
		scene.Settle();

		AssertStayed(scene, before);
		Assert.Same(view, scene.Rows()[id].View);
		Assert.Equal(1, scene.Binds);
	}

	[Fact]
	public void InsertingAndRemovingAboveKeepsTheRowsInView()
	{
		var scene = Open();
		scene.ScrollTo(5000);
		var before = scene.Rows();
		scene.Items.Insert(0, new Item(1000, 90));
		scene.Settle();
		AssertStayed(scene, before);
		scene.Items.RemoveAt(3);
		scene.Items.RemoveAt(2);
		scene.Settle();
		AssertStayed(scene, before);
	}

	[Fact]
	public void ARowMovedToTheTopIsNotFollowed()
	{
		var scene = Open();
		scene.ScrollTo(5000);
		var before = scene.Rows();
		var first = before.Where(r => r.Value.Top + r.Value.View.Height > 0).MinBy(r => r.Value.Top).Key;
		scene.Items.Move(first, 0);
		scene.Settle();
		Assert.True(scene.Node.ScrollOffset.Y > 4000);
		// The rows after it close the gap or stay: either way they are still in view.
		Assert.Contains(first + 2, scene.Rows().Keys);
	}

	[Fact]
	public void NewItemsShowWhenAtTheTop()
	{
		var scene = Open();
		scene.Items.Insert(0, new Item(1000, 90));
		scene.Settle();
		Assert.Equal(0, scene.Node.ScrollOffset.Y);
		Assert.Equal(0, scene.Rows()[1000].Top, 0.5);
	}

	[Fact]
	public void ScrollToARowInViewMovesNothing()
	{
		var scene = Open();
		scene.ScrollTo(5000);
		var before = scene.Rows();
		var id = MiddleId(scene);
		scene.Items[id] = new Item(id, HeightOf(id));
		scene.List.ScrollTo(scene.Items[id], position: ScrollToPosition.MakeVisible, animate: false);
		scene.Settle();
		AssertStayed(scene, before);
	}

	[Theory]
	[InlineData(ScrollToPosition.Start)]
	[InlineData(ScrollToPosition.Center)]
	[InlineData(ScrollToPosition.End)]
	public void ScrollToLandsOnTheRow(ScrollToPosition position)
	{
		var scene = Open();
		foreach (var id in new[] { 150, 40 })
		{
			scene.List.ScrollTo(id, position: position, animate: false);
			scene.Settle();
			var row = scene.Rows()[id];
			var expected = position switch
			{
				ScrollToPosition.Start => 0,
				ScrollToPosition.Center => (scene.Node.Height - row.View.Height) / 2,
				_ => scene.Node.Height - row.View.Height,
			};
			Assert.Equal(expected, row.Top, 0.5);
		}
	}

	[Fact]
	public void ScrollingBackUpOverUnmeasuredRowsDoesNotJump()
	{
		var scene = Open();
		scene.ScrollTo(6000);
		for (var i = 0; i < 40; i++)
		{
			var before = scene.Rows();
			scene.ScrollTo(scene.Node.ScrollOffset.Y - 50);
			var after = scene.Rows();
			foreach (var id in before.Where(r => r.Value.Top is >= 0 and < 600).Select(r => r.Key))
				Assert.Equal(before[id].Top + 50, after[id].Top, 0.5);
		}
	}

	[Fact]
	public void RemovingEverythingAndAddingAgainWorks()
	{
		var scene = Open();
		scene.ScrollTo(5000);
		scene.Items.Clear();
		scene.Settle();
		Assert.Empty(scene.Rows());
		Assert.Equal(0, scene.Node.ScrollOffset.Y);
		scene.Items.Add(new Item(1, 50));
		scene.Settle();
		Assert.Single(scene.Rows());
	}
}
