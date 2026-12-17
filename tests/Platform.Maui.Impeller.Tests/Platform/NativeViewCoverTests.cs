using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Microsoft.Maui.Platform.Impeller.Controls;
using Platform.Maui.Impeller.Tests.Accessibility;
using Platform.Maui.Impeller.Tests.Text;
using Xunit;

namespace Platform.Maui.Impeller.Tests.Platform;

/// <summary>When a platform view (a web view) over the canvas is hidden because something is drawn over it.</summary>
public class NativeViewCoverTests
{
	static (ImpellerRoot Root, ImpellerView Web, ImpellerView Button) Scene()
	{
		_ = TestFonts.OpenSansFace; // the tooltip lays out its text
		var host = new TestWindowHost(800, 600);
		var root = new ImpellerRoot(host);
		host.Attach(root);
		root.OnHostResized();
		var content = new ImpellerView();
		root.SetContent(content, null);
		var web = new ImpellerView { Frame = new Rect(400, 0, 400, 600) };
		var button = new ImpellerView { Frame = new Rect(0, 0, 100, 30) };
		content.Add(web);
		content.Add(button);
		return (root, web, button);
	}

	[Fact]
	public void ATooltipElsewhereDoesNotCoverTheView()
	{
		var (root, web, button) = Scene();
		var tip = new ImpellerToolTip("Archive", new Point(20, 10), button);
		root.ShowOverlay(tip);
		tip.Layout(new Size(800, 600));
		Assert.False(root.IsCovered(web));
	}

	[Fact]
	public void ATooltipOverTheViewCoversIt()
	{
		var (root, web, button) = Scene();
		var tip = new ImpellerToolTip("Archive", new Point(500, 100), button);
		root.ShowOverlay(tip);
		tip.Layout(new Size(800, 600));
		Assert.True(root.IsCovered(web));
	}

	[Fact]
	public void ATooltipGoesWhenItsViewLeavesTheWindow()
	{
		var (root, web, button) = Scene();
		var tip = new ImpellerToolTip("Archive", new Point(500, 100), button);
		root.ShowOverlay(tip);
		tip.Layout(new Size(800, 600));
		button.Parent!.Remove(button);
		Assert.Null(tip.Root);
		Assert.False(root.IsCovered(web));
	}
}
