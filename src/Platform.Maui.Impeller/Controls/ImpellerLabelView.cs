using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller.Controls;

/// <summary>Draws styled, wrapped text (Label).</summary>
public class ImpellerLabelView : ImpellerView, IImpellerSemanticText
{
	IReadOnlyList<TextSpan> _spans = [];
	TextStyle _style = new();
	TextLayoutOptions _options = new();
	Thickness _padding;
	TextAlignment _verticalAlignment = TextAlignment.Start;
	readonly TextLayoutCache _cache = new();

	public ImpellerLabelView()
	{
		Semantics.Role = ImpellerSemanticRole.Text;
	}

	/// <summary>Sets plain text in one style.</summary>
	public void SetText(string? text, TextStyle style)
	{
		_style = style;
		_spans = [new TextSpan(text ?? "", style)];
		Changed();
	}

	/// <summary>Sets formatted text: spans each with their own style.</summary>
	public void SetSpans(IReadOnlyList<TextSpan> spans, TextStyle defaultStyle)
	{
		_style = defaultStyle;
		_spans = spans;
		Changed();
	}

	public TextLayoutOptions Options
	{
		get => _options;
		set
		{
			if (_options == value)
				return;
			_options = value;
			Changed();
		}
	}

	public Thickness Padding
	{
		get => _padding;
		set
		{
			if (_padding == value)
				return;
			_padding = value;
			Changed();
		}
	}

	public TextAlignment VerticalTextAlignment
	{
		get => _verticalAlignment;
		set => Set(ref _verticalAlignment, value);
	}

	public string Text => string.Concat(_spans.Select(s => s.Text));

	protected internal override string? SemanticText => Text;

	void Changed()
	{
		_cache.Clear();
		Semantics.Description ??= null;
		Invalidate();
	}

	TextLayout Layout(double width) => _cache.Get(_spans, _style, _options, (float)width);

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		var layout = Layout(widthConstraint - _padding.HorizontalThickness);
		return new Size(layout.Size.Width + _padding.HorizontalThickness, layout.Size.Height + _padding.VerticalThickness);
	}

	/// <summary>Where the laid-out text starts inside the view (padding and vertical alignment).</summary>
	Point TextOrigin(TextLayout layout)
	{
		var height = Height - _padding.VerticalThickness;
		var y = _verticalAlignment switch
		{
			TextAlignment.Center => (height - layout.Size.Height) / 2,
			TextAlignment.End => height - layout.Size.Height,
			_ => 0,
		};
		return new Point(_padding.Left, _padding.Top + y);
	}

	// ── Assistive technology: reading the label by character, word, line ──

	double TextWidth => Math.Max(0, Width - _padding.HorizontalThickness);

	string IImpellerSemanticText.SemanticTextValue => Text;

	int IImpellerSemanticText.SemanticLineCount => Width <= 0 ? 1 : Math.Max(1, Layout(TextWidth).Lines.Count);

	Rect? IImpellerSemanticText.GetSemanticRangeBounds(int start, int length)
	{
		var rects = ((IImpellerSemanticText)this).GetRangeRects(start, length);
		if (rects.Length == 0)
			return null;
		var left = rects.Min(r => r.Left);
		var top = rects.Min(r => r.Top);
		return new Rect(left, top, rects.Max(r => r.Right) - left, rects.Max(r => r.Bottom) - top);
	}

	Rect[] IImpellerSemanticText.GetRangeRects(int start, int length)
	{
		if (Width <= 0)
			return [];
		var layout = Layout(TextWidth);
		var text = layout.Text;
		start = Math.Clamp(start, 0, text.Length);
		var end = Math.Clamp(start + Math.Max(0, length), start, text.Length);
		var origin = TextOrigin(layout);
		var width = (float)TextWidth;
		var rects = end > start ? layout.SelectionRects(start, end, width).ToList() : [layout.CaretBounds(start, width)];
		return rects.Select(r =>
		{
			var p = ToRoot(new Point(origin.X + r.Left, origin.Y + r.Top));
			return new Rect(p.X, p.Y, Math.Max(1, r.Width), r.Height);
		}).ToArray();
	}

	int IImpellerSemanticText.GetSemanticLine(int index) => Width <= 0 ? 0 : Layout(TextWidth).LineIndexOf(Math.Max(0, index));

	(int Start, int Length) IImpellerSemanticText.GetSemanticLineRange(int line)
	{
		var text = Text;
		if (Width <= 0)
			return (0, text.Length);
		var lines = Layout(TextWidth).Lines;
		if (lines.Count == 0)
			return (0, text.Length);
		var l = lines[Math.Clamp(line, 0, lines.Count - 1)];
		var start = Math.Clamp(l.Start, 0, text.Length);
		return (start, Math.Clamp(l.End, start, text.Length) - start);
	}

	int IImpellerSemanticText.GetOffsetAtPoint(Point windowPoint)
	{
		if (Width <= 0)
			return -1;
		var layout = Layout(TextWidth);
		var origin = TextOrigin(layout);
		var local = FromRoot(windowPoint);
		return layout.IndexAt(new Point(local.X - origin.X, local.Y - origin.Y), (float)TextWidth);
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		var width = Width - _padding.HorizontalThickness;
		if (width <= 0)
			return;
		var layout = Layout(width);
		var y = TextOrigin(layout).Y - _padding.Top;
		var save = canvas.Save();
		canvas.ClipRect(Bounds.ToRenderRect());
		layout.Draw(canvas, (float)_padding.Left, (float)(_padding.Top + y), (float)width, IsEffectivelyEnabled ? 1 : ImpellerTheme.Current.DisabledOpacity);
		canvas.RestoreToCount(save);
	}
}

/// <summary>Keeps the last few layouts of a text by width: measure and draw usually ask for the same ones.</summary>
public sealed class TextLayoutCache
{
	readonly List<(float Width, TextLayout Layout)> _entries = new();
	int _generation = -1;

	public void Clear() => _entries.Clear();

	public TextLayout Get(IReadOnlyList<TextSpan> spans, TextStyle style, TextLayoutOptions options, float width)
	{
		if (_generation != ImpellerFonts.Generation)
		{
			_generation = ImpellerFonts.Generation;
			_entries.Clear();
		}

		width = float.IsFinite(width) ? Math.Max(0, width) : float.PositiveInfinity;
		// A layout made for a wider box whose lines all fit this one breaks the same way here (greedy breaking).
		var hit = _entries.FindIndex(e => e.Width.Equals(width) || (e.Width >= width && e.Layout.Size.Width <= width && !e.Layout.IsTruncated));
		if (hit >= 0)
			return _entries[hit].Layout;

		var layout = new TextLayout(spans, options with { MaxWidth = width }, style);
		_entries.Insert(0, (width, layout));
		if (_entries.Count > 4)
			_entries.RemoveAt(_entries.Count - 1);
		return layout;
	}
}
