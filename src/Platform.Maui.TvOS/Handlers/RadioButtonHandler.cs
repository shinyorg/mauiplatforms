using CoreAnimation;
using CoreGraphics;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>
/// A radio button the remote can land on: Select checks it (and MAUI unchecks the others of its group). With a
/// ControlTemplate the template is shown on the focusable platter; otherwise the button draws a ring, filled when
/// checked, beside its text.
/// </summary>
public partial class RadioButtonHandler : TvOSViewHandler<IRadioButton, TvOSControlView>
{
    public static readonly IPropertyMapper<IRadioButton, RadioButtonHandler> Mapper =
        new PropertyMapper<IRadioButton, RadioButtonHandler>(ViewMapper)
        {
            [nameof(IRadioButton.IsChecked)] = MapIsChecked,
            [nameof(IContentView.Content)] = MapContent,
            [nameof(ITextStyle.TextColor)] = MapTextColor,
            [nameof(ITextStyle.Font)] = MapFont,
            [nameof(IView.Background)] = MapBackground,
            [nameof(IButtonStroke.StrokeColor)] = MapStroke,
            [nameof(IButtonStroke.StrokeThickness)] = MapStroke,
            [nameof(IButtonStroke.CornerRadius)] = MapStroke,
        };

    const double Ring = 34;
    const double Gap = 18;
    static readonly UIEdgeInsets Padding = new(16, 24, 16, 32);

    readonly UILabel _label = new() { Font = UIFont.SystemFontOfSize(29, UIFontWeight.Medium), Lines = 1 };
    readonly CAShapeLayer _ring = new() { LineWidth = 3, FillColor = UIColor.Clear.CGColor };
    readonly CAShapeLayer _dot = new();
    UIColor? _textColor;

    public RadioButtonHandler() : base(Mapper)
    {
    }

    protected override TvOSControlView CreatePlatformView() => new();

    protected override void ConnectHandler(TvOSControlView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.Activated += OnActivated;
        platformView.FocusChanged = OnFocusChanged;
    }

    protected override void DisconnectHandler(TvOSControlView platformView)
    {
        platformView.Activated -= OnActivated;
        platformView.FocusChanged = null;
        base.DisconnectHandler(platformView);
    }

    void OnActivated(object? sender, EventArgs e)
    {
        if (VirtualView != null)
            VirtualView.IsChecked = true;
    }

    void OnFocusChanged(bool focused)
    {
        if (VirtualView is Microsoft.Maui.Controls.VisualElement element)
            UpdateFocusVisualState(element, focused);
        UpdateColors();
    }

    bool Templated => VirtualView is IContentView { PresentedContent: IView };

    public static void MapContent(RadioButtonHandler handler, IRadioButton radio)
    {
        var view = handler.PlatformView;
        if (handler.MauiContext == null)
            return;
        foreach (var subview in view.Subviews)
            subview.RemoveFromSuperview();
        view.Layer.Sublayers?.Where(l => l == handler._ring || l == handler._dot).ToList().ForEach(l => l.RemoveFromSuperLayer());

        if (radio is IContentView { PresentedContent: IView content } templated)
        {
            // the template draws the radio (its "Checked" visual state follows IsChecked); the platter only shows focus
            view.Platter = null;
            view.WhitensOnFocus = false;
            view.MeasureContent = null;
            view.LayoutContent = null;
            view.CrossPlatformMeasure = templated.CrossPlatformMeasure;
            view.CrossPlatformArrange = templated.CrossPlatformArrange;
            view.AddSubview(content.ToTvOSPlatform(handler.MauiContext));
        }
        else
        {
            view.Platter = TvOSControlView.DefaultPlatter;
            view.WhitensOnFocus = true;
            view.CrossPlatformMeasure = null;
            view.CrossPlatformArrange = null;
            handler._label.Text = (radio as Microsoft.Maui.Controls.RadioButton)?.ContentAsString() ?? string.Empty;
            view.AddSubview(handler._label);
            view.Layer.AddSublayer(handler._ring);
            view.Layer.AddSublayer(handler._dot);
            view.MeasureContent = handler.MeasureNative;
            view.LayoutContent = handler.LayoutNative;
        }
        view.AccessibilityLabel = handler._label.Text;
        handler.UpdateColors();
        radio.InvalidateMeasure();
        view.SetNeedsLayout();
    }

    CGSize MeasureNative(CGSize available)
    {
        var text = _label.SizeThatFits(new CGSize(nfloat.MaxValue, nfloat.MaxValue));
        return new CGSize(
            Math.Ceiling(Padding.Left + Ring + Gap + text.Width + Padding.Right),
            Math.Ceiling(Padding.Top + Math.Max(Ring, text.Height) + Padding.Bottom));
    }

    void LayoutNative(CGRect bounds)
    {
        var ringRect = new CGRect(Padding.Left, (bounds.Height - Ring) / 2, Ring, Ring);
        _ring.Path = UIBezierPath.FromOval(ringRect.Inset(1.5f, 1.5f)).CGPath;
        _dot.Path = UIBezierPath.FromOval(ringRect.Inset(9, 9)).CGPath;
        var x = ringRect.Right + Gap;
        _label.Frame = new CGRect(x, 0, Math.Max(0, bounds.Width - x - Padding.Right), bounds.Height);
    }

    void UpdateColors()
    {
        var view = PlatformView;
        if (view == null)
            return;
        view.Foreground = _textColor ?? UIColor.White;
        view.ApplyColors();
        var color = view.CurrentForeground;
        _label.TextColor = color;
        _ring.StrokeColor = color.CGColor;
        _dot.FillColor = color.CGColor;
        _dot.Hidden = VirtualView?.IsChecked != true;
    }

    public static void MapIsChecked(RadioButtonHandler handler, IRadioButton radio)
    {
        handler.PlatformView.AccessibilityValue = radio.IsChecked ? "selected" : null;
        handler.UpdateColors();
    }

    public static void MapTextColor(RadioButtonHandler handler, IRadioButton radio)
    {
        handler._textColor = (radio as ITextStyle)?.TextColor?.ToPlatformColor();
        handler.UpdateColors();
    }

    public static void MapFont(RadioButtonHandler handler, IRadioButton radio)
    {
        if (radio is not ITextStyle style)
            return;
        var font = style.Font;
        if (font.Weight == FontWeight.Regular)
            font = font.WithWeight(FontWeight.Medium);
        handler._label.Font = font.ToUIFont(29);
        radio.InvalidateMeasure();
    }

    public static void MapBackground(RadioButtonHandler handler, IRadioButton radio)
    {
        if (handler.Templated)
            return;
        handler.PlatformView.Platter = radio.Background is Graphics.SolidPaint { Color: { } color } ? color.ToPlatformColor() : TvOSControlView.DefaultPlatter;
    }

    public static void MapStroke(RadioButtonHandler handler, IRadioButton radio)
    {
        if (radio is not IButtonStroke stroke)
            return;
        var layer = handler.PlatformView.Layer;
        layer.BorderWidth = (nfloat)Math.Max(0, stroke.StrokeThickness);
        layer.BorderColor = stroke.StrokeColor?.ToPlatformColor().CGColor;
        layer.CornerRadius = stroke.CornerRadius >= 0 ? stroke.CornerRadius : 12;
    }
}
