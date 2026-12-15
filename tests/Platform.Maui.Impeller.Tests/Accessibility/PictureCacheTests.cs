using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;

namespace Platform.Maui.Impeller.Tests.Accessibility;

/// <summary>
/// The picture cache (unchanged subtrees recorded once and replayed): on-screen subtrees get recorded, a change drops
/// the pictures of the changed node and every ancestor, and nothing scrolled away is recorded.
/// </summary>
[Collection("Impeller app")]
public class PictureCacheTests
{
	[Fact]
	public void ChangesDropTheirAncestorsPictures()
	{
		var labels = Enumerable.Range(0, 60).Select(i => new Label { Text = $"Row {i}" }).ToList();
		var stack = new VerticalStackLayout { Spacing = 6 };
		foreach (var label in labels)
			stack.Children.Add(new Border { Padding = 8, BackgroundColor = Colors.White, Content = label });
		var title = new Label { Text = "Title" };
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = new VerticalStackLayout { Children = { title, new ScrollView { Content = stack, HeightRequest = 600 } } } }, 400, 800);

		void Whole()
		{
			TestImpellerApplication.Settle(root);
			using var canvas = new ImpellerCanvas();
			root.RenderFrameRetained(canvas, contentPreserved: false);
		}

		for (var i = 0; i < 4; i++)
			Whole();

		var first = Node(root, labels[0]);
		var last = Node(root, labels[^1]);
		Assert.True(Chain(first).Any(v => v.HasCachedPicture), "an on-screen row wasn't recorded");
		Assert.False(Chain(last).Any(v => v.HasCachedPicture), "a row scrolled away was recorded");
		Assert.False(Node(root, stack).HasCachedPicture, "the scroll content (mostly off screen) was recorded");

		labels[0].Text = "Changed";
		Assert.False(Chain(first).Any(v => v.HasCachedPicture), "a change left a picture on the node or an ancestor");
		Assert.Contains(Chain(Node(root, title)), v => v.HasCachedPicture);

		for (var i = 0; i < 4; i++)
			Whole();
		Assert.True(Chain(first).Any(v => v.HasCachedPicture), "the changed row wasn't recorded again");
	}

	static ImpellerView Node(ImpellerView view, IView target)
		=> Find(view, target) ?? throw new InvalidOperationException($"no node for {target}");

	static ImpellerView? Find(ImpellerView view, IView target)
		=> ReferenceEquals(view.VirtualView, target) ? view : view.Children.Select(c => Find(c, target)).FirstOrDefault(v => v is not null);

	static IEnumerable<ImpellerView> Chain(ImpellerView view)
	{
		for (var v = view; v is not null; v = v.Parent)
			yield return v;
	}
}
