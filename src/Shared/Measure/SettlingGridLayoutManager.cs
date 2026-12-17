// Compiled into each backend (Platform.Maui.Skia, .Impeller, .Graphics, .Web) as internal types.
using Microsoft.Maui.Controls;
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Platform.Measure;

/// <summary>
/// Gives every <see cref="Grid"/> a <see cref="SettlingGridLayoutManager"/>; other layouts keep their own manager. An
/// app's own <see cref="ILayoutManagerFactory"/>, registered after the backend, replaces it.
/// </summary>
sealed class SettlingLayoutManagerFactory : ILayoutManagerFactory
{
	public ILayoutManager CreateLayoutManager(Microsoft.Maui.Controls.Layout layout)
		=> layout is IGridLayout grid ? new SettlingGridLayoutManager(grid) : null!;
}

/// <summary>
/// MAUI's <see cref="GridLayoutManager"/>, measured a second time when its first measure read a stale size.
/// </summary>
/// <remarks>
/// With no height to fill, a Grid sizes its Star rows from its cells' DesiredSize before it has measured the cells that
/// also span a Star column it can only size after its Auto columns (and the same with rows and columns swapped). Those
/// cells still hold the size of the previous layout pass (none on the first), and the span they report afterwards never
/// grows a Star row. A tab strip (a horizontal ScrollView spanning a Star row and the rule's row, beside an Auto column of
/// buttons) came out as tall as the buttons, its tabs cut. iOS and Android lay a page out more than once, so the next
/// pass reads the right size there; a backend that lays out once, as these do, would keep the wrong one. So when such a
/// cell's size changes while the Grid measures, it measures again, reading the size it now has. Other Grids measure once.
/// </remarks>
sealed class SettlingGridLayoutManager(IGridLayout grid) : ILayoutManager
{
	readonly GridLayoutManager _inner = new(grid);
	readonly List<(IView View, Size Before)> _watched = [];

	public Size Measure(double widthConstraint, double heightConstraint)
	{
		var rowsFromDesired = double.IsInfinity(heightConstraint) && !double.IsInfinity(widthConstraint) && AnyAuto(grid.ColumnDefinitions);
		var columnsFromDesired = double.IsInfinity(widthConstraint) && !double.IsInfinity(heightConstraint) && AnyAuto(grid.RowDefinitions);
		if (!rowsFromDesired && !columnsFromDesired)
			return _inner.Measure(widthConstraint, heightConstraint);

		_watched.Clear();
		foreach (var view in grid.Where(v => v.Visibility != Visibility.Collapsed && SpansStarRow(v) && SpansStarColumn(v)))
			_watched.Add((view, view.DesiredSize));
		var size = _inner.Measure(widthConstraint, heightConstraint);
		if (_watched.Any(w => w.View.DesiredSize != w.Before))
			size = _inner.Measure(widthConstraint, heightConstraint);
		_watched.Clear();
		return size;
	}

	public Size ArrangeChildren(Rect bounds) => _inner.ArrangeChildren(bounds);

	static bool AnyAuto(IReadOnlyList<IGridColumnDefinition> columns) => columns.Any(c => c.Width.IsAuto);

	static bool AnyAuto(IReadOnlyList<IGridRowDefinition> rows) => rows.Any(r => r.Height.IsAuto);

	// No definitions is one Star row (or column), as the Grid treats it.
	bool SpansStarRow(IView view)
	{
		var rows = grid.RowDefinitions;
		if (rows.Count == 0)
			return true;
		var row = Math.Clamp(grid.GetRow(view), 0, rows.Count - 1);
		var span = Math.Clamp(grid.GetRowSpan(view), 1, rows.Count - row);
		return Enumerable.Range(row, span).Any(i => rows[i].Height.IsStar);
	}

	bool SpansStarColumn(IView view)
	{
		var columns = grid.ColumnDefinitions;
		if (columns.Count == 0)
			return true;
		var column = Math.Clamp(grid.GetColumn(view), 0, columns.Count - 1);
		var span = Math.Clamp(grid.GetColumnSpan(view), 1, columns.Count - column);
		return Enumerable.Range(column, span).Any(i => columns[i].Width.IsStar);
	}
}
