using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.MauiGraphics;
using Platform.Maui.Graphics.Tests.Hosting;

namespace Platform.Maui.Graphics.Tests.Controls;

/// <summary>
/// Turning a node right to left mirrors what its descendants that match it draw (a slider's track fills from the other
/// end): they are invalidated, and the pictures they recorded the other way round go.
/// </summary>
[Collection("Mg app")]
public class FlowDirectionPictureTests
{
	[Fact]
	public void FlippingANodesFlowDirectionDropsItsDescendantsPictures()
	{
		var slider = new Slider { Minimum = 0, Maximum = 1, Value = 0.25 };
		var layout = new VerticalStackLayout { Padding = 20, Children = { slider, new Label { Text = "Below" } } };
		var root = TestMgApplication.Instance.Open(() => new ContentPage { Content = layout }, 400, 300);

		void Whole()
		{
			TestMgApplication.Settle(root);
			using var canvas = new MgCanvas();
			root.RenderFrameRetained(canvas, contentPreserved: false);
		}

		for (var i = 0; i < 4; i++)
			Whole();
		var node = (MgView)layout.Handler!.PlatformView!;
		var thumb = (MgView)slider.Handler!.PlatformView!;
		Assert.True(thumb.HasCachedPicture || node.HasCachedPicture, "nothing was recorded after four unchanged frames");

		// On the node alone, as a handler or a control sets it: nothing else invalidates the slider, which matches it.
		node.FlowDirection = FlowDirection.RightToLeft;
		Assert.True(thumb.IsRightToLeft);
		Assert.False(thumb.HasCachedPicture, "the slider kept the picture it recorded left to right");
		Assert.True(thumb.PaintDirty, "the slider wasn't invalidated");
	}
}
