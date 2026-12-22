using CoreAnimation;
using CoreGraphics;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>The dots of an IndicatorView: one per item (up to MaximumVisible), the current one in the selected color.</summary>
public class TvOSIndicatorView : UIView
{
    protected TvOSIndicatorView(ObjCRuntime.NativeHandle handle) : base(handle) { }

    readonly List<CALayer> _dots = new();

    public TvOSIndicatorView()
    {
        UserInteractionEnabled = false;
    }

    public int Count { get; set; }
    public int Position { get; set; }
    public int MaximumVisible { get; set; } = int.MaxValue;
    public bool HideSingle { get; set; } = true;
    public double DotSize { get; set; } = 14;
    public bool Square { get; set; }
    public UIColor DotColor { get; set; } = UIColor.FromWhiteAlpha(1, 0.35f);
    public UIColor SelectedDotColor { get; set; } = UIColor.White;

    /// <summary>The template's layout (IndicatorTemplate) shown instead of the dots.</summary>
    public UIView? TemplatedContent { get; set; }

    double Spacing => DotSize * 0.8;

    int Visible => HideSingle && Count <= 1 ? 0 : Math.Max(0, Math.Min(Count, MaximumVisible));

    public void Refresh()
    {
        foreach (var dot in _dots)
            dot.RemoveFromSuperLayer();
        _dots.Clear();
        if (TemplatedContent == null)
        {
            for (var i = 0; i < Visible; i++)
            {
                var dot = new CALayer { CornerRadius = Square ? 2 : (nfloat)(DotSize / 2) };
                _dots.Add(dot);
                Layer.AddSublayer(dot);
            }
        }
        SetNeedsLayout();
    }

    public override CGSize SizeThatFits(CGSize size)
    {
        if (TemplatedContent != null)
            return TemplatedContent.SizeThatFits(size);
        var count = Visible;
        return count == 0 ? CGSize.Empty : new CGSize(count * DotSize + (count - 1) * Spacing, DotSize);
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if (TemplatedContent != null)
        {
            TemplatedContent.Frame = Bounds;
            return;
        }
        var count = _dots.Count;
        var width = count * DotSize + Math.Max(0, count - 1) * Spacing;
        var x = (Bounds.Width - width) / 2;
        var y = (Bounds.Height - DotSize) / 2;
        // past MaximumVisible, the last dot stands for every later item
        var selected = Math.Min(Position, count - 1);
        CATransaction.Begin();
        CATransaction.DisableActions = true;
        for (var i = 0; i < count; i++)
        {
            _dots[i].Frame = new CGRect(x + i * (DotSize + Spacing), y, DotSize, DotSize);
            _dots[i].BackgroundColor = (i == selected ? SelectedDotColor : DotColor).CGColor;
        }
        CATransaction.Commit();
    }
}

public partial class IndicatorViewHandler : TvOSViewHandler<IIndicatorView, TvOSIndicatorView>
{
    public static readonly IPropertyMapper<IIndicatorView, IndicatorViewHandler> Mapper =
        new PropertyMapper<IIndicatorView, IndicatorViewHandler>(ViewMapper)
        {
            [nameof(IIndicatorView.Count)] = MapIndicators,
            [nameof(IIndicatorView.Position)] = MapIndicators,
            [nameof(IIndicatorView.HideSingle)] = MapIndicators,
            [nameof(IIndicatorView.MaximumVisible)] = MapIndicators,
            [nameof(IIndicatorView.IndicatorSize)] = MapIndicators,
            [nameof(IIndicatorView.IndicatorColor)] = MapIndicators,
            [nameof(IIndicatorView.SelectedIndicatorColor)] = MapIndicators,
            [nameof(IIndicatorView.IndicatorsShape)] = MapIndicators,
            [nameof(ITemplatedIndicatorView.IndicatorsLayoutOverride)] = MapIndicators,
        };

    public IndicatorViewHandler() : base(Mapper)
    {
    }

    protected override TvOSIndicatorView CreatePlatformView() => new();

    public static void MapIndicators(IndicatorViewHandler handler, IIndicatorView indicator)
    {
        var view = handler.PlatformView;
        view.TemplatedContent?.RemoveFromSuperview();
        view.TemplatedContent = null;
        if (indicator is ITemplatedIndicatorView { IndicatorsLayoutOverride: { } layout } && handler.MauiContext != null)
        {
            view.TemplatedContent = layout.ToTvOSPlatform(handler.MauiContext);
            view.AddSubview(view.TemplatedContent);
        }

        view.Count = indicator.Count;
        view.Position = indicator.Position;
        view.HideSingle = indicator.HideSingle;
        view.MaximumVisible = indicator.MaximumVisible;
        view.DotSize = indicator.IndicatorSize > 0 ? indicator.IndicatorSize : 14;
        view.Square = indicator.IndicatorsShape is Microsoft.Maui.Controls.Shapes.Rectangle;
        view.DotColor = ColorOf(indicator.IndicatorColor) ?? UIColor.FromWhiteAlpha(1, 0.35f);
        view.SelectedDotColor = ColorOf(indicator.SelectedIndicatorColor) ?? UIColor.White;
        view.AccessibilityValue = indicator.Count > 0 ? $"{indicator.Position + 1} of {indicator.Count}" : null;
        view.Refresh();
        indicator.InvalidateMeasure();
    }

    static UIColor? ColorOf(Graphics.Paint? paint) => paint is Graphics.SolidPaint { Color: { } color } ? color.ToPlatformColor() : null;
}
