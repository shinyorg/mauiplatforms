using System.Collections;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.Drawn;
using Shiny.Maui.Controls.VirtualizedGrid;
using Grid = Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid;

namespace Shiny.Maui.Controls.Drawn;

/// <summary>
/// <see cref="VirtualizedGrid"/> on the drawn backends, drawn by the backend's CollectionView (which virtualizes)
/// with a vertical <see cref="GridItemsLayout"/>. Groups, group headers, cell padding, the load-more
/// button and threshold-driven LoadMoreRequested map onto CollectionView's own features.
/// </summary>
public class VirtualizedGridRenderer : ProxyRenderer<Grid>
{
	protected override Dictionary<string, Action> CreateMapper() => new()
	{
		[nameof(Grid.ItemsSource)] = () => UpdateSource(force: false),
		[nameof(Grid.IsGroupingEnabled)] = () => UpdateSource(force: true),
		[nameof(Grid.ItemTemplate)] = UpdateTemplates,
		[nameof(Grid.ItemTemplateSelector)] = UpdateTemplates,
		[nameof(Grid.GroupHeaderTemplate)] = UpdateTemplates,
		[nameof(Grid.CellPadding)] = UpdateTemplates,
		[nameof(Grid.HeaderTemplate)] = UpdateChrome,
		[nameof(Grid.FooterTemplate)] = UpdateChrome,
		[nameof(Grid.EmptyViewTemplate)] = UpdateChrome,
		[nameof(Grid.ShowLoadMoreButton)] = UpdateChrome,
		[nameof(Grid.LoadMoreButtonTemplate)] = UpdateChrome,
		[nameof(Grid.LoadMoreThreshold)] = UpdateChrome,
		[nameof(Grid.ColumnCount)] = UpdateLayout,
		[nameof(Grid.PortraitColumnCount)] = UpdateLayout,
		[nameof(Grid.LandscapeColumnCount)] = UpdateLayout,
		[nameof(Grid.ItemSpacing)] = UpdateLayout,
	};

	CollectionView? list;
	IEnumerable? shownSource;

	protected override View CreateProxy(Grid view)
	{
		list = new CollectionView { SelectionMode = SelectionMode.Single };
		list.SelectionChanged += OnSelectionChanged;
		list.RemainingItemsThresholdReached += OnRemainingItemsThresholdReached;
		return list;
	}

	protected override void OnDetached()
	{
		if (list is not null)
		{
			list.SelectionChanged -= OnSelectionChanged;
			list.RemainingItemsThresholdReached -= OnRemainingItemsThresholdReached;
		}
		base.OnDetached();
	}

	void UpdateSource(bool force)
	{
		if (list is null)
			return;

		// The control forwards every collection change as an ItemsSource update. CollectionView watches
		// an observable source itself, so only a new source (or grouping) needs handing over.
		if (!force && !VirtualView.IsGroupingEnabled && ReferenceEquals(shownSource, VirtualView.ItemsSource))
			return;

		shownSource = VirtualView.ItemsSource;
		list.IsGrouped = VirtualView.IsGroupingEnabled;
		list.ItemsSource = VirtualView.IsGroupingEnabled ? Groups() : VirtualView.ItemsSource;
	}

	/// <summary>The same grouping rules as VirtualizedGrid.GetGroupedData: IGroupings, or nested enumerables.</summary>
	List<GridGroup> Groups()
	{
		var groups = new List<GridGroup>();
		var loose = new GridGroup(null);
		foreach (var item in CollectionAccess.GetItemsList(VirtualView))
		{
			if (item is IGrouping<object, object> grouping)
				groups.Add(new GridGroup(grouping.Key, grouping));
			else if (item is IEnumerable children and not string)
				groups.Add(new GridGroup(item, children.Cast<object>()));
			else
				loose.Add(item);
		}
		if (loose.Count > 0)
			groups.Add(loose);
		return groups;
	}

	void UpdateTemplates()
	{
		if (list is null)
			return;

		list.ItemTemplate = new PaddedSelector(VirtualView);
		list.GroupHeaderTemplate = new DataTemplate(() =>
		{
			var host = new ContentView();
			host.BindingContextChanged += (_, _) =>
			{
				host.Content = host.BindingContext is GridGroup { Key: { } key }
					? CollectionAccess.CreateGroupHeaderView(VirtualView, key)
					: null;
			};
			return host;
		});
	}

	void UpdateChrome()
	{
		if (list is null)
			return;

		list.Header = VirtualView.HeaderTemplate?.CreateContent();
		list.EmptyView = VirtualView.EmptyViewTemplate?.CreateContent();
		list.Footer = VirtualView.ShowLoadMoreButton
			? CollectionAccess.CreateLoadMoreView(VirtualView)
			: VirtualView.FooterTemplate?.CreateContent();
		list.RemainingItemsThreshold = VirtualView.ShowLoadMoreButton ? -1 : Math.Max(0, VirtualView.LoadMoreThreshold);
	}

	void UpdateLayout()
	{
		if (list is null)
			return;

		list.ItemsLayout = new GridItemsLayout(Math.Max(1, CollectionAccess.GetEffectiveColumnCount(VirtualView)), ItemsLayoutOrientation.Vertical)
		{
			HorizontalItemSpacing = VirtualView.ItemSpacing,
			VerticalItemSpacing = VirtualView.ItemSpacing,
		};
	}

	void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
	{
		if (list is null || e.CurrentSelection.FirstOrDefault() is not { } item)
			return;

		CollectionAccess.RaiseItemSelected(VirtualView, item, CollectionAccess.GetItemsList(VirtualView).IndexOf(item));
		// A tap selects; it doesn't leave the cell highlighted, as on the native grids.
		list.SelectedItem = null;
	}

	void OnRemainingItemsThresholdReached(object? sender, EventArgs e)
	{
		if (VirtualView.IsLoadingMore)
			return;

		VirtualView.IsLoadingMore = true;
		try
		{
			CollectionAccess.RaiseLoadMoreRequested(VirtualView);
		}
		finally
		{
			VirtualView.IsLoadingMore = false;
		}
	}

	sealed class GridGroup : List<object>
	{
		public GridGroup(object? key, IEnumerable<object>? items = null) : base(items ?? [])
			=> Key = key;

		public object? Key { get; }
	}

	/// <summary>
	/// Resolves each item's template the way the control does (selector, template, or a label), wraps the
	/// cell in CellPadding, and reports ItemVisible as a cell is bound.
	/// </summary>
	sealed class PaddedSelector(Grid grid) : DataTemplateSelector
	{
		readonly Dictionary<DataTemplate, DataTemplate> wrapped = new();
		static readonly DataTemplate DefaultTemplate = new(() =>
		{
			var label = new Label();
			label.SetBinding(Label.TextProperty, static (object o) => o);
			return label;
		});

		protected override DataTemplate OnSelectTemplate(object item, BindableObject container)
		{
			var inner = grid.ItemTemplateSelector?.SelectTemplate(item, grid) ?? grid.ItemTemplate ?? DefaultTemplate;
			if (wrapped.TryGetValue(inner, out var template))
				return template;

			template = new DataTemplate(() =>
			{
				var content = inner.CreateContent();
				var host = new ContentView
				{
					Padding = grid.CellPadding,
#pragma warning disable CS0618 // a template may still produce a ViewCell, as the control itself allows
					Content = content as View ?? (content as ViewCell)?.View,
#pragma warning restore CS0618
				};
				host.BindingContextChanged += (_, _) =>
				{
					if (host.BindingContext is { } bound and not GridGroup)
						CollectionAccess.RaiseItemVisible(grid, bound, CollectionAccess.GetItemsList(grid).IndexOf(bound));
				};
				return host;
			});
			wrapped[inner] = template;
			return template;
		}
	}
}
