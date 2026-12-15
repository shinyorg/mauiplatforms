using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Drawn;

/// <summary>
/// Effects that read what the window has already drawn under a control: the part of drawing a Maui.Graphics
/// <see cref="ICanvas"/> has no words for. Handed to <see cref="DrawnDecorator.DrawBackdrop"/> when the control's
/// <see cref="DrawnDecorator.ReadsBackdrop"/> is true.
/// </summary>
public interface IDrawnBackdrop
{
	/// <summary>False where the backend can't read its own target back (the area is then left as it is).</summary>
	bool IsSupported { get; }

	/// <summary>
	/// Blurs what lies under <paramref name="bounds"/> (control coordinates), inside a rounded rectangle with
	/// <paramref name="cornerRadius"/>. <paramref name="sigma"/> is the Gaussian's standard deviation in
	/// device-independent units; the backend scales it with the window's pixel density.
	/// </summary>
	void Blur(RectF bounds, float cornerRadius, float sigma);
}
