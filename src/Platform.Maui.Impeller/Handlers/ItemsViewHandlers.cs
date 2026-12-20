using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Measure;

namespace Microsoft.Maui.Platform.Impeller.Handlers;

/// <summary>A scrolling viewport whose extent is computed by its owner rather than from its children (a virtualized list).</summary>
public class ImpellerItemsView : ImpellerScrollView
{
	Size _extent;

	/// <summary>The full size of the content, realized or not.</summary>
	public Size Extent
	{
		get => _extent;
		set
		{
			if (_extent == value)
				return;
			_extent = value;
			Clamp();
			Invalidate();
		}
	}

	public override Size ContentSize => _extent;

	/// <summary>Sets the extent and moves the offset by a distance in one step, so the old offset is never clamped to the new extent.</summary>
	internal void SetExtent(Size extent, double dx, double dy)
	{
		if (_extent == extent && dx == 0 && dy == 0)
			return;
		_extent = extent;
		ShiftContent(dx, dy);
		Invalidate();
	}

	/// <summary>Called on a drag release; a carousel snaps to a page here.</summary>
	public Func<Vector2, bool>? DragReleased { get; set; }

	protected override bool OnDragReleased(Vector2 velocity) => DragReleased?.Invoke(velocity) ?? false;

	/// <summary>The list's size for assistive technology, counted from its items source (set by the handler).</summary>
	public Func<ImpellerSemanticCollection?>? CollectionInfo { get; set; }

	/// <summary>Brings the item at a data index into view (set by the handler).</summary>
	public Func<int, bool>? ScrollToIndex { get; set; }

	protected internal override ImpellerSemanticCollection? SemanticCollection => CollectionInfo?.Invoke();

	protected internal override bool SemanticScrollToIndex(int index) => ScrollToIndex?.Invoke(index) ?? false;
}

/// <summary>Wraps one realized item: draws the selection and hover highlight and turns a tap into a selection.</summary>
public class ImpellerItemContainer : ImpellerView
{
	bool _isSelected;

	public ImpellerItemContainer()
	{
		HandlesInput = true;
	}

	public event EventHandler? Tapped;

	public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

	/// <summary>Draw the default highlight (when the item's template has no Selected visual state of its own).</summary>
	public bool DrawsHighlight { get; set; }

	public bool IsSelectable
	{
		get => _isSelectable;
		set
		{
			_isSelectable = value;
			// A selectable item takes keyboard focus (arrow keys move among the items, Space / Enter select).
			IsFocusable = value && ItemIndex >= 0;
			Semantics.Tap = IsFocusable ? Select : null;
		}
	}

	bool _isSelectable;
	int _itemIndex = -1;
	int _row = -1;
	int _column = -1;

	/// <summary>The item's index among all the items (-1 for a header, footer or group header); set by the engine.</summary>
	public int ItemIndex
	{
		get => _itemIndex;
		set
		{
			_itemIndex = value;
			Semantics.Role = value < 0 ? ImpellerSemanticRole.None : (Parent as ImpellerItemsView)?.Semantics.Role == ImpellerSemanticRole.Grid ? ImpellerSemanticRole.Cell : ImpellerSemanticRole.ListItem;
		}
	}

	/// <summary>Row and column of the item in a grid layout (-1 in a linear one).</summary>
	public void SetCell(int row, int column)
	{
		_row = row;
		_column = column;
	}

	bool Select()
	{
		Tapped?.Invoke(this, EventArgs.Empty);
		return true;
	}

	protected internal override bool SemanticMergesDescendants => _itemIndex >= 0;

	protected internal override bool? SemanticSelected => _itemIndex >= 0 && IsSelectable ? _isSelected : null;

	protected internal override ImpellerSemanticCollectionItem? SemanticCollectionItem
		=> _itemIndex >= 0 && (Parent as ImpellerItemsView)?.SemanticCollection is { } collection
			? new ImpellerSemanticCollectionItem(_itemIndex, collection.ItemCount, _row, _column)
			: null;

	protected internal override double FocusRingRadius => 2;

	protected override void DrawBackground(ImpellerCanvas canvas)
	{
		base.DrawBackground(canvas);
		if (!DrawsHighlight || !IsSelectable)
			return;
		var theme = ImpellerTheme.Current;
		var paint = new RenderPaint { IsAntialias = true };
		if (_isSelected)
		{
			paint.Color = theme.PrimaryContainer;
			canvas.DrawRect(Bounds.ToRenderRect(), paint);
		}
		// The state layer of a selectable item under the pointer or the press (as a native list row highlights).
		var state = ImpellerControlChrome.StateLayer(this);
		if (state > 0)
		{
			paint.Color = theme.OnSurface.WithOpacity(state);
			canvas.DrawRect(Bounds.ToRenderRect(), paint);
		}
	}

	// Only a selectable item with the default highlight shows hover and press.
	protected internal override bool DrawsPointerState => DrawsHighlight && IsSelectable;

	protected override void OnPointerPressed(ImpellerPointerEventArgs e)
	{
		if (IsSelectable && e.Buttons != ImpellerPointerButtons.Secondary)
			e.Handled = true;
	}

	protected override void OnPointerReleased(ImpellerPointerEventArgs e)
	{
		if (e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= Width && e.Position.Y <= Height)
			Tapped?.Invoke(this, EventArgs.Empty);
	}
}

/// <summary>
/// CollectionView (and the base of CarouselView): a virtualized, recycling items host. Linear and grid layouts in
/// either orientation, grouping with group headers and footers, a header and footer, the empty view, single and
/// multiple selection (with the Selected visual state), RemainingItemsThreshold, ScrollTo and Scrolled.
/// </summary>
public class ItemsViewHandler<TItemsView> : ImpellerViewHandler<TItemsView, ImpellerItemsView>
	where TItemsView : ItemsView
{
	public static IPropertyMapper<TItemsView, ItemsViewHandler<TItemsView>> ItemsMapper =
		new PropertyMapper<TItemsView, ItemsViewHandler<TItemsView>>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(ItemsView.ItemsSource)] = (h, _) => h.Engine.Reset(),
			[nameof(ItemsView.ItemTemplate)] = (h, _) => h.Engine.Reset(recycle: false),
			[nameof(ItemsView.EmptyView)] = (h, _) => h.Engine.Reset(),
			[nameof(ItemsView.EmptyViewTemplate)] = (h, _) => h.Engine.Reset(),
			[nameof(StructuredItemsView.Header)] = (h, _) => h.Engine.Reset(),
			[nameof(StructuredItemsView.HeaderTemplate)] = (h, _) => h.Engine.Reset(),
			[nameof(StructuredItemsView.Footer)] = (h, _) => h.Engine.Reset(),
			[nameof(StructuredItemsView.FooterTemplate)] = (h, _) => h.Engine.Reset(),
			[nameof(StructuredItemsView.ItemsLayout)] = (h, _) => h.Engine.UpdateLayoutSettings(),
			[nameof(StructuredItemsView.ItemSizingStrategy)] = (h, _) => h.Engine.Reset(),
			[nameof(GroupableItemsView.IsGrouped)] = (h, _) => h.Engine.Reset(),
			[nameof(GroupableItemsView.GroupHeaderTemplate)] = (h, _) => h.Engine.Reset(recycle: false),
			[nameof(GroupableItemsView.GroupFooterTemplate)] = (h, _) => h.Engine.Reset(recycle: false),
			[nameof(SelectableItemsView.SelectionMode)] = (h, _) => h.Engine.UpdateSelection(),
			[nameof(SelectableItemsView.SelectedItem)] = (h, _) => h.Engine.UpdateSelection(),
			[nameof(SelectableItemsView.SelectedItems)] = (h, _) => h.Engine.WatchSelectedItems(),
			[nameof(ItemsView.HorizontalScrollBarVisibility)] = MapScrollBars,
			[nameof(ItemsView.VerticalScrollBarVisibility)] = MapScrollBars,
		};

	public ItemsViewHandler() : base(ItemsMapper)
	{
	}

	protected ItemsViewHandler(IPropertyMapper mapper) : base(mapper)
	{
	}

	ItemsEngine? _engine;

	internal ItemsEngine Engine => _engine ??= CreateEngine();

	private protected virtual ItemsEngine CreateEngine() => new(this);

	protected override ImpellerItemsView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerItemsView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Scrolled += OnScrolled;
		VirtualView.ScrollToRequested += OnScrollToRequested;
		Engine.Attach();
	}

	protected override void DisconnectHandler(ImpellerItemsView platformView)
	{
		platformView.Scrolled -= OnScrolled;
		VirtualView.ScrollToRequested -= OnScrollToRequested;
		Engine.Detach();
		base.DisconnectHandler(platformView);
	}

	void OnScrolled(object? sender, Point offset) => Engine.OnScrolled(offset);

	void OnScrollToRequested(object? sender, ScrollToRequestEventArgs e) => Engine.ScrollTo(e);

	public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
	{
		IView view = VirtualView;
		var (wc, hc) = ImpellerViewHandler.ConstrainToView(view, widthConstraint, heightConstraint);
		var desired = Engine.Measure(wc, hc);
		return new Size(
			HandlerSize.Resolve(widthConstraint, view.Width, desired.Width, view.MinimumWidth, view.MaximumWidth),
			HandlerSize.Resolve(heightConstraint, view.Height, desired.Height, view.MinimumHeight, view.MaximumHeight));
	}

	public override void PlatformArrange(Rect frame)
	{
		base.PlatformArrange(frame);
		Engine.Arrange(frame.Size);
	}

	static void MapScrollBars(ItemsViewHandler<TItemsView> handler, TItemsView view)
	{
		handler.PlatformView.HorizontalScrollBarVisibility = view.HorizontalScrollBarVisibility;
		handler.PlatformView.VerticalScrollBarVisibility = view.VerticalScrollBarVisibility;
	}

	internal new IMauiContext? MauiContext => base.MauiContext;
}

public class CollectionViewHandler : ItemsViewHandler<ReorderableItemsView>
{
}

/// <summary>The rows of an items view (header, group headers and footers, lines of items, footer), virtualized.</summary>
internal class ItemsEngine
{
	protected enum RowKind
	{
		Header,
		Footer,
		GroupHeader,
		GroupFooter,
		Items,
		Empty,
	}

	protected sealed class Row
	{
		public RowKind Kind;
		/// <summary>The items on this line (one for a linear layout, up to the span for a grid).</summary>
		public List<object?> Items = new();
		public object? Group;
		public int FirstItemIndex;
		public double Offset;
		public double Size = double.NaN;
		/// <summary>The size it had before a reset or a resize, used until it is measured again.</summary>
		public double Estimate = double.NaN;

		public double KnownSize => double.IsNaN(Size) ? Estimate : Size;
	}

	protected sealed class Realized
	{
		public required IView View;
		public required ImpellerView Node;
		public required ImpellerItemContainer Container;
		public required DataTemplate? Template;
		public object? Item;
		public bool IsItem;
	}

	readonly object _handlerObject;
	protected readonly List<Row> Rows = new();
	readonly Dictionary<(int Row, int Cell), Realized> _realized = new();
	readonly Dictionary<DataTemplate, Stack<Realized>> _pool = new();
	readonly List<INotifyCollectionChanged> _watchedCollections = new();
	INotifyCollectionChanged? _watchedSelection;
	INotifyPropertyChanged? _watchedLayout;
	readonly List<object?> _flatItems = new();
	Size _viewport;
	double _cross;
	double _estimate = 44;
	bool _arranging;
	// The scroll position moved while the rows were being laid out: reported once they are.
	bool _scrollMoved;
	// The viewport of the last arrange (nothing before it): the one the row sizes are for.
	Size? _arrangedSize;
	Point _lastOffset;
	int _lastRemainingTrigger = -1;

	public ItemsEngine(object handler)
	{
		_handlerObject = handler;
	}

	protected ItemsView Owner => ((IElementHandler)_handlerObject).VirtualView as ItemsView ?? throw new InvalidOperationException("No items view.");
	ImpellerItemsView? _node;

	/// <summary>The node, kept from Attach: MAUI clears the handler's PlatformView before DisconnectHandler runs.</summary>
	protected ImpellerItemsView Node => _node ??= (ImpellerItemsView)((IElementHandler)_handlerObject).PlatformView!;
	protected IMauiContext? Context => ((IElementHandler)_handlerObject).MauiContext;

	// ── Layout settings ─────────────────────────────────────────────────────

	protected virtual IItemsLayout? ItemsLayout => (Owner as StructuredItemsView)?.ItemsLayout;

	protected bool Horizontal => ItemsLayout is ItemsLayout { Orientation: ItemsLayoutOrientation.Horizontal };

	protected int Span => ItemsLayout is GridItemsLayout grid ? Math.Max(1, grid.Span) : 1;

	protected double ItemSpacing => ItemsLayout switch
	{
		LinearItemsLayout linear => linear.ItemSpacing,
		GridItemsLayout grid => Horizontal ? grid.HorizontalItemSpacing : grid.VerticalItemSpacing,
		_ => 0,
	};

	double SpanSpacing => ItemsLayout is GridItemsLayout grid ? (Horizontal ? grid.VerticalItemSpacing : grid.HorizontalItemSpacing) : 0;

	public void UpdateLayoutSettings()
	{
		if (_watchedLayout is not null)
			_watchedLayout.PropertyChanged -= OnLayoutPropertyChanged;
		_watchedLayout = ItemsLayout as INotifyPropertyChanged;
		if (_watchedLayout is not null)
			_watchedLayout.PropertyChanged += OnLayoutPropertyChanged;
		Node.Orientation = Horizontal ? ScrollOrientation.Horizontal : ScrollOrientation.Vertical;
		Node.Semantics.Role = Span > 1 ? ImpellerSemanticRole.Grid : ImpellerSemanticRole.List;
		Node.CollectionInfo = () => CollectionInfo();
		Node.ScrollToIndex = ScrollToIndexForAccessibility;
		Reset();
	}

	/// <summary>The data's size: rows and columns of a grid (span across), the item count of a list, and the selection mode.</summary>
	ImpellerSemanticCollection CollectionInfo()
	{
		var count = _flatItems.Count;
		var span = Span;
		var lines = (count + span - 1) / span;
		var mode = Owner switch
		{
			SelectableItemsView { SelectionMode: SelectionMode.Single } => ImpellerSemanticSelectionMode.Single,
			SelectableItemsView { SelectionMode: SelectionMode.Multiple } => ImpellerSemanticSelectionMode.Multiple,
			_ => ImpellerSemanticSelectionMode.None,
		};
		var grouped = Owner is GroupableItemsView { IsGrouped: true };
		return Horizontal
			? new ImpellerSemanticCollection(count, span > 1 ? span : 1, span > 1 ? lines : count, mode) { IsHierarchical = grouped }
			: new ImpellerSemanticCollection(count, span > 1 ? lines : count, span, mode) { IsHierarchical = grouped };
	}

	bool ScrollToIndexForAccessibility(int index)
	{
		if (_resetPending)
			Rebuild();
		if (index < 0 || index >= _flatItems.Count)
			return false;
		ScrollToItemIndex(index, ScrollToPosition.MakeVisible, false);
		return true;
	}

	void OnLayoutPropertyChanged(object? sender, PropertyChangedEventArgs e) => Reset();

	// ── Attach / reset ──────────────────────────────────────────────────────

	public void Attach()
	{
		_node = (ImpellerItemsView)((IElementHandler)_handlerObject).PlatformView!;
		UpdateLayoutSettings();
		WatchSelectedItems();
	}

	public void Detach()
	{
		UnwatchCollections();
		if (_watchedSelection is not null)
			_watchedSelection.CollectionChanged -= OnSelectedItemsChanged;
		if (_watchedLayout is not null)
			_watchedLayout.PropertyChanged -= OnLayoutPropertyChanged;
		ReleaseAll(recycle: false);
	}

	void UnwatchCollections()
	{
		foreach (var collection in _watchedCollections)
			collection.CollectionChanged -= OnCollectionChanged;
		_watchedCollections.Clear();
	}

	void Watch(object? source)
	{
		if (source is INotifyCollectionChanged observable)
		{
			observable.CollectionChanged += OnCollectionChanged;
			_watchedCollections.Add(observable);
		}
	}

	void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Reset();

	bool _resetPending;

	/// <summary>Rebuilds the rows from the items source. Realized views are kept for items that are still there.</summary>
	public void Reset(bool recycle = true)
	{
		if (Node is null)
			return;
		if (!recycle)
			ReleaseAll(recycle: false);
		_resetPending = true;
		Node.InvalidateLayout();
		((IView)Owner).InvalidateMeasure();
	}

	void Rebuild()
	{
		_resetPending = false;
		UnwatchCollections();
		var oldRows = Rows.ToList();
		Rows.Clear();
		_flatItems.Clear();

		var view = Owner;
		var structured = view as StructuredItemsView;
		var groupable = view as GroupableItemsView;
		var source = view.ItemsSource;
		Watch(source);

		if (structured?.Header is not null)
			Rows.Add(new Row { Kind = RowKind.Header, Items = { structured.Header } });

		var span = Span;
		void AddItems(IEnumerable items, object? group)
		{
			Row? line = null;
			foreach (var item in items)
			{
				if (line is null || line.Items.Count >= span)
				{
					line = new Row { Kind = RowKind.Items, Group = group, FirstItemIndex = _flatItems.Count };
					Rows.Add(line);
				}
				line.Items.Add(item);
				_flatItems.Add(item);
			}
		}

		if (source is not null)
		{
			if (groupable is { IsGrouped: true })
			{
				foreach (var group in source)
				{
					Rows.Add(new Row { Kind = RowKind.GroupHeader, Group = group, Items = { group } });
					Watch(group);
					if (group is IEnumerable children)
						AddItems(children, group);
					if (groupable.GroupFooterTemplate is not null)
						Rows.Add(new Row { Kind = RowKind.GroupFooter, Group = group, Items = { group } });
				}
				// A group header without a template has nothing to show.
				if (groupable.GroupHeaderTemplate is null)
					Rows.RemoveAll(r => r.Kind == RowKind.GroupHeader);
			}
			else
			{
				AddItems(source, null);
			}
		}

		if (_flatItems.Count == 0 && (view.EmptyView is not null || view.EmptyViewTemplate is not null))
			Rows.Add(new Row { Kind = RowKind.Empty, Items = { view.EmptyView } });

		if (structured?.Footer is not null)
			Rows.Add(new Row { Kind = RowKind.Footer, Items = { structured.Footer } });

		_lastRemainingTrigger = -1;
		var arranging = _arranging;
		_arranging = true;
		try
		{
			var moved = CarryOver(oldRows);
			LayOutOffsets(0);
			ApplyExtent(moved is { } m ? Rows[m.To].Offset - m.OldOffset : 0);
		}
		finally
		{
			_arranging = arranging;
		}
		if (!arranging)
			ReportScroll();
	}

	/// <summary>
	/// Carries the old rows over to the new ones: the views of items that are still there stay as they are (no
	/// rebinding, and focus and hover stay), an item replaced in place is rebound in the view it had, and rows keep
	/// their size as an estimate until they are measured again. Returns the row that holds the scroll position and the
	/// offset it had, or null when the offset itself stays.
	/// </summary>
	(int To, double OldOffset)? CarryOver(List<Row> oldRows)
	{
		var sameCount = oldRows.Count == Rows.Count;
		Dictionary<(RowKind, object), int>? index = null;
		static object? KeyOf(Row row) => row.Items.Count > 0 ? row.Items[0] : null;

		// Where an old row is now: most often the same index, else wherever its first item went.
		int Find(int old)
		{
			var row = oldRows[old];
			var key = KeyOf(row);
			if (old < Rows.Count && Rows[old].Kind == row.Kind && Equals(KeyOf(Rows[old]), key))
				return old;
			if (key is null)
				return -1;
			if (index is null)
			{
				index = new();
				for (var i = 0; i < Rows.Count; i++)
				{
					if (KeyOf(Rows[i]) is { } k)
						index.TryAdd((Rows[i].Kind, k), i);
				}
			}
			return index.GetValueOrDefault((row.Kind, key), -1);
		}

		var movedTo = new int[oldRows.Count];
		var taken = new HashSet<int>();
		for (var i = 0; i < oldRows.Count; i++)
		{
			var to = Find(i);
			movedTo[i] = to >= 0 && taken.Add(to) ? to : -1;
		}
		var replacedBy = new int[oldRows.Count];
		for (var i = 0; i < oldRows.Count; i++)
		{
			var inPlace = movedTo[i] < 0 && sameCount && Rows[i].Kind == oldRows[i].Kind && !taken.Contains(i);
			replacedBy[i] = inPlace ? i : movedTo[i];
			if (replacedBy[i] >= 0)
				Rows[replacedBy[i]].Estimate = oldRows[i].KnownSize;
		}

		// The realized views go with their rows; what's left over is recycled.
		var realized = _realized.ToList();
		_realized.Clear();
		var leftOver = new List<Realized>();
		foreach (var ((oldRow, cell), view) in realized)
		{
			var to = oldRow < replacedBy.Length ? replacedBy[oldRow] : -1;
			var keeps = to >= 0 && cell < Rows[to].Items.Count && CanShow(view, Rows[to], Rows[to].Items[cell]);
			if (keeps && _realized.TryAdd((to, cell), view))
			{
				if (!ReferenceEquals(view.Item, Rows[to].Items[cell]))
					Bind(view, Rows[to], Rows[to].Items[cell]);
				SetPosition(view, to, cell);
			}
			else
			{
				leftOver.Add(view);
			}
		}
		foreach (var view in leftOver)
			Recycle(view, recycle: true);

		return Anchor(oldRows, movedTo);
	}

	/// <summary>Whether a realized view can show an item: the same template, or without one the same item.</summary>
	bool CanShow(Realized realized, Row row, object? data)
		=> ReferenceEquals(realized.Template, TemplateFor(row, data)) && (realized.Template is not null || Equals(realized.Item, data));

	/// <summary>Whether the rows in view stay in place when the ones before them change (a carousel keeps its page instead).</summary>
	protected virtual bool KeepsRowsInView => Owner.ItemsUpdatingScrollMode == ItemsUpdatingScrollMode.KeepItemsInView;

	/// <summary>
	/// The row in view that the scroll position stays with after a change. At the very start there is none, so new
	/// items at the top show. A row that went elsewhere on its own (moved to the top) isn't followed: the one that
	/// moved as most of the rows in view did is.
	/// </summary>
	(int To, double OldOffset)? Anchor(List<Row> oldRows, int[] movedTo)
	{
		var start = ScrollPosition;
		if (!KeepsRowsInView || _arrangedSize is null || start <= 0.5)
			return null;
		var inView = Enumerable.Range(0, oldRows.Count)
			.Where(i => movedTo[i] >= 0 && oldRows[i].Offset + SizeOfRow(oldRows[i]) > start && oldRows[i].Offset < start + MainLength)
			.ToList();
		if (inView.Count == 0)
			return null;
		var shift = inView.GroupBy(i => movedTo[i] - i).MaxBy(g => g.Count())!.Key;
		var anchor = inView.First(i => movedTo[i] - i == shift);
		return (movedTo[anchor], oldRows[anchor].Offset);
	}


	// ── Measuring and arranging ─────────────────────────────────────────────

	double Gap(int rowIndex) => rowIndex > 0 && Rows[rowIndex].Kind == RowKind.Items && Rows[rowIndex - 1].Kind == RowKind.Items ? ItemSpacing : 0;

	/// <summary>Space before the first row and after the last (a carousel's peek insets).</summary>
	protected virtual (double Leading, double Trailing) Insets => (0, 0);

	double ScrollPosition => Horizontal ? Node.ScrollOffset.X : Node.ScrollOffset.Y;

	void UpdateOffsets(int from)
	{
		LayOutOffsets(from);
		ApplyExtent(0);
	}

	void LayOutOffsets(int from)
	{
		var offset = from == 0 ? Insets.Leading : Rows[from - 1].Offset + SizeOf(from - 1);
		for (var i = from; i < Rows.Count; i++)
		{
			offset += Gap(i);
			Rows[i].Offset = offset;
			offset += SizeOf(i);
		}
	}

	/// <summary>Gives the node the rows' extent, the scroll position moving by <paramref name="shift"/> with the row it holds on to.</summary>
	void ApplyExtent(double shift)
	{
		var extent = Rows.Count == 0 ? Insets.Leading + Insets.Trailing : TotalExtent;
		Node.SetExtent(
			Horizontal ? new Size(extent, _viewport.Height) : new Size(_viewport.Width, extent),
			Horizontal ? shift : 0,
			Horizontal ? 0 : shift);
	}

	double SizeOf(int row) => double.IsNaN(Rows[row].Size) && Rows[row].Kind == RowKind.Empty ? MainSize(_viewport) : SizeOfRow(Rows[row]);

	double MainSize(Size size) => Horizontal ? size.Height : size.Width;

	double TotalExtent => Rows.Count == 0 ? 0 : Rows[^1].Offset + SizeOf(Rows.Count - 1) + Insets.Trailing;

	/// <summary>The desired size: the constraint along the cross axis; the content's extent (capped) along the scrolling axis.</summary>
	public Size Measure(double width, double height)
	{
		if (_resetPending || Rows.Count == 0)
			Rebuild();
		var cross = Horizontal ? height : width;
		if (!double.IsFinite(cross))
			cross = Horizontal ? 200 : 400;
		var available = Horizontal ? width : height;
		// A measure is only a question: once arranged, the rows on screen keep the size they were laid out for.
		if (_arrangedSize is null || !double.IsFinite(available))
		{
			if (_cross != cross)
				ForgetSizes(all: true);
			_viewport = Horizontal ? new Size(Math.Max(_viewport.Width, 1), cross) : new Size(cross, Math.Max(_viewport.Height, 1));
			_cross = cross;
		}
		if (double.IsFinite(available))
			return Horizontal ? new Size(width, CrossExtent(height)) : new Size(width, height);

		// Unbounded along the scrolling axis (a CollectionView in a StackLayout): measure everything.
		for (var i = 0; i < Rows.Count; i++)
			MeasureRow(i, keepRealized: false);
		UpdateOffsets(0);
		return Horizontal ? new Size(TotalExtent, CrossExtent(height)) : new Size(cross, TotalExtent);
	}

	double CrossExtent(double constraint) => double.IsFinite(constraint) ? constraint : 200;

	public void Arrange(Size size)
	{
		if (_resetPending)
			Rebuild();
		var cross = Horizontal ? size.Height : size.Width;
		if (_arrangedSize != size || _cross != cross)
			ForgetSizes(all: _cross != cross);
		_arrangedSize = size;
		_viewport = size;
		_cross = cross;
		RealizeVisible();
	}

	/// <summary>
	/// The viewport changed: rows are measured again, with the size they had as the estimate until then. Only a change
	/// across the scrolling axis (<paramref name="all"/>) changes every row; one along it just those sized by the viewport.
	/// </summary>
	void ForgetSizes(bool all)
	{
		foreach (var row in Rows.Where(r => all || r.Kind == RowKind.Empty || !double.IsNaN(ItemMainSize(r))))
		{
			row.Estimate = row.KnownSize;
			row.Size = double.NaN;
		}
		if (all)
			_measuredFirst = 0;
	}

	public void OnScrolled(Point offset)
	{
		// Moved by the layout itself: reported when it's done, with the rows in place.
		_scrollMoved = true;
		if (_arranging)
			return;
		RealizeVisible();
		ReportScroll();
	}

	void ReportScroll()
	{
		if (!_scrollMoved)
			return;
		_scrollMoved = false;
		var offset = Node.ReportedOffset;
		var view = Owner;
		var (first, center, last) = VisibleItems();
		view.SendScrolled(new ItemsViewScrolledEventArgs
		{
			HorizontalOffset = offset.X,
			VerticalOffset = offset.Y,
			HorizontalDelta = offset.X - _lastOffset.X,
			VerticalDelta = offset.Y - _lastOffset.Y,
			FirstVisibleItemIndex = first,
			CenterItemIndex = center,
			LastVisibleItemIndex = last,
		});
		_lastOffset = offset;
		CheckRemainingItems(last);
		OnScrolledCore(offset);
	}

	protected virtual void OnScrolledCore(Point offset)
	{
	}

	void CheckRemainingItems(int last)
	{
		var threshold = Owner.RemainingItemsThreshold;
		if (threshold < 0 || _flatItems.Count == 0 || last < 0)
			return;
		if (last >= _flatItems.Count - 1 - threshold && _lastRemainingTrigger != _flatItems.Count)
		{
			_lastRemainingTrigger = _flatItems.Count;
			Owner.SendRemainingItemsThresholdReached();
		}
	}

	(int First, int Center, int Last) VisibleItems()
	{
		var start = Horizontal ? Node.ScrollOffset.X : Node.ScrollOffset.Y;
		var end = start + MainLength;
		var center = (start + end) / 2;
		int first = -1, last = -1, middle = -1;
		foreach (var row in Rows.Where(r => r.Kind == RowKind.Items && r.Offset + SizeOfRow(r) > start && r.Offset < end))
		{
			if (first < 0)
				first = row.FirstItemIndex;
			last = row.FirstItemIndex + row.Items.Count - 1;
			if (middle < 0 && row.Offset + SizeOfRow(row) >= center)
				middle = row.FirstItemIndex;
		}
		return (first, middle < 0 ? first : middle, last);
	}

	double SizeOfRow(Row row) => double.IsNaN(row.KnownSize) ? _estimate : row.KnownSize;

	protected double MainLength => Horizontal ? _viewport.Width : _viewport.Height;

	protected virtual double Buffer => MainLength * 0.5;

	protected void RealizeVisible()
	{
		if (_arranging)
			return;
		_arranging = true;
		try
		{
			if (Rows.Count == 0)
			{
				ReleaseAll(recycle: true);
				UpdateOffsets(0);
				return;
			}
			LayOutOffsets(0);
			ApplyExtent(0);
			var visible = MeasureVisible();

			foreach (var key in _realized.Keys.Where(k => !visible.Contains(k.Row)).ToList())
				Release(key, recycle: true);

			foreach (var row in visible)
				ArrangeRow(row);
		}
		finally
		{
			_arranging = false;
		}
		ReportScroll();
	}

	/// <summary>
	/// Measures the rows in view and the buffer around them, and returns them. A row before the viewport that turns out
	/// another size than estimated moves the scroll position with it, so the rows in view stay where they are.
	/// </summary>
	HashSet<int> MeasureVisible()
	{
		var visible = new HashSet<int>();
		// Once more when the offset moved (clamped at the end of a shorter list): other rows may be in view then.
		for (var pass = 0; pass < 4; pass++)
		{
			visible.Clear();
			var position = ScrollPosition;
			var anchor = FirstRowAt(Math.Max(0, position));
			var anchorOffset = Rows[anchor].Offset;
			var measured = false;
			var first = FirstRowAt(Math.Max(0, position - Buffer));
			double Shift() => KeepsRowsInView ? Rows[anchor].Offset - anchorOffset : 0;
			for (var i = first; i < Rows.Count && Rows[i].Offset <= position + Shift() + MainLength + Buffer; i++)
			{
				if (double.IsNaN(Rows[i].Size))
				{
					var before = SizeOf(i);
					MeasureRow(i, keepRealized: true);
					measured = true;
					if (SizeOf(i) != before)
						LayOutOffsets(i);
				}
				visible.Add(i);
			}
			if (measured)
			{
				LayOutOffsets(0);
				ApplyExtent(Shift());
			}
			if (!measured || Math.Abs(ScrollPosition - position) < 0.01)
				break;
		}
		return visible;
	}

	int FirstRowAt(double offset)
	{
		int lo = 0, hi = Rows.Count - 1, result = 0;
		while (lo <= hi)
		{
			var mid = (lo + hi) / 2;
			if (Rows[mid].Offset <= offset)
			{
				result = mid;
				lo = mid + 1;
			}
			else
			{
				hi = mid - 1;
			}
		}
		return result;
	}

	double CellCross(Row row)
	{
		if (row.Kind != RowKind.Items)
			return _cross;
		var span = Span;
		return Math.Max(0, (_cross - SpanSpacing * (span - 1)) / span);
	}

	protected virtual double ItemMainSize(Row row) => double.NaN;

	void MeasureRow(int index, bool keepRealized)
	{
		var row = Rows[index];
		if (row.Kind == RowKind.Empty)
		{
			row.Size = MainLength > 1 ? MainLength : 200;
			return;
		}
		var fixedSize = ItemMainSize(row);
		if (!double.IsNaN(fixedSize))
		{
			row.Size = fixedSize;
			return;
		}
		if (row.Kind == RowKind.Items && Owner is StructuredItemsView { ItemSizingStrategy: ItemSizingStrategy.MeasureFirstItem } && _measuredFirst > 0)
		{
			row.Size = _measuredFirst;
			return;
		}

		var cross = CellCross(row);
		var size = 0.0;
		for (var cell = 0; cell < row.Items.Count; cell++)
		{
			var wasRealized = _realized.ContainsKey((index, cell));
			var realized = Realize(index, cell);
			if (realized is not null)
			{
				var measured = Horizontal ? realized.View.Measure(double.PositiveInfinity, cross) : realized.View.Measure(cross, double.PositiveInfinity);
				size = Math.Max(size, Horizontal ? measured.Width : measured.Height);
				if (!keepRealized && !wasRealized)
					Release((index, cell), recycle: true);
			}
		}
		row.Size = size;
		if (row.Kind == RowKind.Items && _measuredFirst <= 0)
		{
			_measuredFirst = size;
			_estimate = Math.Max(1, size);
		}
	}

	double _measuredFirst;

	void ArrangeRow(int index)
	{
		var row = Rows[index];
		var cross = CellCross(row);
		var size = SizeOf(index);
		var rtl = Node.IsRightToLeft;
		for (var cell = 0; cell < row.Items.Count; cell++)
		{
			var realized = Realize(index, cell);
			if (realized is not null)
			{
				var crossOffset = cell * (cross + SpanSpacing);
				var rect = Horizontal
					? new Rect(row.Offset, crossOffset, size, cross)
					: new Rect(rtl ? _cross - crossOffset - cross : crossOffset, row.Offset, cross, size);
				realized.Container.Frame = rect;
				realized.View.Measure(rect.Width, rect.Height);
				realized.View.Arrange(new Rect(0, 0, rect.Width, rect.Height));
			}
		}
	}

	// ── Realizing and recycling item views ──────────────────────────────────

	DataTemplate? TemplateFor(Row row, object? data)
	{
		var view = Owner;
		var template = row.Kind switch
		{
			RowKind.Header => (view as StructuredItemsView)?.HeaderTemplate,
			RowKind.Footer => (view as StructuredItemsView)?.FooterTemplate,
			RowKind.GroupHeader => (view as GroupableItemsView)?.GroupHeaderTemplate,
			RowKind.GroupFooter => (view as GroupableItemsView)?.GroupFooterTemplate,
			RowKind.Empty => view.EmptyViewTemplate,
			_ => view.ItemTemplate,
		};
		return template is DataTemplateSelector selector ? selector.SelectTemplate(data, view) : template;
	}

	Realized? Realize(int rowIndex, int cell)
	{
		if (_realized.TryGetValue((rowIndex, cell), out var existing))
		{
			SetPosition(existing, rowIndex, cell);
			return existing;
		}
		var context = Context;
		if (context is null)
			return null;

		var row = Rows[rowIndex];
		var data = row.Items[cell];
		var template = TemplateFor(row, data);

		Realized? realized = null;
		if (template is not null && _pool.TryGetValue(template, out var pool) && pool.Count > 0)
			realized = pool.Pop();

		if (realized is null)
		{
			var view = CreateView(row, data, template);
			if (view is null)
				return null;
			var container = new ImpellerItemContainer();
			container.Tapped += OnItemTapped;
			Owner.AddLogicalChild(view);
			var node = (ImpellerView)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(view, context);
			container.Add(node);
			realized = new Realized { View = view, Node = node, Container = container, Template = template };
		}

		Bind(realized, row, data);
		Node.Add(realized.Container);
		SetPosition(realized, rowIndex, cell);
		_realized[(rowIndex, cell)] = realized;
		return realized;
	}

	/// <summary>Shows an item in a realized view.</summary>
	void Bind(Realized realized, Row row, object? data)
	{
		if (realized.View is BindableObject bindable && realized.Template is not null)
			bindable.BindingContext = data;
		realized.Item = data;
		realized.IsItem = row.Kind == RowKind.Items;
		realized.Container.IsSelectable = realized.IsItem && Owner is SelectableItemsView { SelectionMode: not SelectionMode.None };
		realized.Container.DrawsHighlight = realized.View is VisualElement element && !HasSelectedState(element);
		ApplySelection(realized);
	}

	/// <summary>The realized item's place among all the items, for assistive technology and arrow-key navigation.</summary>
	void SetPosition(Realized realized, int rowIndex, int cell)
	{
		var row = Rows[rowIndex];
		var index = realized.IsItem ? row.FirstItemIndex + cell : -1;
		realized.Container.ItemIndex = index;
		var gridRow = index >= 0 ? index / Span : -1;
		if (Span > 1 && index >= 0)
			realized.Container.SetCell(Horizontal ? cell : gridRow, Horizontal ? gridRow : cell);
		else
			realized.Container.SetCell(-1, -1);
		realized.Container.IsSelectable = realized.IsItem && Owner is SelectableItemsView { SelectionMode: not SelectionMode.None };
	}

	static bool HasSelectedState(VisualElement element)
		=> VisualStateManager.HasVisualStateGroups(element)
			&& VisualStateManager.GetVisualStateGroups(element).Any(g => g.States.Any(s => s.Name == VisualStateManager.CommonStates.Selected));

	View? CreateView(Row row, object? data, DataTemplate? template)
	{
		if (template is not null)
			return template.CreateContent() as View;
		// No template: a Owner is shown as is; anything else as its text.
		return data switch
		{
			View view => view,
			null => null,
			_ => new Label
			{
				Text = data.ToString(),
				Padding = row.Kind == RowKind.Empty ? new Thickness(16) : new Thickness(12, 8),
				HorizontalTextAlignment = row.Kind == RowKind.Empty ? TextAlignment.Center : TextAlignment.Start,
				VerticalTextAlignment = TextAlignment.Center,
			},
		};
	}

	void Release((int Row, int Cell) key, bool recycle)
	{
		if (_realized.Remove(key, out var realized))
			Recycle(realized, recycle);
	}

	/// <summary>Takes a view off the list: into the pool for another item, or away for good.</summary>
	void Recycle(Realized realized, bool recycle)
	{
		Node.Remove(realized.Container);
		if (recycle && realized.Template is not null)
		{
			if (!_pool.TryGetValue(realized.Template, out var pool))
				_pool[realized.Template] = pool = new Stack<Realized>();
			pool.Push(realized);
		}
		else
		{
			Discard(realized);
		}
	}

	void Discard(Realized realized)
	{
		realized.Container.Tapped -= OnItemTapped;
		if (realized.View is Element element)
		{
			Owner.RemoveLogicalChild(element);
			element.Handler?.DisconnectHandler();
		}
	}

	void ReleaseAll(bool recycle)
	{
		foreach (var key in _realized.Keys.ToList())
			Release(key, recycle);
		if (!recycle)
		{
			foreach (var realized in _pool.Values.SelectMany(p => p))
				Discard(realized);
			_pool.Clear();
		}
	}

	// ── Selection ───────────────────────────────────────────────────────────

	void OnItemTapped(object? sender, EventArgs e)
	{
		var realized = _realized.Values.FirstOrDefault(r => r.Container == sender);
		if (realized is null || !realized.IsItem || Owner is not SelectableItemsView selectable)
			return;
		var item = realized.Item;
		switch (selectable.SelectionMode)
		{
			case SelectionMode.Single:
				selectable.SelectedItem = item;
				break;
			case SelectionMode.Multiple:
				if (selectable.SelectedItems.Contains(item))
					selectable.SelectedItems.Remove(item);
				else
					selectable.SelectedItems.Add(item);
				break;
		}
		OnItemTappedCore(item);
	}

	protected virtual void OnItemTappedCore(object? item)
	{
	}

	public void WatchSelectedItems()
	{
		if (_watchedSelection is not null)
			_watchedSelection.CollectionChanged -= OnSelectedItemsChanged;
		_watchedSelection = (Owner as SelectableItemsView)?.SelectedItems as INotifyCollectionChanged;
		if (_watchedSelection is not null)
			_watchedSelection.CollectionChanged += OnSelectedItemsChanged;
		UpdateSelection();
	}

	void OnSelectedItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateSelection();

	public void UpdateSelection()
	{
		foreach (var realized in _realized.Values)
		{
			realized.Container.IsSelectable = realized.IsItem && Owner is SelectableItemsView { SelectionMode: not SelectionMode.None };
			ApplySelection(realized);
		}
	}

	bool IsSelected(object? item) => Owner switch
	{
		SelectableItemsView { SelectionMode: SelectionMode.Single } single => Equals(single.SelectedItem, item),
		SelectableItemsView { SelectionMode: SelectionMode.Multiple } multiple => multiple.SelectedItems.Contains(item),
		_ => false,
	};

	void ApplySelection(Realized realized)
	{
		if (!realized.IsItem)
			return;
		var selected = IsSelected(realized.Item);
		realized.Container.IsSelected = selected;
		if (realized.View is VisualElement element)
			VisualStateManager.GoToState(element, selected ? VisualStateManager.CommonStates.Selected : VisualStateManager.CommonStates.Normal);
	}

	// ── ScrollTo ────────────────────────────────────────────────────────────

	public void ScrollTo(ScrollToRequestEventArgs request)
	{
		if (_resetPending)
			Rebuild();
		var index = request.Mode == ScrollToMode.Position ? FlatIndex(request.GroupIndex, request.Index) : _flatItems.IndexOf(request.Item);
		ScrollToItemIndex(index, request.ScrollToPosition, request.IsAnimated);
	}

	int FlatIndex(int groupIndex, int index)
	{
		if (groupIndex < 0 || Owner is not GroupableItemsView { IsGrouped: true })
			return index;
		var groups = Rows.Where(r => r.Kind == RowKind.Items).GroupBy(r => r.Group).ToList();
		if (groupIndex >= groups.Count)
			return -1;
		return groups[groupIndex].First().FirstItemIndex + index;
	}

	protected void ScrollToItemIndex(int index, ScrollToPosition position, bool animated)
	{
		var rowIndex = Rows.FindIndex(r => r.Kind == RowKind.Items && index >= r.FirstItemIndex && index < r.FirstItemIndex + r.Items.Count);
		if (rowIndex < 0)
			return;
		MeasureToward(rowIndex, position);
		var row = Rows[rowIndex];
		var size = SizeOf(rowIndex);
		var current = Horizontal ? Node.ScrollOffset.X : Node.ScrollOffset.Y;
		var target = position switch
		{
			ScrollToPosition.Start => row.Offset,
			ScrollToPosition.Center => row.Offset - (MainLength - size) / 2,
			ScrollToPosition.End => row.Offset - MainLength + size,
			_ => row.Offset < current ? row.Offset : row.Offset + size > current + MainLength ? row.Offset - MainLength + size : current,
		};
		if (Horizontal)
			Node.ScrollTo(target, 0, animated);
		else
			Node.ScrollTo(0, target, animated);
	}

	/// <summary>
	/// Measures the rows between the viewport and the target, so the distance to it is exact and what's in view
	/// doesn't move. For a target that lands in the middle or at the end of the viewport, the rows before it too.
	/// </summary>
	void MeasureToward(int target, ScrollToPosition position)
	{
		var arranging = _arranging;
		_arranging = true;
		try
		{
			LayOutOffsets(0);
			var anchor = KeepsRowsInView ? FirstRowAt(Math.Max(0, ScrollPosition)) : 0;
			var anchorOffset = Rows[anchor].Offset;
			for (var i = Math.Min(anchor, target); i <= Math.Max(anchor, target); i++)
				MeasureIfUnknown(i);
			if (position is ScrollToPosition.Center or ScrollToPosition.End)
			{
				var covered = SizeOf(target);
				for (var i = target - 1; i >= 0 && covered < MainLength; i--)
				{
					MeasureIfUnknown(i);
					covered += SizeOf(i);
				}
			}
			LayOutOffsets(0);
			ApplyExtent(KeepsRowsInView ? Rows[anchor].Offset - anchorOffset : 0);
		}
		finally
		{
			_arranging = arranging;
		}
		// The scroll that follows reports the offset, unless it has nowhere to go.
		if (!arranging && _scrollMoved)
			OnScrolled(Node.ScrollOffset);
	}

	void MeasureIfUnknown(int row)
	{
		if (double.IsNaN(Rows[row].Size))
			MeasureRow(row, keepRealized: false);
	}

	protected IReadOnlyList<object?> FlatItems => _flatItems;
}

/// <summary>
/// CarouselView: one item per page (the viewport less PeekAreaInsets), snapping to pages on swipe, mouse drag and
/// wheel, with Position and CurrentItem kept in step both ways.
/// </summary>
public class CarouselViewHandler : ItemsViewHandler<CarouselView>
{
	public static IPropertyMapper<CarouselView, CarouselViewHandler> Mapper =
		new PropertyMapper<CarouselView, CarouselViewHandler>(ItemsMapper)
		{
			[nameof(CarouselView.ItemsLayout)] = (h, _) => h.Engine.UpdateLayoutSettings(),
			[nameof(CarouselView.PeekAreaInsets)] = (h, _) => h.Engine.Reset(),
			[nameof(CarouselView.Position)] = (h, v) => ((CarouselEngine)h.Engine).ScrollToPosition(v.Position, v.IsScrollAnimated),
			[nameof(CarouselView.CurrentItem)] = (h, v) => ((CarouselEngine)h.Engine).ScrollToItem(v.CurrentItem, v.IsScrollAnimated),
			[nameof(CarouselView.IsSwipeEnabled)] = (h, v) => h.PlatformView.InputTransparent = !v.IsSwipeEnabled,
			// Pages snap into view: a carousel shows no scroll bars unless one is asked for explicitly.
			[nameof(ItemsView.HorizontalScrollBarVisibility)] = MapCarouselScrollBars,
			[nameof(ItemsView.VerticalScrollBarVisibility)] = MapCarouselScrollBars,
		};

	static void MapCarouselScrollBars(CarouselViewHandler handler, CarouselView view)
	{
		handler.PlatformView.HorizontalScrollBarVisibility = view.HorizontalScrollBarVisibility == ScrollBarVisibility.Always ? ScrollBarVisibility.Always : ScrollBarVisibility.Never;
		handler.PlatformView.VerticalScrollBarVisibility = view.VerticalScrollBarVisibility == ScrollBarVisibility.Always ? ScrollBarVisibility.Always : ScrollBarVisibility.Never;
	}

	public CarouselViewHandler() : base(Mapper)
	{
	}

	private protected override ItemsEngine CreateEngine() => new CarouselEngine(this);

	protected override ImpellerItemsView CreatePlatformView()
		=> new() { AllowsMouseDrag = true, HorizontalScrollBarVisibility = ScrollBarVisibility.Never, VerticalScrollBarVisibility = ScrollBarVisibility.Never };

	protected override void ConnectHandler(ImpellerItemsView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.DragReleased = velocity => ((CarouselEngine)Engine).OnDragReleased(velocity);
	}
}

internal sealed class CarouselEngine(object handler) : ItemsEngine(handler)
{
	CarouselView Carousel => (CarouselView)Owner;

	bool _settingPosition;
	int _position = -1;
	IDispatcherTimer? _snapTimer;

	protected override IItemsLayout? ItemsLayout => Carousel.ItemsLayout;

	Thickness Peek => Carousel.PeekAreaInsets;

	protected override (double Leading, double Trailing) Insets => Horizontal ? (Peek.Left, Peek.Right) : (Peek.Top, Peek.Bottom);

	double PageSize => Math.Max(1, MainLength - Insets.Leading - Insets.Trailing);

	protected override double ItemMainSize(Row row) => row.Kind == RowKind.Items ? PageSize : double.NaN;

	protected override double Buffer => PageSize;

	protected override bool KeepsRowsInView => false;

	double PageStride => PageSize + ItemSpacing;

	int CurrentPage => FlatItems.Count == 0 ? -1 : (int)Math.Clamp(Math.Round((Horizontal ? Node.ScrollOffset.X : Node.ScrollOffset.Y) / PageStride), 0, FlatItems.Count - 1);

	public void ScrollToPosition(int position, bool animated)
	{
		if (_settingPosition || position < 0 || position >= FlatItems.Count || position == _position)
			return;
		_position = position;
		ScrollToItemIndex(position, Microsoft.Maui.Controls.ScrollToPosition.Start, animated && Node.Root is not null);
	}

	public void ScrollToItem(object? item, bool animated)
	{
		var index = FlatItems.ToList().IndexOf(item);
		if (index >= 0)
			ScrollToPosition(index, animated);
	}

	protected override void OnScrolledCore(Point offset)
	{
		// A wheel or trackpad scroll settles on a page once it stops; drags snap on release.
		if (Node.IsPointerOver && !Node.IsPressed)
			ScheduleSnap();
		UpdatePosition();
	}

	void UpdatePosition()
	{
		var page = CurrentPage;
		if (page < 0 || page == _position)
			return;
		_position = page;
		_settingPosition = true;
		try
		{
			Carousel.Position = page;
			Carousel.CurrentItem = FlatItems[page];
		}
		finally
		{
			_settingPosition = false;
		}
	}

	/// <summary>After the wheel stops, settle on the nearest page.</summary>
	void ScheduleSnap()
	{
		_snapTimer ??= CreateSnapTimer();
		_snapTimer?.Stop();
		_snapTimer?.Start();
	}

	IDispatcherTimer? CreateSnapTimer()
	{
		var timer = Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()?.CreateTimer();
		if (timer is null)
			return null;
		timer.Interval = TimeSpan.FromMilliseconds(160);
		timer.IsRepeating = false;
		timer.Tick += (_, _) => SnapTo(CurrentPage);
		return timer;
	}

	void SnapTo(int page)
	{
		if (page < 0)
			return;
		var target = page * PageStride;
		if (Horizontal)
			Node.ScrollTo(target, 0, true);
		else
			Node.ScrollTo(0, target, true);
	}

	public bool OnDragReleased(Vector2 velocity)
	{
		var speed = Horizontal ? velocity.X : velocity.Y;
		var offset = Horizontal ? Node.ScrollOffset.X : Node.ScrollOffset.Y;
		var exact = offset / PageStride;
		var page = Math.Abs(speed) > 300 ? (speed > 0 ? Math.Ceiling(exact) : Math.Floor(exact)) : Math.Round(exact);
		SnapTo((int)Math.Clamp(page, 0, Math.Max(0, FlatItems.Count - 1)));
		return true;
	}

}
