using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// An invisible region that sends the focus somewhere else. The focus engine only moves between views it can see
/// in the direction pressed; put a FocusGuide in the gap (over empty space beside a short row, between a sidebar
/// and content) and a move into it lands on <see cref="Target"/> instead. Point it at a CollectionView, a
/// <see cref="ShelfStack"/> or the guide and it lands on the item last focused there. Keep it off focusable views:
/// the focus engine treats a view laid over them as covering them, and they can no longer take the focus.
/// </summary>
public class FocusGuide : View
{
    public static readonly BindableProperty TargetProperty = BindableProperty.Create(nameof(Target), typeof(VisualElement), typeof(FocusGuide));

    public VisualElement? Target
    {
        get => (VisualElement?)GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

}

public class FocusGuideView : UIView
{
    readonly UIFocusGuide guide = new();
    WeakReference<UIView>? target;

    public FocusGuideView()
    {
        BackgroundColor = UIColor.Clear;
        AddLayoutGuide(guide);
        guide.LeadingAnchor.ConstraintEqualTo(LeadingAnchor).Active = true;
        guide.TrailingAnchor.ConstraintEqualTo(TrailingAnchor).Active = true;
        guide.TopAnchor.ConstraintEqualTo(TopAnchor).Active = true;
        guide.BottomAnchor.ConstraintEqualTo(BottomAnchor).Active = true;
        guide.Enabled = false;
    }

    public UIView? Target
    {
        get => target != null && target.TryGetTarget(out var view) ? view : null;
        set
        {
            target = value == null ? null : new WeakReference<UIView>(value);
            guide.PreferredFocusEnvironments = value == null ? [] : [value];
            guide.Enabled = value != null;
        }
    }
}

public class FocusGuideHandler() : TvOSViewHandler<FocusGuide, FocusGuideView>(Mapper)
{
    public static readonly IPropertyMapper<FocusGuide, FocusGuideHandler> Mapper = new PropertyMapper<FocusGuide, FocusGuideHandler>(ViewMapper)
    {
        [nameof(FocusGuide.Target)] = (h, v) => h.UpdateTarget(),
        // the focus engine skips guides in views that don't take interaction (an InputTransparent guide did nothing);
        // the view is clear and never focused, so it always takes it
        [nameof(IView.InputTransparent)] = (h, v) => h.PlatformView.UserInteractionEnabled = true,
    };

    VisualElement? watched;

    protected override FocusGuideView CreatePlatformView() => new();

    protected override void DisconnectHandler(FocusGuideView platformView)
    {
        Watch(null);
        platformView.Target = null;
        base.DisconnectHandler(platformView);
    }

    void UpdateTarget()
    {
        Watch(VirtualView.Target);
        PlatformView.Target = VirtualView.Target?.Handler?.PlatformView as UIView;
    }

    // the target may get its handler after the guide does
    void Watch(VisualElement? element)
    {
        if (watched != null)
            watched.HandlerChanged -= OnTargetHandlerChanged;
        watched = element;
        if (watched != null)
            watched.HandlerChanged += OnTargetHandlerChanged;
    }

    void OnTargetHandlerChanged(object? sender, EventArgs e) => UpdateTarget();
}

static partial class TvControlsRegistration
{
    static partial void AddFocusHandlers(IMauiHandlersCollection handlers) =>
        handlers.AddHandler<FocusGuide>(static _ => new FocusGuideHandler());
}
