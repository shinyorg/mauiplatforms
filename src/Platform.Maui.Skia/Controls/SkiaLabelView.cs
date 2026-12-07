using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia.Text;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Controls;

/// <summary>Draws styled, wrapped text (Label).</summary>
public class SkiaLabelView : SkiaView
{
	IReadOnlyList<TextSpan> _spans = [];
	TextStyle _style = new();
	TextLayoutOptions _options = new();
	Thickness _padding;
	TextAlignment _verticalAlignment = TextAlignment.Start;
	readonly TextLayoutCache _cache = new();

	public SkiaLabelView()
	{
		Semantics.Role = SkiaSemanticRole.Text;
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

	protected override void OnDraw(SKCanvas canvas)
	{
		var width = Width - _padding.HorizontalThickness;
		var height = Height - _padding.VerticalThickness;
		if (width <= 0)
			return;
		var layout = Layout(width);
		var y = _verticalAlignment switch
		{
			TextAlignment.Center => (height - layout.Size.Height) / 2,
			TextAlignment.End => height - layout.Size.Height,
			_ => 0,
		};
		var save = canvas.Save();
		canvas.ClipRect(Bounds.ToSKRect());
		layout.Draw(canvas, (float)_padding.Left, (float)(_padding.Top + y), (float)width, IsEffectivelyEnabled ? 1 : SkiaTheme.Current.DisabledOpacity);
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
		if (_generation != SkiaFonts.Generation)
		{
			_generation = SkiaFonts.Generation;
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
