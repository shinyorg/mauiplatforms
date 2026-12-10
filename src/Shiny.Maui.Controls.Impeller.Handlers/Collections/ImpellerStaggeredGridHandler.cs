using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Shiny.Maui.Controls.StaggeredGrid;

namespace Shiny.Maui.Controls.Impeller.Handlers;

/// <summary>
/// <see cref="StaggeredGrid"/> on the Impeller backend: a vertical ScrollView over a waterfall layout that puts
/// each item in the shortest column, the same placement the Windows handler's virtualizing layout uses.
/// Every item is realized (there is no virtualization); a tap raises ItemSelected and scrolling past 80%
/// raises LoadMoreRequested, as on the native platforms.
/// </summary>
public class ImpellerStaggeredGridHandler : ImpellerProxyViewHandler<StaggeredGrid.StaggeredGrid>
{
	public static IPropertyMapper<StaggeredGrid.StaggeredGrid, ImpellerStaggeredGridHandler> Mapper =
		new PropertyMapper<StaggeredGrid.StaggeredGrid, ImpellerStaggeredGridHandler>(Microsoft.Maui.Platform.Impeller.Handlers.ImpellerViewHandler.ViewMapper)
		{
			[nameof(StaggeredGrid.StaggeredGrid.ItemsSource)] = (h, _) => h.Rebuild(),
			[nameof(StaggeredGrid.StaggeredGrid.ItemTemplate)] = (h, _) => h.Rebuild(),
			[nameof(StaggeredGrid.StaggeredGrid.ItemTemplateSelector)] = (h, _) => h.Rebuild(),
			[nameof(StaggeredGrid.StaggeredGrid.EmptyViewTemplate)] = (h, _) => h.Rebuild(),
			[nameof(StaggeredGrid.StaggeredGrid.ColumnCount)] = (h, _) => h.Relayout(),
			[nameof(StaggeredGrid.StaggeredGrid.RowSpacing)] = (h, _) => h.Relayout(),
			[nameof(StaggeredGrid.StaggeredGrid.ColumnSpacing)] = (h, _) => h.Relayout(),
		};

	ScrollView? scroll;
	WaterfallLayout? waterfall;
	double loadMoreRequestedAt = -1;

	public ImpellerStaggeredGridHandler() : base(Mapper)
	{
	}

	protected override View CreateProxy(StaggeredGrid.StaggeredGrid view)
	{
		waterfall = new WaterfallLayout(view);
		scroll = new ScrollView { Orientation = ScrollOrientation.Vertical, Content = waterfall };
		scroll.Scrolled += OnScrolled;
		return scroll;
	}

	protected override void DisconnectHandler(Microsoft.Maui.Platform.Impeller.ImpellerView platformView)
	{
		if (scroll is not null)
			scroll.Scrolled -= OnScrolled;
		base.DisconnectHandler(platformView);
	}

	void Rebuild()
	{
		if (!IsConnected || waterfall is null || scroll is null)
			return;

		waterfall.Clear();
		loadMoreRequestedAt = -1;
		var items = CollectionAccess.GetItemsList(VirtualView);

		var empty = items.Count == 0 ? VirtualView.EmptyViewTemplate?.CreateContent() as View : null;
		if (empty is not null)
		{
			scroll.Content = empty;
			return;
		}

		scroll.Content = waterfall;
		for (var i = 0; i < items.Count; i++)
		{
			var item = items[i];
			var view = CollectionAccess.CreateItemView(VirtualView, item);
			CollectionAccess.SelectOnTap(VirtualView, view, item, i);
			waterfall.Add(view);
			CollectionAccess.RaiseItemAppearing(VirtualView, item, i);
		}
	}

	void Relayout() => (waterfall as IView)?.InvalidateMeasure();

	void OnScrolled(object? sender, ScrolledEventArgs e)
	{
		if (scroll is null)
			return;

		var scrollable = scroll.ContentSize.Height - scroll.Height;
		if (scrollable <= 0 || e.ScrollY < scrollable * 0.8)
			return;

		// Once per content height: the next page grows the content and arms it again.
		if (loadMoreRequestedAt == scroll.ContentSize.Height)
			return;

		loadMoreRequestedAt = scroll.ContentSize.Height;
		CollectionAccess.RaiseLoadMoreRequested(VirtualView);
	}

	/// <summary>Columns of equal width; each child goes to the shortest column so far.</summary>
	sealed class WaterfallLayout(StaggeredGrid.StaggeredGrid grid) : Layout
	{
		protected override ILayoutManager CreateLayoutManager() => new Manager(this, grid);

		sealed class Manager(WaterfallLayout layout, StaggeredGrid.StaggeredGrid grid) : ILayoutManager
		{
			readonly List<Rect> frames = new();

			public Size Measure(double widthConstraint, double heightConstraint)
			{
				frames.Clear();
				var width = double.IsFinite(widthConstraint) ? widthConstraint : 400;
				var columns = Math.Max(1, grid.ColumnCount);
				var columnWidth = Math.Max(0, (width - grid.ColumnSpacing * (columns - 1)) / columns);
				var heights = new double[columns];

				foreach (var child in layout.OfType<IView>())
				{
					var shortest = Array.IndexOf(heights, heights.Min());
					var size = child.Measure(columnWidth, double.PositiveInfinity);
					var y = heights[shortest] > 0 ? heights[shortest] + grid.RowSpacing : 0;
					frames.Add(new Rect(shortest * (columnWidth + grid.ColumnSpacing), y, columnWidth, size.Height));
					heights[shortest] = y + size.Height;
				}

				return new Size(width, heights.Length > 0 ? heights.Max() : 0);
			}

			public Size ArrangeChildren(Rect bounds)
			{
				var children = layout.OfType<IView>().ToList();
				for (var i = 0; i < children.Count && i < frames.Count; i++)
					children[i].Arrange(frames[i].Offset(bounds.X, bounds.Y));
				return bounds.Size;
			}
		}
	}
}
