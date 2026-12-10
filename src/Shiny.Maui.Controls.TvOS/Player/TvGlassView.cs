using CoreAnimation;
using CoreGraphics;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>The blur behind a <see cref="TvGlassView"/>.</summary>
public enum TvGlassStyle
{
    /// <summary>The system's adaptive material.</summary>
    Regular,
    /// <summary>A dark frosted glass: the player's info panel.</summary>
    Dark,
    /// <summary>The darkest glass tvOS has, for text over bright video.</summary>
    ExtraDark,
    /// <summary>A light frosted glass.</summary>
    Light,
}

/// <summary>
/// A frosted-glass panel (a native UIVisualEffectView) to put behind content over video or artwork. Put it first in a
/// Grid, under the content it backs.
/// </summary>
public class TvGlassView : View
{
    public static readonly BindableProperty GlassStyleProperty = BindableProperty.Create(nameof(GlassStyle), typeof(TvGlassStyle), typeof(TvGlassView), TvGlassStyle.Dark);
    public static readonly BindableProperty CornerRadiusProperty = BindableProperty.Create(nameof(CornerRadius), typeof(double), typeof(TvGlassView), 0d);
    public static readonly BindableProperty TintProperty = BindableProperty.Create(nameof(Tint), typeof(Color), typeof(TvGlassView));
    public static readonly BindableProperty BorderColorProperty = BindableProperty.Create(nameof(BorderColor), typeof(Color), typeof(TvGlassView));

    public TvGlassView()
    {
        InputTransparent = true;
    }

    public TvGlassStyle GlassStyle
    {
        get => (TvGlassStyle)GetValue(GlassStyleProperty);
        set => SetValue(GlassStyleProperty, value);
    }

    public double CornerRadius
    {
        get => (double)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    /// <summary>A colour washed over the blur (use a translucent one).</summary>
    public Color? Tint
    {
        get => (Color?)GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    /// <summary>A hairline around the glass, catching the light like the system's panels.</summary>
    public Color? BorderColor
    {
        get => (Color?)GetValue(BorderColorProperty);
        set => SetValue(BorderColorProperty, value);
    }
}

/// <summary>The native glass behind <see cref="TvGlassView"/>.</summary>
public class TvGlassUIView : UIVisualEffectView
{
    readonly UIView tint = new() { UserInteractionEnabled = false };

    public TvGlassUIView() : base(UIBlurEffect.FromStyle(UIBlurEffectStyle.Dark))
    {
        ClipsToBounds = true;
        UserInteractionEnabled = false;
        Layer.CornerCurve = CACornerCurve.Continuous;
        ContentView.AddSubview(tint);
    }

    public void SetStyle(TvGlassStyle style) => Effect = UIBlurEffect.FromStyle(style switch
    {
        TvGlassStyle.Regular => UIBlurEffectStyle.Regular,
        TvGlassStyle.ExtraDark => UIBlurEffectStyle.ExtraDark,
        TvGlassStyle.Light => UIBlurEffectStyle.Light,
        _ => UIBlurEffectStyle.Dark,
    });

    public void SetTint(UIColor? color) => tint.BackgroundColor = color ?? UIColor.Clear;

    public override CGSize SizeThatFits(CGSize size) => CGSize.Empty;

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        tint.Frame = ContentView.Bounds;
    }
}

public class TvGlassViewHandler() : TvOSViewHandler<TvGlassView, TvGlassUIView>(Mapper)
{
    public static readonly IPropertyMapper<TvGlassView, TvGlassViewHandler> Mapper = new PropertyMapper<TvGlassView, TvGlassViewHandler>(ViewMapper)
    {
        [nameof(TvGlassView.GlassStyle)] = (h, v) => h.PlatformView.SetStyle(v.GlassStyle),
        [nameof(TvGlassView.CornerRadius)] = (h, v) => h.PlatformView.Layer.CornerRadius = (nfloat)v.CornerRadius,
        [nameof(TvGlassView.Tint)] = (h, v) => h.PlatformView.SetTint(v.Tint == null ? null : TvTheme.ToUI(v.Tint)),
        [nameof(TvGlassView.BorderColor)] = (h, v) =>
        {
            h.PlatformView.Layer.BorderColor = v.BorderColor == null ? null : TvTheme.ToUI(v.BorderColor).CGColor;
            h.PlatformView.Layer.BorderWidth = v.BorderColor == null ? 0 : 1.5f;
        },
    };

    protected override TvGlassUIView CreatePlatformView() => new();
}
