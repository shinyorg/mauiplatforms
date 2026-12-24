using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller;
using Platform.Maui.Impeller.Tests.Accessibility;

namespace Platform.Maui.Impeller.Tests.Controls;

/// <summary>
/// Turning a node right to left mirrors what its descendants that match it draw (a slider's track fills from the other
/// end): they are invalidated, and the pictures they recorded the other way round go.
/// </summary>
[Collection("Impeller app")]
public class FlowDirectionPictureTests
{
	[Fact]
	public void FlippingANodesFlowDirectionDropsItsDescendantsPictures()
	{
		var slider = new Slider { Minimum = 0, Maximum = 1, Value = 0.25 };
		var layout = new VerticalStackLayout { Padding = 20, Children = { slider, new Label { Text = "Below" } } };
		var root = TestImpellerApplication.Instance.Open(() => new ContentPage { Content = layout }, 400, 300);

		void Whole()
		{
			TestImpellerApplication.Settle(root);
			using var canvas = new ImpellerCanvas();
			root.RenderFrameRetained(canvas, contentPreserved: false);
		}

		for (var i = 0; i < 4; i++)
			Whole();
		var node = (ImpellerView)layout.Handler!.PlatformView!;
		var thumb = (ImpellerView)slider.Handler!.PlatformView!;
		Assert.True(thumb.HasCachedPicture || node.HasCachedPicture, "nothing was recorded after four unchanged frames");

		// On the node alone, as a handler or a control sets it: nothing else invalidates the slider, which matches it.
		node.FlowDirection = FlowDirection.RightToLeft;
		Assert.True(thumb.IsRightToLeft);
		Assert.False(thumb.HasCachedPicture, "the slider kept the picture it recorded left to right");
		Assert.True(thumb.PaintDirty, "the slider wasn't invalidated");
	}
}
