using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Controls;

/// <summary>
/// The text and picker fields' frames per platform look (ImpellerControlStyle.EntryFrame / EditorFrame / SearchBarFrame /
/// PickerFrame), theming them away (WithoutFieldFrames) and ShowFrame. Drawing needs a GPU, so this checks the tokens
/// and the fields' layout: a frame style brings its text padding and height.
/// </summary>
[Collection("Impeller app")]
public class FieldFrameTests
{
	static ImpellerView Find(ImpellerView view, string id)
		=> FindOrNull(view, id) ?? throw new InvalidOperationException($"no node {id}");

	static ImpellerView? FindOrNull(ImpellerView view, string id)
		=> view.AutomationId == id ? view : view.Children.Select(c => FindOrNull(c, id)).FirstOrDefault(v => v is not null);

	/// <summary>Opens a page of the given views under the light theme with <paramref name="controls"/>.</summary>
	static ImpellerRoot Open(ImpellerControlStyle controls, params View[] views)
	{
		_ = TestImpellerApplication.Instance;
		var light = ImpellerTheme.Light;
		try
		{
			ImpellerTheme.Light = light with { Controls = controls };
			var stack = new VerticalStackLayout { Padding = 20, Spacing = 20 };
			foreach (var view in views)
				stack.Add(view);
			var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = stack });
			return root;
		}
		finally
		{
			ImpellerTheme.Light = light;
		}
	}

	[Fact]
	public void EachLookFramesItsFieldsAsTheNativeControls()
	{
		var drawn = ImpellerControlStyle.For(ImpellerControlLook.Drawn, dark: false);
		Assert.All(new[] { drawn.EntryFrame, drawn.EditorFrame, drawn.SearchBarFrame, drawn.PickerFrame }, f => Assert.Equal(ImpellerFieldFrame.Outline, f.Kind));

		var ios = ImpellerControlStyle.For(ImpellerControlLook.iOS, dark: false);
		Assert.Equal(ImpellerFieldFrame.RoundedRect, ios.EntryFrame.Kind);
		Assert.Equal(ImpellerFieldFrame.None, ios.EditorFrame.Kind);
		Assert.Equal(ImpellerFieldFrame.Filled, ios.SearchBarFrame.Kind);
		Assert.True(ios.SearchBarFrame.IconCenter > 0);
		Assert.Equal(ImpellerFieldFrame.RoundedRect, ios.PickerFrame.Kind);

		var android = ImpellerControlStyle.For(ImpellerControlLook.Android, dark: false);
		Assert.All(new[] { android.EntryFrame, android.EditorFrame, android.SearchBarFrame, android.PickerFrame }, f => Assert.Equal(ImpellerFieldFrame.Underline, f.Kind));
		Assert.True(android.SearchBarFrame.IconCenter > 0);
	}

	[Theory]
	[InlineData(ImpellerControlLook.Drawn)]
	[InlineData(ImpellerControlLook.iOS)]
	[InlineData(ImpellerControlLook.Android)]
	public void WithoutFieldFramesDropsEveryFrameButKeepsTheTextPlacement(ImpellerControlLook look)
	{
		var style = ImpellerControlStyle.For(look, dark: false);
		var away = style.WithoutFieldFrames();
		var pairs = new[] { (style.EntryFrame, away.EntryFrame), (style.EditorFrame, away.EditorFrame), (style.SearchBarFrame, away.SearchBarFrame), (style.PickerFrame, away.PickerFrame) };
		Assert.All(pairs, p =>
		{
			Assert.Equal(ImpellerFieldFrame.None, p.Item2.Kind);
			Assert.Equal(p.Item1.Padding, p.Item2.Padding);
			Assert.Equal(p.Item1.MinHeight, p.Item2.MinHeight);
			Assert.Equal(p.Item1.IconCenter, p.Item2.IconCenter);
		});
	}

	[Fact]
	public void HandlersTellTheFieldWhichFrameItTakes()
	{
		var root = Open(ImpellerControlStyle.For(ImpellerControlLook.Drawn, dark: false),
			new Entry { AutomationId = "entry" },
			new Editor { AutomationId = "editor" },
			new SearchBar { AutomationId = "search" });
		Assert.Equal(ImpellerTextFieldKind.Entry, ((ImpellerTextBoxView)Find(root, "entry")).FieldKind);
		Assert.Equal(ImpellerTextFieldKind.Editor, ((ImpellerTextBoxView)Find(root, "editor")).FieldKind);
		Assert.Equal(ImpellerTextFieldKind.SearchBar, ((ImpellerTextBoxView)Find(root, "search")).FieldKind);
	}

	[Fact]
	public void iOSSearchBarIsAsTallAsUISearchBarUnlessItsFrameIsOff()
	{
		var plain = new SearchBar { AutomationId = "plain" };
		var bare = new SearchBar { AutomationId = "bare" };
		ImpellerViewProperties.SetShowFrame(bare, false);
		var root = Open(ImpellerControlStyle.For(ImpellerControlLook.iOS, dark: false), plain, bare);
		Assert.Equal(70, Find(root, "plain").Height);
		var node = (ImpellerTextBoxView)Find(root, "bare");
		Assert.False(node.ShowFrame);
		Assert.True(node.Height < 70);
	}

	[Fact]
	public void ThemedAwaySearchBarKeepsItsHeight()
	{
		var root = Open(ImpellerControlStyle.For(ImpellerControlLook.iOS, dark: false).WithoutFieldFrames(), new SearchBar { AutomationId = "search" });
		var node = (ImpellerTextBoxView)Find(root, "search");
		Assert.True(node.ShowFrame);
		Assert.Equal(70, node.Height);
	}

	[Fact]
	public void AndroidEntryLeavesRoomForItsUnderline()
	{
		var root = Open(ImpellerControlStyle.For(ImpellerControlLook.Android, dark: false), new Entry { AutomationId = "entry" });
		var drawnRoot = Open(ImpellerControlStyle.For(ImpellerControlLook.Drawn, dark: false), new Entry { AutomationId = "entry" });
		Assert.True(Find(root, "entry").Height > Find(drawnRoot, "entry").Height);
	}

	[Fact]
	public void AppPaddingWinsOverTheFrameStyles()
	{
		_ = TestImpellerApplication.Instance;
		var light = ImpellerTheme.Light;
		try
		{
			ImpellerTheme.Light = light with { Controls = ImpellerControlStyle.For(ImpellerControlLook.Android, dark: false) };
			var styled = new ImpellerTextBoxView().Measure(300, double.PositiveInfinity).Height;
			var padded = new ImpellerTextBoxView { Padding = new Microsoft.Maui.Thickness(0) }.Measure(300, double.PositiveInfinity).Height;
			Assert.True(padded < styled);
		}
		finally
		{
			ImpellerTheme.Light = light;
		}
	}
}
