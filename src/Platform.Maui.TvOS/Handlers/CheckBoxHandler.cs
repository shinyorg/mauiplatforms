using CoreGraphics;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>A square button showing a check mark when checked; it lifts on focus and Select toggles it.</summary>
public class TvOSCheckBox : TvOSButton
{
    protected TvOSCheckBox(ObjCRuntime.NativeHandle handle) : base(handle) { }

    public const double Side = 56;

    static readonly UIImage? Check = UIImage.GetSystemImage("checkmark", UIImageSymbolConfiguration.Create(30, UIImageSymbolWeight.Bold));

    bool _checked;

    public TvOSCheckBox()
    {
        Layer.CornerRadius = 10;
        HorizontalAlignment = UIControlContentHorizontalAlignment.Center;
        VerticalAlignment = UIControlContentVerticalAlignment.Center;
    }

    public bool Checked
    {
        get => _checked;
        set
        {
            _checked = value;
            SetImage(value ? Check : null, UIControlState.Normal);
            AccessibilityValue = value ? "checked" : "unchecked";
        }
    }

    public override CGSize SizeThatFits(CGSize size) => new(Side, Side);

    public override CGSize IntrinsicContentSize => new(Side, Side);
}

public partial class CheckBoxHandler : TvOSViewHandler<ICheckBox, TvOSCheckBox>
{
    public static readonly IPropertyMapper<ICheckBox, CheckBoxHandler> Mapper =
        new PropertyMapper<ICheckBox, CheckBoxHandler>(ViewMapper)
        {
            [nameof(ICheckBox.IsChecked)] = MapIsChecked,
            [nameof(ICheckBox.Foreground)] = MapForeground,
        };

    public CheckBoxHandler() : base(Mapper)
    {
    }

    protected override TvOSCheckBox CreatePlatformView() => new();

    protected override void ConnectHandler(TvOSCheckBox platformView)
    {
        base.ConnectHandler(platformView);
        platformView.PrimaryActionTriggered += OnToggled;
    }

    protected override void DisconnectHandler(TvOSCheckBox platformView)
    {
        platformView.PrimaryActionTriggered -= OnToggled;
        base.DisconnectHandler(platformView);
    }

    void OnToggled(object? sender, EventArgs e)
    {
        if (VirtualView != null)
            VirtualView.IsChecked = !VirtualView.IsChecked;
    }

    public static void MapIsChecked(CheckBoxHandler handler, ICheckBox checkBox)
    {
        handler.PlatformView.Checked = checkBox.IsChecked;
        UpdateColors(handler, checkBox);
    }

    public static void MapForeground(CheckBoxHandler handler, ICheckBox checkBox) => UpdateColors(handler, checkBox);

    // checked: filled with the app's color (Color, or the system blue) and a white mark; unchecked: the translucent
    // platter of any tvOS button
    static void UpdateColors(CheckBoxHandler handler, ICheckBox checkBox)
    {
        var color = checkBox.Foreground is Graphics.SolidPaint { Color: { } solid } ? solid.ToPlatformColor() : UIColor.SystemBlue;
        handler.PlatformView.CustomBackground = checkBox.IsChecked ? color : null;
    }
}
