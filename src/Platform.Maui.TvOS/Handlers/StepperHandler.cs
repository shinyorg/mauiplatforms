using CoreGraphics;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>
/// tvOS has no UIStepper: a minus and a plus button side by side, each its own focus stop (Left and Right move
/// between them), as the stepper looks on iOS. A button at its end of the range dims and does nothing.
/// </summary>
public class TvOSStepperView : UIView
{
    protected TvOSStepperView(ObjCRuntime.NativeHandle handle) : base(handle) { }

    const double ButtonWidth = 96;
    const double ButtonHeight = 66;
    const double Spacing = 16;

    static UIImage? Symbol(string name) => UIImage.GetSystemImage(name, UIImageSymbolConfiguration.Create(30, UIImageSymbolWeight.Bold));

    public TvOSStepperView()
    {
        Minus = Make("minus", "Decrement");
        Plus = Make("plus", "Increment");
        AddSubview(Minus);
        AddSubview(Plus);
    }

    public TvOSButton Minus { get; } = null!;

    public TvOSButton Plus { get; } = null!;

    static TvOSButton Make(string symbol, string label)
    {
        var button = new TvOSButton { AccessibilityLabel = label };
        button.SetImage(Symbol(symbol), UIControlState.Normal);
        return button;
    }

    public override CGSize SizeThatFits(CGSize size) => new(ButtonWidth * 2 + Spacing, ButtonHeight);

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var height = Math.Min((double)Bounds.Height, ButtonHeight);
        var y = (Bounds.Height - height) / 2;
        var width = Math.Max(0, Math.Min(ButtonWidth, ((double)Bounds.Width - Spacing) / 2));
        TvOSTransforms.Arrange(Minus, new CGRect(0, y, width, height));
        TvOSTransforms.Arrange(Plus, new CGRect(width + Spacing, y, width, height));
    }
}

public partial class StepperHandler : TvOSViewHandler<IStepper, TvOSStepperView>
{
    public static readonly IPropertyMapper<IStepper, StepperHandler> Mapper =
        new PropertyMapper<IStepper, StepperHandler>(ViewMapper)
        {
            [nameof(IRange.Minimum)] = MapRange,
            [nameof(IRange.Maximum)] = MapRange,
            [nameof(IRange.Value)] = MapRange,
            [nameof(IStepper.Interval)] = MapRange,
            [nameof(IView.Background)] = MapBackground,
        };

    public StepperHandler() : base(Mapper)
    {
    }

    protected override TvOSStepperView CreatePlatformView() => new();

    protected override void ConnectHandler(TvOSStepperView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.Minus.PrimaryActionTriggered += OnMinus;
        platformView.Plus.PrimaryActionTriggered += OnPlus;
    }

    protected override void DisconnectHandler(TvOSStepperView platformView)
    {
        platformView.Minus.PrimaryActionTriggered -= OnMinus;
        platformView.Plus.PrimaryActionTriggered -= OnPlus;
        base.DisconnectHandler(platformView);
    }

    void OnMinus(object? sender, EventArgs e) => Step(-1);

    void OnPlus(object? sender, EventArgs e) => Step(1);

    void Step(int direction)
    {
        if (VirtualView is not { } stepper)
            return;
        var next = Math.Clamp(stepper.Value + direction * stepper.Interval, stepper.Minimum, stepper.Maximum);
        if (next != stepper.Value)
            stepper.Value = next;
    }

    public static void MapRange(StepperHandler handler, IStepper stepper)
    {
        // dimmed rather than disabled: a disabled button can't keep the focus, which would jump somewhere else
        handler.PlatformView.Minus.Alpha = stepper.Value > stepper.Minimum ? 1f : 0.45f;
        handler.PlatformView.Plus.Alpha = stepper.Value < stepper.Maximum ? 1f : 0.45f;
        handler.PlatformView.AccessibilityValue = stepper.Value.ToString(System.Globalization.CultureInfo.CurrentCulture);
    }

    public static void MapBackground(StepperHandler handler, IStepper stepper)
    {
        var color = stepper.Background is Graphics.SolidPaint { Color: { } solid } ? solid.ToPlatformColor() : null;
        handler.PlatformView.Minus.CustomBackground = color;
        handler.PlatformView.Plus.CustomBackground = color;
    }
}
