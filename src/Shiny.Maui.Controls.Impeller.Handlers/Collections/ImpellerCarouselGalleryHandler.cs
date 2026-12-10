using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Platform.Impeller.Controls;
using Gallery = Shiny.Maui.Controls.CarouselGallery.CarouselGallery;

namespace Shiny.Maui.Controls.Impeller.Handlers;

/// <summary>
/// <see cref="Gallery"/> on the Impeller backend: a horizontal ScrollView over a row of items. While it scrolls,
/// each item is scaled between UnfocusedItemScale and FocusedItemScale by its distance from the centre,
/// as the native handlers do; once scrolling settles the nearest item becomes CurrentPosition and, with
/// SnapCount of 1 or more, is scrolled to the centre. The row is padded so the first and last items can
/// reach the centre too, never by less than PeekAreaInsets.
/// </summary>
/// <remarks>IsInfinite is not supported here: the row ends at the last item.</remarks>
public class ImpellerCarouselGalleryHandler : ImpellerProxyViewHandler<Gallery>
{
	public static IPropertyMapper<Gallery, ImpellerCarouselGalleryHandler> Mapper =
		new PropertyMapper<Gallery, ImpellerCarouselGalleryHandler>(Microsoft.Maui.Platform.Impeller.Handlers.ImpellerViewHandler.ViewMapper)
		{
			[nameof(Gallery.ItemsSource)] = (h, _) => h.Rebuild(),
			[nameof(Gallery.ItemTemplate)] = (h, _) => h.Rebuild(),
			[nameof(Gallery.ItemTemplateSelector)] = (h, _) => h.Rebuild(),
			[nameof(Gallery.ItemWidth)] = (h, _) => h.Rebuild(),
			[nameof(Gallery.ItemHeight)] = (h, _) => h.Rebuild(),
			[nameof(Gallery.ItemSpacing)] = (h, _) => h.UpdatePadding(),
			[nameof(Gallery.PeekAreaInsets)] = (h, _) => h.UpdatePadding(),
			[nameof(Gallery.FocusedItemScale)] = (h, _) => h.ApplyScales(),
			[nameof(Gallery.UnfocusedItemScale)] = (h, _) => h.ApplyScales(),
			[nameof(Gallery.CurrentPosition)] = (h, _) => h.ScrollToCurrent(animated: true),
		};

	ScrollView? scroll;
	HorizontalStackLayout? row;
	IDispatcherTimer? settle;
	bool updatingPosition;

	public ImpellerCarouselGalleryHandler() : base(Mapper)
	{
	}

	protected override View CreateProxy(Gallery view)
	{
		row = new HorizontalStackLayout { VerticalOptions = LayoutOptions.Center };
		scroll = new ScrollView
		{
			Orientation = ScrollOrientation.Horizontal,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
			Content = row,
		};
		scroll.Scrolled += OnScrolled;
		scroll.SizeChanged += OnSizeChanged;
		scroll.HandlerChanged += OnScrollHandlerChanged;

		settle = view.Dispatcher.CreateTimer();
		settle.Interval = TimeSpan.FromMilliseconds(140);
		settle.IsRepeating = false;
		settle.Tick += (_, _) => OnScrollSettled();
		return scroll;
	}

	protected override void DisconnectHandler(Microsoft.Maui.Platform.Impeller.ImpellerView platformView)
	{
		if (scroll is not null)
		{
			scroll.Scrolled -= OnScrolled;
			scroll.SizeChanged -= OnSizeChanged;
			scroll.HandlerChanged -= OnScrollHandlerChanged;
		}
		settle?.Stop();
		base.DisconnectHandler(platformView);
	}

	// A carousel is swiped, with a mouse too: the backend's scroll views otherwise drag with touch and pen only.
	void OnScrollHandlerChanged(object? sender, EventArgs e)
	{
		if (scroll?.Handler?.PlatformView is ImpellerScrollView node)
			node.AllowsMouseDrag = true;
	}

	void Rebuild()
	{
		if (row is null)
			return;

		row.Clear();
		var items = CollectionAccess.GetItemsList(VirtualView);
		for (var i = 0; i < items.Count; i++)
		{
			var item = items[i];
			var view = CollectionAccess.CreateItemView(VirtualView, item);
			if (VirtualView.ItemWidth > 0)
				view.WidthRequest = VirtualView.ItemWidth;
			if (VirtualView.ItemHeight > 0)
				view.HeightRequest = VirtualView.ItemHeight;
			CollectionAccess.SelectOnTap(VirtualView, view, item, i);
			row.Add(view);
		}

		UpdatePadding();
		ScrollToCurrent(animated: false);
	}

	void OnSizeChanged(object? sender, EventArgs e)
	{
		UpdatePadding();
		ScrollToCurrent(animated: false);
	}

	void UpdatePadding()
	{
		if (row is null || scroll is null)
			return;

		var peek = VirtualView.PeekAreaInsets;
		var centring = scroll.Width > 0 && VirtualView.ItemWidth > 0
			? Math.Max(0, (scroll.Width - VirtualView.ItemWidth) / 2)
			: 0;
		row.Spacing = VirtualView.ItemSpacing;
		// A horizontal carousel peeks sideways only; top and bottom insets would just shrink the items.
		row.Padding = new Thickness(Math.Max(peek.Left, centring), 0, Math.Max(peek.Right, centring), 0);
		ApplyScales();
	}

	void OnScrolled(object? sender, ScrolledEventArgs e)
	{
		ApplyScales();
		settle?.Stop();
		settle?.Start();
	}

	/// <summary>Scales each item by how far its centre is from the viewport's.</summary>
	void ApplyScales()
	{
		if (row is null || scroll is null || scroll.Width <= 0)
			return;

		var middle = scroll.ScrollX + scroll.Width / 2;
		var reach = scroll.Width / 2;
		var views = row.Children.OfType<View>().ToList();
		for (var i = 0; i < views.Count; i++)
		{
			var distance = Math.Min(1, Math.Abs(CentreOf(views, i) - middle) / reach);
			views[i].Scale = VirtualView.FocusedItemScale + (VirtualView.UnfocusedItemScale - VirtualView.FocusedItemScale) * distance;
		}
	}

	void OnScrollSettled()
	{
		if (row is null || scroll is null || row.Children.Count == 0)
			return;

		var middle = scroll.ScrollX + scroll.Width / 2;
		var views = row.Children.OfType<View>().ToList();
		var closest = Enumerable.Range(0, views.Count)
			.MinBy(i => Math.Abs(CentreOf(views, i) - middle));

		if (VirtualView.SnapCount >= 1)
			_ = scroll.ScrollToAsync(CentredOffset(views, closest), 0, true);

		if (closest != VirtualView.CurrentPosition)
		{
			updatingPosition = true;
			try
			{
				CollectionAccess.RaisePositionChanged(VirtualView, closest);
			}
			finally
			{
				updatingPosition = false;
			}
		}
	}

	void ScrollToCurrent(bool animated)
	{
		if (updatingPosition || row is null || scroll is null || scroll.Width <= 0)
			return;

		var views = row.Children.OfType<View>().ToList();
		var position = VirtualView.CurrentPosition;
		if (position < 0 || position >= views.Count)
			return;

		_ = scroll.ScrollToAsync(CentredOffset(views, position), 0, animated);
	}

	/// <summary>
	/// An item's centre along the row. With a fixed ItemWidth it is computed, so it is right before the
	/// row's first layout pass; otherwise it comes from the laid-out item.
	/// </summary>
	double CentreOf(IReadOnlyList<View> views, int index)
	{
		if (VirtualView.ItemWidth > 0 && row is not null)
			return row.Padding.Left + index * (VirtualView.ItemWidth + VirtualView.ItemSpacing) + VirtualView.ItemWidth / 2;

		var view = views[index];
		return view.X + view.Width / 2;
	}

	double CentredOffset(IReadOnlyList<View> views, int index) => Math.Max(0, CentreOf(views, index) - scroll!.Width / 2);
}
