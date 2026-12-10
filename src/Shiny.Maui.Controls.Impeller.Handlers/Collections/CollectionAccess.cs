using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using Shiny.Maui.Controls.CarouselGallery;
using Shiny.Maui.Controls.Collections;
using Shiny.Maui.Controls.VirtualizedGrid;

namespace Shiny.Maui.Controls.Impeller.Handlers;

/// <summary>
/// The members the package's native handlers use on its collection controls. They are internal to
/// Shiny.Maui.Controls, so they are reached here with <see cref="UnsafeAccessorAttribute"/>, which
/// binds at compile time and survives trimming and AOT. Using them rather than copies keeps item
/// automation ids, default templates and event/command raising identical to the other platforms.
/// </summary>
static class CollectionAccess
{
	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CreateItemView")]
	public static extern View CreateItemView(CollectionControlBase control, object item);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "GetItemsList")]
	public static extern IList<object> GetItemsList(CollectionControlBase control);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaiseItemSelected")]
	public static extern void RaiseItemSelected(CollectionControlBase control, object item, int index);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaiseLoadMoreRequested")]
	public static extern void RaiseLoadMoreRequested(CollectionControlBase control);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaiseItemAppearing")]
	public static extern void RaiseItemAppearing(CollectionControlBase control, object item, int index);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "GetEffectiveColumnCount")]
	public static extern int GetEffectiveColumnCount(VirtualizedGrid.VirtualizedGrid grid);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaiseItemVisible")]
	public static extern void RaiseItemVisible(VirtualizedGrid.VirtualizedGrid grid, object item, int index);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CreateGroupHeaderView")]
	public static extern View CreateGroupHeaderView(VirtualizedGrid.VirtualizedGrid grid, object groupKey);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CreateLoadMoreView")]
	public static extern View CreateLoadMoreView(VirtualizedGrid.VirtualizedGrid grid);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RaisePositionChanged")]
	public static extern void RaisePositionChanged(CarouselGallery.CarouselGallery gallery, int position);

	/// <summary>Raises ItemSelected (and its command) when the item view is tapped.</summary>
	public static void SelectOnTap(CollectionControlBase control, View view, object item, int index)
	{
		var tap = new TapGestureRecognizer();
		tap.Tapped += (_, _) => RaiseItemSelected(control, item, index);
		view.GestureRecognizers.Add(tap);
	}
}
