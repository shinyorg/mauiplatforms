using Microsoft.Maui;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Handlers;
using Microsoft.Maui.Platform.Impeller;

namespace Shiny.Maui.Controls.Impeller.Handlers;

/// <summary>
/// <see cref="FrostedGlassView"/> with a real backdrop blur. On <c>net11.0</c> the control only lays a translucent tint
/// over its content (its blur is native code on iOS and Android); here its node first blurs whatever the window has
/// already drawn beneath it, then the control's tint and content draw on top as usual.
/// </summary>
/// <remarks>
/// The blur is a backdrop layer (<see cref="ImpellerCanvas.SaveLayerWithBackdrop"/>), which filters the destination under the
/// layer's bounds where the platform canvas can read it back. The layer is drawn with the canvas's current matrix and clip, so the
/// blurred area follows the view through scrolling, transforms and every clip its ancestors set (a scroll view's
/// viewport, a rounded Border), and the blur's strength scales with the window's pixel density.
/// </remarks>
public class ImpellerFrostedGlassHandler : ContentViewHandler
{
	public static IPropertyMapper<FrostedGlassView, ImpellerFrostedGlassHandler> FrostedGlassMapper =
		new PropertyMapper<FrostedGlassView, ImpellerFrostedGlassHandler>(Mapper)
		{
			[nameof(FrostedGlassView.BlurRadius)] = static (h, v) => h.Glass.BlurRadius = v.BlurRadius,
			[nameof(FrostedGlassView.CornerRadius)] = static (h, v) => h.Glass.CornerRadius = v.CornerRadius,
		};

	public ImpellerFrostedGlassHandler() : base(FrostedGlassMapper)
	{
	}

	ImpellerFrostedGlassNode Glass => (ImpellerFrostedGlassNode)PlatformView;

	protected override ImpellerBorderView CreatePlatformView() => new ImpellerFrostedGlassNode();
}

/// <summary>A content node that blurs what lies beneath it before drawing its children.</summary>
public class ImpellerFrostedGlassNode : ImpellerBorderView
{
	double _blurRadius;
	double _cornerRadius;

	/// <summary>The blur radius, in device-independent units (the platforms' blur radius: 0 draws no blur).</summary>
	public double BlurRadius { get => _blurRadius; set => Set(ref _blurRadius, Math.Max(0, value)); }

	/// <summary>The corner radius of the blurred area, matching the control's rounded clip.</summary>
	public double CornerRadius { get => _cornerRadius; set => Set(ref _cornerRadius, Math.Max(0, value)); }

	// The blur samples what is drawn under it: a partial frame repaints the whole glass once anything under it changes.
	protected override bool ReadsBackdrop => _blurRadius > 0;

	protected override void DrawBackground(ImpellerCanvas canvas)
	{
		DrawBackdrop(canvas);
		base.DrawBackground(canvas);
	}

	void DrawBackdrop(ImpellerCanvas canvas)
	{
		if (_blurRadius <= 0 || Width <= 0 || Height <= 0)
			return;

		var bounds = RenderRect.Create((float)Width, (float)Height);
		var radius = (float)Math.Min(_cornerRadius, Math.Min(Width, Height) / 2);
		// A radius as Android's RenderEffect and Skia's blur mask filters convert it.
		var sigma = 0.57735f * (float)_blurRadius + 0.5f;

		var save = canvas.Save();
		canvas.ClipRoundRect(new RenderRoundRect(bounds, radius, radius), RenderClipOperation.Intersect, antialias: true);
		// Clamp: the blur samples beyond the bounds take the edge's colors instead of fading to transparent black.
		canvas.SaveLayerWithBackdrop(bounds, RenderImageFilter.CreateBlur(sigma, sigma, RenderShaderTileMode.Clamp));
		canvas.RestoreToCount(save);
	}
}
