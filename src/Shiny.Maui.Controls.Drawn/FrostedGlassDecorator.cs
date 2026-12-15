using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn;

namespace Shiny.Maui.Controls.Drawn;

/// <summary>
/// <see cref="FrostedGlassView"/> with a real backdrop blur. On <c>net11.0</c> the control only lays a translucent tint
/// over its content (its blur is native code on iOS and Android); on a drawn backend it first blurs whatever the window
/// has already drawn beneath it, then the backend draws the control's tint and content on top as for any ContentView.
/// </summary>
/// <remarks>
/// The blur is drawn with the canvas's current matrix and clip, so the blurred area follows the view through scrolling,
/// transforms and every clip its ancestors set (a scroll view's viewport, a rounded Border), and its strength scales
/// with the window's pixel density.
/// </remarks>
public sealed class FrostedGlassDecorator : DrawnDecorator
{
	FrostedGlassView Glass => (FrostedGlassView)VirtualView;

	// The blur samples what is drawn under it: a partial frame repaints the whole glass once anything under it changes.
	public override bool ReadsBackdrop => IsAttached && Glass.BlurRadius > 0;

	public override void DrawBackdrop(IDrawnBackdrop backdrop, RectF bounds)
	{
		var blurRadius = Math.Max(0, Glass.BlurRadius);
		if (blurRadius <= 0)
			return;
		// A radius as Android's RenderEffect and Skia's own blur mask filters convert it.
		var sigma = 0.57735f * (float)blurRadius + 0.5f;
		backdrop.Blur(bounds, (float)Math.Max(0, Glass.CornerRadius), sigma);
	}
}
