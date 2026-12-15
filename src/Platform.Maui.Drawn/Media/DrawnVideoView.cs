using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Drawn.Media;

/// <summary>How a video frame fits its view.</summary>
public enum DrawnVideoAspect
{
	/// <summary>The whole frame, letterboxed.</summary>
	Fit,
	/// <summary>Fills the view, cropping the frame.</summary>
	Fill,
	/// <summary>Stretched to the view.</summary>
	Stretch,
}

/// <summary>How <see cref="DrawnVideoView.DrawMask"/> shapes the picture.</summary>
public enum DrawnVideoMask
{
	/// <summary>No mask: the picture as it is.</summary>
	None,
	/// <summary>The picture is seen only through what the mask draws (video inside the letters).</summary>
	Inside,
	/// <summary>A sheet of <see cref="DrawnVideoView.MaskColor"/> over the picture, with what the mask draws knocked out of it.</summary>
	KnockOut,
}

/// <summary>
/// Shows video (a player's or a camera's picture) inside the drawn scene: each frame is drawn like an image, so
/// anything drawn over the view sits on top of it, and the view's clip, transforms and opacity apply. Each backend
/// adapter draws it with its backend's own video node.
/// </summary>
/// <remarks>It has no natural size: it fills what the layout offers (320×180 when nothing constrains it).</remarks>
public class DrawnVideoView : View
{
	public static readonly BindableProperty SourceProperty = BindableProperty.Create(nameof(Source), typeof(IDrawnVideoSource), typeof(DrawnVideoView));

	public static readonly BindableProperty AspectProperty = BindableProperty.Create(nameof(Aspect), typeof(DrawnVideoAspect), typeof(DrawnVideoView), DrawnVideoAspect.Fit);

	public static readonly BindableProperty MirrorProperty = BindableProperty.Create(nameof(Mirror), typeof(bool?), typeof(DrawnVideoView));

	public static readonly BindableProperty ShowFrameProperty = BindableProperty.Create(nameof(ShowFrame), typeof(bool), typeof(DrawnVideoView), true);

	public static readonly BindableProperty ColorMatrixProperty = BindableProperty.Create(nameof(ColorMatrix), typeof(float[]), typeof(DrawnVideoView));

	public static readonly BindableProperty MaskProperty = BindableProperty.Create(nameof(Mask), typeof(DrawnVideoMask), typeof(DrawnVideoView), DrawnVideoMask.None);

	public static readonly BindableProperty MaskColorProperty = BindableProperty.Create(nameof(MaskColor), typeof(Color), typeof(DrawnVideoView));

	Action<ICanvas, RectF>? _drawMask;

	/// <summary>What to show; the view redraws whenever the source has a new frame.</summary>
	public IDrawnVideoSource? Source
	{
		get => (IDrawnVideoSource?)GetValue(SourceProperty);
		set => SetValue(SourceProperty, value);
	}

	public DrawnVideoAspect Aspect
	{
		get => (DrawnVideoAspect)GetValue(AspectProperty);
		set => SetValue(AspectProperty, value);
	}

	/// <summary>Mirrors the picture horizontally; null follows the source (a front camera is mirrored).</summary>
	public bool? Mirror
	{
		get => (bool?)GetValue(MirrorProperty);
		set => SetValue(MirrorProperty, value);
	}

	/// <summary>False hides the picture (a camera's ShowPreview) while the source keeps running.</summary>
	public bool ShowFrame
	{
		get => (bool)GetValue(ShowFrameProperty);
		set => SetValue(ShowFrameProperty, value);
	}

	/// <summary>A 4×5 colour matrix applied to the picture (row-major [r g b a offset], offsets in 0..1), or null.</summary>
	public float[]? ColorMatrix
	{
		get => (float[]?)GetValue(ColorMatrixProperty);
		set => SetValue(ColorMatrixProperty, value);
	}

	/// <summary>How <see cref="DrawMask"/> shapes the picture.</summary>
	public DrawnVideoMask Mask
	{
		get => (DrawnVideoMask)GetValue(MaskProperty);
		set => SetValue(MaskProperty, value);
	}

	/// <summary>The sheet's colour for <see cref="DrawnVideoMask.KnockOut"/>.</summary>
	public Color? MaskColor
	{
		get => (Color?)GetValue(MaskColorProperty);
		set => SetValue(MaskColorProperty, value);
	}

	/// <summary>
	/// Draws the mask in the view's coordinates (any opaque colour: only its coverage counts), while <see cref="Mask"/>
	/// isn't None. Call <see cref="InvalidateMask"/> when what it draws changes.
	/// </summary>
	public Action<ICanvas, RectF>? DrawMask
	{
		get => _drawMask;
		set
		{
			_drawMask = value;
			InvalidateMask();
		}
	}

	/// <summary>Redraws the view with the mask as <see cref="DrawMask"/> now draws it.</summary>
	public void InvalidateMask() => Handler?.Invoke(nameof(InvalidateMask));
}
