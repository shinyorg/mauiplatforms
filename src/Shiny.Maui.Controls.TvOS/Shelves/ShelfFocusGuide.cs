using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// A focus guide over one row of a <see cref="ShelfStack"/> that sends the focus to the card last focused there.
/// It's a layout guide, not a view, so it never hides the cards from the focus engine.
/// </summary>
sealed class ShelfFocusGuide
{
    readonly UIFocusGuide guide = new() { Enabled = false };
    readonly NSLayoutConstraint top;
    readonly NSLayoutConstraint height;
    WeakReference<UIView>? target;

    /// <summary>A guide over a band of a scroll view's content (move it with <see cref="Place"/>).</summary>
    public ShelfFocusGuide(UIScrollView scroll)
    {
        scroll.AddLayoutGuide(guide);
        top = guide.TopAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.TopAnchor);
        height = guide.HeightAnchor.ConstraintEqualTo(0);
        NSLayoutConstraint.ActivateConstraints(
        [
            guide.LeadingAnchor.ConstraintEqualTo(scroll.FrameLayoutGuide.LeadingAnchor),
            guide.WidthAnchor.ConstraintEqualTo(scroll.FrameLayoutGuide.WidthAnchor),
            top,
            height,
        ]);
    }

    /// <summary>Covers content from <paramref name="y"/> down <paramref name="bandHeight"/> points.</summary>
    public void Place(nfloat y, nfloat bandHeight)
    {
        if (top.Constant != y)
            top.Constant = y;
        if (height.Constant != bandHeight)
            height.Constant = bandHeight;
    }

    /// <summary>Where the focus goes (null disables the guide).</summary>
    public UIView? Target
    {
        get => target != null && target.TryGetTarget(out var view) ? view : null;
        set
        {
            if (Target == value)
                return;
            target = value == null ? null : new WeakReference<UIView>(value);
            guide.PreferredFocusEnvironments = value == null ? [] : [value];
            guide.Enabled = value != null;
        }
    }

    public void Remove() => guide.OwningView?.RemoveLayoutGuide(guide);
}
