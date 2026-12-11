using System.Runtime.CompilerServices;
using Shiny.Maui.Controls.Collections;
using CarouselGalleryView = Shiny.Maui.Controls.CarouselGallery.CarouselGallery;
using VirtualizedGridView = Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Shiny's own event raisers on its collection controls. Shiny 3.1.1 declares <c>ItemSelected</c>,
/// <c>LoadMoreRequested</c>, <c>ItemAppearing</c>/<c>ItemDisappearing</c>, <c>ItemVisible</c>/<c>ItemHidden</c> and
/// <c>PositionChanged</c> as plain C# events, raised only from <c>internal</c> methods its platform handlers call
/// (<c>CollectionControlBase.RaiseItemSelected</c> and the rest), and has no public or protected path to them. They are
/// reached here with <see cref="UnsafeAccessorAttribute"/>, which the compiler and the trimmer bind statically: no
/// System.Reflection, trim- and AOT-safe (the same mechanism Shiny.Maui.Controls.Web and the Skia backend use).
/// Each raiser runs the matching command too, so the events and the commands both fire, exactly as on iOS.
/// </summary>
static class ShinyCollectionEvents
{
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaiseItemSelected")]
    public static extern void RaiseItemSelected(CollectionControlBase control, object item, int index);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaiseLoadMoreRequested")]
    public static extern void RaiseLoadMoreRequested(CollectionControlBase control);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaiseItemAppearing")]
    public static extern void RaiseItemAppearing(CollectionControlBase control, object item, int index);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaiseItemDisappearing")]
    public static extern void RaiseItemDisappearing(CollectionControlBase control, object item, int index);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaiseItemVisible")]
    public static extern void RaiseItemVisible(VirtualizedGridView grid, object item, int index);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaiseItemHidden")]
    public static extern void RaiseItemHidden(VirtualizedGridView grid, object item, int index);

    /// <summary>Sets <c>CurrentPosition</c>, then raises <c>PositionChanged</c> and runs <c>PositionChangedCommand</c>.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaisePositionChanged")]
    public static extern void RaisePositionChanged(CarouselGalleryView gallery, int position);
}
