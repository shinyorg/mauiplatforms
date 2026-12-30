using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller.Controls;

/// <summary>
/// An editable text field (Entry, Editor, SearchBar, the prompt dialog): caret and selection, mouse and keyboard
/// editing, word and line navigation, clipboard, undo, input method composition, password masking, and scrolling
/// to keep the caret in view. Typed characters arrive from the host as text input; this class handles the keys.
/// </summary>
public class ImpellerTextBoxView : ImpellerView, IImpellerTextInputClient, IImpellerSemanticText, IImpellerTextEditingClient
{
	// Its look follows the pointer (a hover state layer, a darker outline) and the press.
	protected internal override bool DrawsPointerState => true;

	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	string _text = "";
	string _placeholder = "";
	Color? _textColor;
	Color? _placeholderColor;
	Font _font = Font.Default;
	double _characterSpacing;
	bool _isPassword;
	ReturnType _returnType;
	bool _isMultiline;
	bool _isReadOnly;
	int _maxLength = int.MaxValue;
	TextAlignment _horizontalAlignment = TextAlignment.Start;
	TextAlignment _verticalAlignment = TextAlignment.Center;
	Thickness _padding = new(12, 8);
	bool _paddingSet;
	ImpellerTextFieldKind _fieldKind;
	bool _showFrame = true;
	int _caret;
	int _anchor;
	string _composition = "";
	int _compositionCursor;
	// The part of the composition an input method marks as selected (Japanese conversion segments); only reported back.
	int _compositionSelectionLength;
	double _scrollX;
	double _scrollY;
	bool _caretVisible = true;
	IDispatcherTimer? _blink;
	TextLayout? _layout;
	double _layoutWidth = double.NaN;
	readonly List<(string Text, int Caret)> _undo = new();
	readonly List<(string Text, int Caret)> _redo = new();
	bool _coalesceTyping;
	bool _selectingWords;

	public ImpellerTextBoxView()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = ImpellerCursor.IBeam;
		Semantics.Role = ImpellerSemanticRole.TextField;
	}

	/// <summary>The user changed the text (not raised when <see cref="Text"/> is set).</summary>
	public event EventHandler<string>? TextEdited;

	/// <summary>Return was pressed in a single-line field.</summary>
	public event EventHandler? Completed;

	public event EventHandler? SelectionChanged;

	// ── Properties ──────────────────────────────────────────────────────────

	public string Text
	{
		get => _text;
		set
		{
			value ??= "";
			if (_text == value)
				return;
			_text = value;
			_caret = Math.Min(_caret, _text.Length);
			_anchor = Math.Min(_anchor, _text.Length);
			TextChanged();
		}
	}

	public string Placeholder { get => _placeholder; set { _placeholder = value ?? ""; Invalidate(); } }
	public Color? TextColor { get => _textColor; set { _textColor = value; TextChanged(); } }
	public Color? PlaceholderColor { get => _placeholderColor; set { _placeholderColor = value; Invalidate(); } }
	public Font Font { get => _font; set { _font = value; TextChanged(); InvalidateLayout(); } }
	public double CharacterSpacing { get => _characterSpacing; set { _characterSpacing = value; TextChanged(); } }
	public bool IsPassword { get => _isPassword; set { _isPassword = value; TextChanged(); } }

	/// <summary>
	/// The on-screen keyboard's return key (MAUI's ReturnType: Go, Next, Search, Send, Done). Return on a Next field
	/// moves to the next text field in Tab order, as MAUI's Entry does on the native platforms.
	/// </summary>
	public ReturnType ReturnType { get => _returnType; set { _returnType = value; Root?.UpdateTextInputState(); } }

	protected internal override string? SemanticValue => _isPassword ? null : Text;

	protected internal override string? SemanticPlaceholder => Placeholder.Length > 0 ? Placeholder : null;

	protected internal override bool SemanticIsPassword => _isPassword;

	protected internal override ImpellerTextSelection? SemanticTextSelection => new(SelectionStart, SelectionLength);

	protected internal override bool SemanticSetText(string text)
	{
		if (_isReadOnly)
			return false;
		text ??= "";
		if (!_isMultiline)
			text = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
		if (text.Length > _maxLength)
			text = text[.._maxLength];
		if (text == _text)
			return true;
		_composition = "";
		Replace(0, _text.Length, text, coalesce: false);
		return true;
	}

	protected internal override bool SemanticSetTextSelection(int start, int length)
	{
		start = Math.Clamp(start, 0, _text.Length);
		Select(start, Math.Clamp(start + Math.Max(0, length), 0, _text.Length));
		return true;
	}
	public bool IsMultiline { get => _isMultiline; set { _isMultiline = value; TextChanged(); InvalidateLayout(); } }
	public bool IsReadOnly { get => _isReadOnly; set { _isReadOnly = value; Root?.UpdateTextInputState(); } }
	public int MaxLength { get => _maxLength; set => _maxLength = value < 0 ? int.MaxValue : value; }
	public TextAlignment HorizontalTextAlignment { get => _horizontalAlignment; set { _horizontalAlignment = value; TextChanged(); } }
	public TextAlignment VerticalTextAlignment { get => _verticalAlignment; set => Set(ref _verticalAlignment, value); }
	/// <summary>
	/// Where the text sits inside the field. Until it is set, a field showing its frame takes the padding of its frame
	/// style (<see cref="ImpellerFieldFrameStyle.Padding"/>), else 12 x 8.
	/// </summary>
	public Thickness Padding { get => _padding; set { _padding = value; _paddingSet = true; TextChanged(); InvalidateLayout(); } }

	/// <summary>Which field this is, so it takes that field's frame from <see cref="ImpellerControlStyle"/>: an Entry (the default), an Editor or a SearchBar.</summary>
	public ImpellerTextFieldKind FieldKind { get => _fieldKind; set { _fieldKind = value; TextChanged(); InvalidateLayout(); } }

	/// <summary>The frame this field draws, from the theme's <see cref="ImpellerControlStyle"/>.</summary>
	ImpellerFieldFrameStyle FrameStyle
	{
		get
		{
			var controls = CurrentTheme.Controls;
			return _fieldKind switch
			{
				ImpellerTextFieldKind.Editor => controls.EditorFrame,
				ImpellerTextFieldKind.SearchBar => controls.SearchBarFrame,
				_ => controls.EntryFrame,
			};
		}
	}

	// The padding in effect: the app's, else the frame style's (mirrored right to left), else 12 x 8.
	Thickness EffectivePadding
	{
		get
		{
			if (_paddingSet || !_showFrame || FrameStyle.Padding is not { } padding)
				return _padding;
			return IsRightToLeft ? new Thickness(padding.Right, padding.Top, padding.Left, padding.Bottom) : padding;
		}
	}
	public Keyboard? Keyboard { get; set; }

	/// <summary>Whether the on-screen keyboard may suggest and autocorrect words (MAUI's IsTextPredictionEnabled).</summary>
	public bool IsTextPredictionEnabled { get; set; } = true;

	/// <summary>Whether the on-screen keyboard may mark misspelled words (MAUI's IsSpellCheckEnabled).</summary>
	public bool IsSpellCheckEnabled { get; set; } = true;

	/// <summary>
	/// Draws the field's frame (<see cref="FieldKind"/>'s in <see cref="ImpellerControlStyle"/>), its padding, height and a
	/// SearchBar's magnifying glass. Off for a bare text area inside another control: no frame, the field's own padding.
	/// </summary>
	public bool ShowFrame
	{
		get => _showFrame;
		set
		{
			if (_showFrame == value)
				return;
			_showFrame = value;
			// The frame style's padding and height apply only to a framed field.
			TextChanged();
			InvalidateLayout();
		}
	}

	/// <summary>
	/// MAUI's CursorPosition: where the selection starts (the caret when nothing is selected), so it round-trips with
	/// the setter. Returning the moving end made a forward selection collapse once the handler wrote it back.
	/// </summary>
	public int CursorPosition
	{
		get => SelectionStart;
		set
		{
			// Writing back the current value (the handler echoing a change) keeps the selection's direction.
			var start = Math.Clamp(value, 0, _text.Length);
			if (start != SelectionStart)
				Select(start, start + SelectionLength);
		}
	}

	public int SelectionLength
	{
		get => Math.Abs(_caret - _anchor);
		set
		{
			var start = SelectionStart;
			if (Math.Max(0, value) != SelectionLength)
				Select(start, Math.Clamp(start + Math.Max(0, value), 0, _text.Length));
		}
	}

	public int SelectionStart => Math.Min(_caret, _anchor);

	int SelectionEnd => Math.Max(_caret, _anchor);

	bool HasSelection => _caret != _anchor;

	public override bool AcceptsTextInput => true;

	// ── Layout ──────────────────────────────────────────────────────────────

	protected override void OnThemeChanged()
	{
		base.OnThemeChanged();
		TextChanged();
		// The frame style (its padding and height) comes with the theme.
		InvalidateLayout();
	}

	protected override void OnScopedThemeChanged() => TextChanged();

	void TextChanged()
	{
		_layout = null;
		Invalidate();
	}

	RenderColor ForegroundColor => _textColor?.ToRender() ?? CurrentTheme.OnSurface;

	TextStyle Style => TextStyle.From(_font, ForegroundColor, _characterSpacing);

	/// <summary>The text as drawn: masked for passwords, with the input method's composition at the caret.</summary>
	string DisplayText
	{
		get
		{
			var text = _composition.Length > 0 ? _text[..SelectionStart] + _composition + _text[SelectionEnd..] : _text;
			return _isPassword ? new string('•', text.Length) : text;
		}
	}

	Rect ContentRect
	{
		get
		{
			var padding = EffectivePadding;
			return new(padding.Left, padding.Top, Math.Max(0, Width - padding.HorizontalThickness), Math.Max(0, Height - padding.VerticalThickness));
		}
	}

	TextLayout LayoutFor(double width)
	{
		if (_layout is not null && _layoutWidth.Equals(width))
			return _layout;
		_layoutWidth = width;
		return _layout = new TextLayout(DisplayText, Style, new TextLayoutOptions
		{
			MaxWidth = _isMultiline ? (float)width : float.PositiveInfinity,
			LineBreakMode = _isMultiline ? LineBreakMode.WordWrap : LineBreakMode.NoWrap,
			Alignment = _horizontalAlignment,
			IsRightToLeft = IsRightToLeft,
			// Text being typed never reflows earlier lines (Android's EditText breaks simply too).
			BreakStrategy = TextBreakStrategy.Simple,
		});
	}

	TextLayout CurrentLayout => LayoutFor(ContentRect.Width);

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		var padding = EffectivePadding;
		var contentWidth = widthConstraint - padding.HorizontalThickness;
		var text = new TextLayout(DisplayText, Style, new TextLayoutOptions
		{
			MaxWidth = _isMultiline ? (float)contentWidth : float.PositiveInfinity,
			LineBreakMode = _isMultiline ? LineBreakMode.WordWrap : LineBreakMode.NoWrap,
			BreakStrategy = TextBreakStrategy.Simple,
		});
		var placeholder = new TextLayout(_placeholder, Style, new TextLayoutOptions { MaxWidth = _isMultiline ? (float)contentWidth : float.PositiveInfinity, BreakStrategy = TextBreakStrategy.Simple });
		var oneLine = new TextLayout("Xg", Style, new TextLayoutOptions()).Size.Height;
		var width = Math.Max(Math.Max(text.Size.Width, placeholder.Size.Width), 100) + padding.HorizontalThickness + 2;
		var height = Math.Max(_isMultiline ? Math.Max(text.Size.Height, placeholder.Size.Height) : oneLine, oneLine) + padding.VerticalThickness;
		var minHeight = _showFrame && FrameStyle.MinHeight > 0 ? FrameStyle.MinHeight : CurrentTheme.ControlHeight;
		return new Size(width, Math.Max(height, minHeight));
	}

	protected override void OnSizeChanged()
	{
		base.OnSizeChanged();
		_layout = null;
		EnsureCaretVisible();
	}

	// ── Drawing ─────────────────────────────────────────────────────────────

	double TextTop(TextLayout layout)
	{
		var content = ContentRect;
		if (_isMultiline)
			return content.Top - _scrollY;
		return _verticalAlignment switch
		{
			TextAlignment.Start => content.Top,
			TextAlignment.End => content.Bottom - layout.Size.Height,
			_ => content.Top + (content.Height - layout.Size.Height) / 2,
		};
	}

	protected override void DrawBackground(ImpellerCanvas canvas)
	{
		var frame = FrameStyle;
		if (!_showFrame || !frame.FillsField)
			base.DrawBackground(canvas);
		if (!_showFrame)
			return;
		var size = new Size(Width, Height);
		frame.Draw(canvas, size, Background, active: IsFocused, hovered: IsPointerOver, IsRightToLeft, CurrentTheme);
		frame.DrawSearchIcon(canvas, size, IsRightToLeft, IsEffectivelyEnabled ? 1f : CurrentTheme.DisabledOpacity, CurrentTheme);
	}

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		var theme = CurrentTheme;
		var content = ContentRect;
		var layout = CurrentLayout;
		var opacity = IsEffectivelyEnabled ? 1f : theme.DisabledOpacity;
		var top = (float)TextTop(layout);
		var left = (float)(content.Left - _scrollX);
		var boxWidth = (float)content.Width;

		var save = canvas.Save();
		var padding = EffectivePadding;
		canvas.ClipRect(new RenderRect((float)content.Left - 1, (float)padding.Top / 2, (float)content.Right + 1, (float)(Height - padding.Bottom / 2)));

		if (_text.Length == 0 && _composition.Length == 0 && _placeholder.Length > 0)
		{
			var color = _placeholderColor?.ToRender() ?? theme.OnSurfaceMuted;
			var placeholder = new TextLayout(_placeholder, Style with { Color = color }, new TextLayoutOptions
			{
				MaxWidth = _isMultiline ? boxWidth : float.PositiveInfinity,
				LineBreakMode = _isMultiline ? LineBreakMode.WordWrap : LineBreakMode.TailTruncation,
				Alignment = _horizontalAlignment,
				IsRightToLeft = IsRightToLeft,
				BreakStrategy = TextBreakStrategy.Simple,
			});
			placeholder.Draw(canvas, (float)content.Left, (float)TextTop(placeholder), boxWidth, opacity);
		}

		if (IsFocused && HasSelection && _composition.Length == 0)
		{
			var selection = new RenderPaint { Color = theme.Primary.WithOpacity(0.3) };
			foreach (var rect in layout.SelectionRects(SelectionStart, SelectionEnd, boxWidth))
				canvas.DrawRect(new RenderRect(left + (float)rect.Left, top + (float)rect.Top, left + (float)rect.Right, top + (float)rect.Bottom), selection);
		}

		layout.Draw(canvas, left, top, boxWidth, opacity);

		if (_composition.Length > 0)
		{
			var underline = new RenderPaint { IsAntialias = true, Color = ForegroundColor, StrokeWidth = 1 };
			foreach (var rect in layout.SelectionRects(SelectionStart, SelectionStart + _composition.Length, boxWidth))
			{
				var y = top + (float)rect.Bottom - 2;
				canvas.DrawLine(left + (float)rect.Left, y, left + (float)rect.Right, y, underline);
			}
		}

		if (IsFocused && _caretVisible && !_isReadOnly)
		{
			var caretIndex = _composition.Length > 0 ? SelectionStart + _compositionCursor : _caret;
			var caret = layout.CaretBounds(caretIndex, boxWidth);
			var paint = new RenderPaint { IsAntialias = true, Color = theme.Primary };
			canvas.DrawRect(new RenderRect(left + (float)caret.X - 0.75f, top + (float)caret.Y + 1, left + (float)caret.X + 0.75f, top + (float)caret.Bottom - 1), paint);
		}

		canvas.RestoreToCount(save);
	}

	// ── Caret, selection and scrolling ──────────────────────────────────────

	void Select(int anchor, int caret)
	{
		anchor = Math.Clamp(anchor, 0, _text.Length);
		caret = Math.Clamp(caret, 0, _text.Length);
		if (_anchor == anchor && _caret == caret)
			return;
		_anchor = anchor;
		_caret = caret;
		ResetBlink();
		EnsureCaretVisible();
		SelectionChanged?.Invoke(this, EventArgs.Empty);
		Root?.UpdateTextInputState();
		Invalidate();
	}

	void MoveCaret(int index, bool extend) => Select(extend ? _anchor : index, index);

	void EnsureCaretVisible()
	{
		if (Width <= 0)
			return;
		var content = ContentRect;
		var layout = CurrentLayout;
		var caret = layout.CaretBounds(_caret, (float)content.Width);
		if (_isMultiline)
		{
			_scrollX = 0;
			var maxScroll = Math.Max(0, layout.Size.Height - content.Height);
			if (caret.Top < _scrollY)
				_scrollY = caret.Top;
			else if (caret.Bottom > _scrollY + content.Height)
				_scrollY = caret.Bottom - content.Height;
			_scrollY = Math.Clamp(_scrollY, 0, maxScroll);
		}
		else
		{
			var overflow = layout.Size.Width - content.Width;
			if (overflow <= 0)
			{
				_scrollX = 0;
				return;
			}
			if (caret.X < _scrollX)
				_scrollX = caret.X;
			else if (caret.X > _scrollX + content.Width - 1)
				_scrollX = caret.X - content.Width + 1;
			_scrollX = Math.Clamp(_scrollX, 0, overflow + 1);
		}
		Invalidate();
	}

	public override Rect? TextInputCaretBounds
	{
		get
		{
			var content = ContentRect;
			var layout = CurrentLayout;
			var caret = layout.CaretBounds(_caret, (float)content.Width);
			return new Rect(content.Left - _scrollX + caret.X, TextTop(layout) + caret.Y, 1, caret.Height);
		}
	}

	public ImpellerTextInputState GetTextInputState(Rect caretInWindow)
		=> new(caretInWindow, Keyboard, _isMultiline, _isPassword, _isPassword ? "" : _text, SelectionStart, SelectionLength)
		{
			IsTextPredictionEnabled = IsTextPredictionEnabled,
			IsSpellCheckEnabled = IsSpellCheckEnabled,
			ReturnType = _returnType,
		};

	// ── Input methods that edit the text around the caret (IImpellerTextEditingClient) ──

	string IImpellerTextEditingClient.EditingText
	{
		get
		{
			var text = _composition.Length > 0 ? _text[..SelectionStart] + _composition + _text[SelectionEnd..] : _text;
			return _isPassword ? new string('•', text.Length) : text;
		}
	}

	(int Start, int Length) IImpellerTextEditingClient.EditingSelection
		=> _composition.Length > 0
			? (SelectionStart + _compositionCursor, Math.Min(_compositionSelectionLength, _composition.Length - _compositionCursor))
			: (SelectionStart, SelectionLength);

	(int Start, int Length)? IImpellerTextEditingClient.EditingMarkedRange
		=> _composition.Length > 0 ? (SelectionStart, _composition.Length) : null;

	void IImpellerTextEditingClient.SetEditingSelection(int start, int length)
	{
		length = Math.Max(0, length);
		if (_composition.Length > 0)
		{
			var markedStart = SelectionStart;
			if (start >= markedStart && start + length <= markedStart + _composition.Length)
			{
				_compositionCursor = start - markedStart;
				_compositionSelectionLength = length;
				ResetBlink();
				Invalidate();
				Root?.UpdateTextInputState();
				return;
			}
			// The composition becomes text where it is: the document's offsets stay where they were.
			CommitComposition();
		}
		start = Math.Clamp(start, 0, _text.Length);
		Select(start, Math.Clamp(start + length, start, _text.Length));
		_coalesceTyping = false;
	}

	void IImpellerTextEditingClient.ReplaceEditingText(int start, int length, string text)
	{
		if (_isReadOnly)
			return;
		CommitComposition();
		text ??= "";
		if (!_isMultiline)
			text = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
		start = Math.Clamp(start, 0, _text.Length);
		var end = Math.Clamp(start + Math.Max(0, length), start, _text.Length);
		var room = _maxLength - (_text.Length - (end - start));
		if (room < text.Length)
			text = text[..Math.Max(0, room)];
		if (text.Length == 0 && end == start)
			return;
		Replace(start, end, text, coalesce: false);
	}

	void IImpellerTextEditingClient.SetEditingMarkedText(string text, int selectionStart, int selectionLength)
	{
		if (_isReadOnly)
			return;
		text ??= "";
		if (!_isMultiline)
			text = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
		_composition = text;
		_compositionCursor = Math.Clamp(selectionStart, 0, text.Length);
		_compositionSelectionLength = Math.Clamp(selectionLength, 0, text.Length - _compositionCursor);
		TextChanged();
		ResetBlink();
		Root?.UpdateTextInputState();
	}

	void IImpellerTextEditingClient.UnmarkEditingText() => CommitComposition();

	/// <summary>Types the composition as it stands (focus moving, a tap, the input method committing it).</summary>
	void CommitComposition()
	{
		if (_composition.Length == 0)
			return;
		var text = _composition;
		OnTextInput(text);
	}

	Rect[] IImpellerTextEditingClient.GetEditingRangeRects(int start, int length)
	{
		if (Width <= 0)
			return [];
		var content = ContentRect;
		var layout = CurrentLayout;
		var documentLength = _composition.Length > 0 ? _text.Length - SelectionLength + _composition.Length : _text.Length;
		start = Math.Clamp(start, 0, documentLength);
		var end = Math.Clamp(start + Math.Max(0, length), start, documentLength);
		var top = TextTop(layout);
		var boxWidth = (float)content.Width;
		var rects = end > start ? layout.SelectionRects(start, end, boxWidth).ToList() : [layout.CaretBounds(start, boxWidth)];
		return rects.Select(r =>
		{
			var origin = ToRoot(new Point(content.Left - _scrollX + r.Left, top + r.Top));
			return new Rect(origin.X, origin.Y, Math.Max(end > start ? 0 : 1, r.Width), r.Height);
		}).ToArray();
	}

	int IImpellerTextEditingClient.GetEditingOffsetAt(Point windowPoint)
	{
		if (Width <= 0)
			return -1;
		var content = ContentRect;
		var layout = CurrentLayout;
		var point = FromRoot(windowPoint);
		var local = new Point(point.X - content.Left + _scrollX, point.Y - TextTop(layout));
		var documentLength = _composition.Length > 0 ? _text.Length - SelectionLength + _composition.Length : _text.Length;
		return Math.Clamp(layout.IndexAt(local, (float)content.Width), 0, documentLength);
	}

	// ── Assistive technology (IImpellerSemanticText) ───────────────────────────

	/// <summary>A screen reader's activation (double tap, VO-Space): focus the field with the caret at the end, as native fields do.</summary>
	protected internal override bool OnSemanticAction(ImpellerSemanticAction action)
	{
		if (action != ImpellerSemanticAction.Activate || Root is not { } root || !IsFocusable)
			return false;
		root.Focus(this);
		if (!IsFocused)
			return false;
		Select(_text.Length, _text.Length);
		return true;
	}

	Rect? IImpellerSemanticText.GetSemanticRangeBounds(int start, int length)
	{
		if (Width <= 0 || _composition.Length > 0)
			return null;
		var content = ContentRect;
		var layout = CurrentLayout;
		var boxWidth = (float)content.Width;
		start = Math.Clamp(start, 0, _text.Length);
		var end = Math.Clamp(start + Math.Max(0, length), start, _text.Length);
		var rects = end > start
			? layout.SelectionRects(start, end, boxWidth).ToList()
			: [layout.CaretBounds(start, boxWidth)];
		if (rects.Count == 0)
			return null;
		var left = rects.Min(r => r.Left);
		var top = rects.Min(r => r.Top);
		var right = rects.Max(r => r.Right);
		var bottom = rects.Max(r => r.Bottom);
		var origin = ToRoot(new Point(content.Left - _scrollX + left, TextTop(layout) + top));
		return new Rect(origin.X, origin.Y, Math.Max(1, right - left), bottom - top);
	}

	int IImpellerSemanticText.GetSemanticLine(int index)
		=> _isMultiline ? CurrentLayout.LineIndexOf(Math.Clamp(index, 0, _text.Length)) : 0;

	(int Start, int Length) IImpellerSemanticText.GetSemanticLineRange(int line)
	{
		var lines = CurrentLayout.Lines;
		if (!_isMultiline || lines.Count == 0)
			return (0, _text.Length);
		var l = lines[Math.Clamp(line, 0, lines.Count - 1)];
		var start = Math.Clamp(l.Start, 0, _text.Length);
		return (start, Math.Clamp(l.End, start, _text.Length) - start);
	}

	string IImpellerSemanticText.SemanticTextValue => _isPassword ? new string('•', _text.Length) : _text;

	int IImpellerSemanticText.SemanticLineCount => _isMultiline ? Math.Max(1, CurrentLayout.Lines.Count) : 1;

	Rect[] IImpellerSemanticText.GetRangeRects(int start, int length)
	{
		if (Width <= 0 || _composition.Length > 0)
			return [];
		var content = ContentRect;
		var layout = CurrentLayout;
		start = Math.Clamp(start, 0, _text.Length);
		var end = Math.Clamp(start + Math.Max(0, length), start, _text.Length);
		var top = TextTop(layout);
		var rects = end > start ? layout.SelectionRects(start, end, (float)content.Width).ToList() : [layout.CaretBounds(start, (float)content.Width)];
		return rects.Select(r =>
		{
			var origin = ToRoot(new Point(content.Left - _scrollX + r.Left, top + r.Top));
			return new Rect(origin.X, origin.Y, Math.Max(1, r.Width), r.Height);
		}).ToArray();
	}

	int IImpellerSemanticText.GetOffsetAtPoint(Point windowPoint) => Width <= 0 ? -1 : IndexAt(FromRoot(windowPoint));

	(int Start, int Length) IImpellerSemanticText.VisibleRange
	{
		get
		{
			if (Width <= 0 || _text.Length == 0)
				return (0, _text.Length);
			var content = ContentRect;
			var first = IndexAt(new Point(content.Left + 1, content.Top + 1));
			var last = IndexAt(new Point(content.Right - 1, content.Bottom - 1));
			return (Math.Min(first, last), Math.Abs(last - first) + (last >= _text.Length ? 0 : 1));
		}
	}

	int IndexAt(Point point)
	{
		var content = ContentRect;
		var layout = CurrentLayout;
		var local = new Point(point.X - content.Left + _scrollX, point.Y - TextTop(layout));
		return Math.Clamp(layout.IndexAt(local, (float)content.Width), 0, _text.Length);
	}

	// ── Focus and caret blink ───────────────────────────────────────────────

	protected override void OnFocusChanged(bool focused)
	{
		if (focused)
		{
			_caretVisible = true;
			StartBlink();
		}
		else
		{
			StopBlink();
			if (_composition.Length > 0)
			{
				_composition = "";
				TextChanged();
			}
			_selectingWords = false;
		}
		_coalesceTyping = false;
		Invalidate();
	}

	void StartBlink()
	{
		StopBlink();
		var dispatcher = Dispatcher.GetForCurrentThread();
		if (dispatcher is null)
			return;
		_blink = dispatcher.CreateTimer();
		_blink.Interval = TimeSpan.FromMilliseconds(530);
		_blink.Tick += (_, _) =>
		{
			_caretVisible = !_caretVisible;
			Invalidate();
		};
		_blink.Start();
	}

	void StopBlink()
	{
		_blink?.Stop();
		_blink = null;
	}

	void ResetBlink()
	{
		_caretVisible = true;
		if (_blink is not null)
		{
			_blink.Stop();
			_blink.Start();
		}
	}

	protected override void OnDetached()
	{
		StopBlink();
		base.OnDetached();
	}

	// ── Pointer ─────────────────────────────────────────────────────────────

	public override bool HandlesPointerNatively => true;

	bool _selectingLines;
	bool _dragged;
	Point _pressPosition;

	protected override void OnPointerPressed(ImpellerPointerEventArgs e)
	{
		e.Handled = true;
		if (e.Buttons == ImpellerPointerButtons.Secondary)
			return;
		var index = IndexAt(e.Position);
		_selectingWords = false;
		_selectingLines = false;
		_pressPosition = e.Position;
		_dragged = false;
		switch (e.ClickCount)
		{
			case 2:
				var (start, end) = WordAt(index);
				Select(start, end);
				_selectingWords = true;
				break;
			case >= 3:
				var (lineStart, lineEnd) = _isMultiline ? LineAt(index) : (0, _text.Length);
				Select(lineStart, lineEnd);
				_selectingLines = true;
				break;
			default:
				MoveCaret(index, e.Modifiers.HasFlag(ImpellerKeyModifiers.Shift));
				break;
		}
		_coalesceTyping = false;
	}

	protected override void OnPointerMoved(ImpellerPointerEventArgs e)
	{
		if (!IsPressed && e.Buttons == ImpellerPointerButtons.None)
			return;
		// A click's own jitter (and the move a click sends) isn't a drag: it would collapse a word or line selection.
		var dx = e.Position.X - _pressPosition.X;
		var dy = e.Position.Y - _pressPosition.Y;
		_dragged |= dx * dx + dy * dy >= 9;
		if (!_dragged)
			return;
		var index = IndexAt(e.Position);
		if (_selectingLines)
		{
			var (lineStart, lineEnd) = _isMultiline ? LineAt(index) : (0, _text.Length);
			var (anchorStart, anchorEnd) = _isMultiline ? LineAt(_anchor) : (0, _text.Length);
			Select(index < _anchor ? anchorEnd : anchorStart, index < _anchor ? lineStart : lineEnd);
		}
		else if (_selectingWords)
		{
			var (start, end) = WordAt(index);
			var (anchorStart, anchorEnd) = WordAt(_anchor);
			Select(index < _anchor ? anchorEnd : anchorStart, index < _anchor ? start : end);
		}
		else
		{
			MoveCaret(index, extend: true);
		}
	}

	protected override void OnPointerWheel(ImpellerPointerEventArgs e)
	{
		if (!_isMultiline)
			return;
		var layout = CurrentLayout;
		var maxScroll = Math.Max(0, layout.Size.Height - ContentRect.Height);
		if (maxScroll <= 0)
			return;
		var scroll = Math.Clamp(_scrollY + e.WheelDelta.Y, 0, maxScroll);
		if (scroll != _scrollY)
		{
			_scrollY = scroll;
			e.Handled = true;
			Invalidate();
		}
	}

	// ── Keyboard ────────────────────────────────────────────────────────────

	protected override void OnKeyDown(ImpellerKeyEventArgs e)
	{
		var shift = e.Shift;
		var command = e.Command;
		var word = e.WordModifier;
		var apple = OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || ImpellerPlatform.IsApple;

		if (command && !e.Modifiers.HasFlag(ImpellerKeyModifiers.Alt))
		{
			switch (e.Key.ToLowerInvariant())
			{
				case "a":
					Select(0, _text.Length);
					e.Handled = true;
					return;
				case "c":
					Copy();
					e.Handled = true;
					return;
				case "x":
					Cut();
					e.Handled = true;
					return;
				case "v":
					if (Root?.Host.Clipboard is IBrowserClipboard)
						return; // The browser pastes into its text input; the text arrives as text input.
					_ = PasteAsync();
					e.Handled = true;
					return;
				case "z":
					if (shift)
						Redo();
					else
						Undo();
					e.Handled = true;
					return;
				case "y" when !apple:
					Redo();
					e.Handled = true;
					return;
			}
		}

		switch (e.Key)
		{
			case "ArrowLeft":
			case "ArrowRight":
			{
				// Left and right move as drawn (visually, as AppKit and browsers do): across a right-to-left run the
				// caret still goes the way the arrow points. Words and line ends follow the line's direction.
				var right = e.Key == "ArrowRight";
				var forward = right != CaretLineIsRightToLeft();
				if (HasSelection && !shift)
					MoveCaret(forward ? SelectionEnd : SelectionStart, false);
				else if (apple && command)
					MoveCaret(forward ? LineAt(_caret).End : LineAt(_caret).Start, shift);
				else if (word)
					MoveCaret(forward ? NextWord(_caret) : PreviousWord(_caret), shift);
				else
					MoveCaret(CurrentLayout.MoveVisually(_caret, right ? 1 : -1), shift);
				break;
			}
			case "ArrowUp":
				if (!_isMultiline || (apple && command))
					MoveCaret(0, shift);
				else
					MoveCaret(VerticalMove(-1), shift);
				break;
			case "ArrowDown":
				if (!_isMultiline || (apple && command))
					MoveCaret(_text.Length, shift);
				else
					MoveCaret(VerticalMove(1), shift);
				break;
			case "Home":
				MoveCaret(command || !_isMultiline ? 0 : LineAt(_caret).Start, shift);
				break;
			case "End":
				MoveCaret(command || !_isMultiline ? _text.Length : LineAt(_caret).End, shift);
				break;
			case "Backspace":
				if (_isReadOnly)
					return;
				if (HasSelection)
					Replace(SelectionStart, SelectionEnd, "", coalesce: false);
				else if (_caret > 0)
					Replace(word ? PreviousWord(_caret) : apple && command ? LineAt(_caret).Start : PreviousCharacter(_caret), _caret, "", coalesce: false);
				break;
			case "Delete":
				if (_isReadOnly)
					return;
				if (HasSelection)
					Replace(SelectionStart, SelectionEnd, "", coalesce: false);
				else if (_caret < _text.Length)
					Replace(_caret, word ? NextWord(_caret) : NextCharacter(_caret), "", coalesce: false);
				break;
			case "Enter":
				if (_isMultiline && !_isReadOnly)
					InsertText("\n");
				else if (!_isMultiline)
				{
					Completed?.Invoke(this, EventArgs.Empty);
					if (_returnType == ReturnType.Next && IsFocused)
						Root?.FocusNextTextField(this);
				}
				break;
			default:
				return;
		}
		e.Handled = true;
	}

	protected internal override void OnTextInput(string text)
	{
		if (_isReadOnly)
			return;
		if (_composition.Length > 0)
		{
			_composition = "";
			_layout = null;
		}
		if (!_isMultiline)
			text = text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
		InsertText(text);
	}

	protected internal override void OnCompositionChanged(string text, int cursor)
	{
		if (_isReadOnly)
			return;
		_composition = text;
		_compositionCursor = Math.Clamp(cursor, 0, text.Length);
		_compositionSelectionLength = 0;
		TextChanged();
		Root?.UpdateTextInputState();
	}

	// ── Editing ─────────────────────────────────────────────────────────────

	void InsertText(string text)
	{
		var room = _maxLength - (_text.Length - SelectionLength);
		if (room <= 0)
			return;
		if (text.Length > room)
			text = text[..room];
		Replace(SelectionStart, SelectionEnd, text, coalesce: text.Length == 1 && !char.IsWhiteSpace(text[0]));
	}

	void Replace(int start, int end, string text, bool coalesce)
	{
		if (!coalesce || !_coalesceTyping)
		{
			_undo.Add((_text, _caret));
			if (_undo.Count > 100)
				_undo.RemoveAt(0);
		}
		_redo.Clear();
		_coalesceTyping = coalesce;
		SetTextFromEdit(_text[..start] + text + _text[end..], start + text.Length);
	}

	void SetTextFromEdit(string text, int caret)
	{
		_text = text;
		_anchor = _caret = Math.Clamp(caret, 0, _text.Length);
		TextChanged();
		ResetBlink();
		EnsureCaretVisible();
		TextEdited?.Invoke(this, _text);
		SelectionChanged?.Invoke(this, EventArgs.Empty);
		Root?.UpdateTextInputState();
		if (_isMultiline)
			InvalidateLayout();
	}

	void Undo()
	{
		if (_undo.Count == 0 || _isReadOnly)
			return;
		_redo.Add((_text, _caret));
		var (text, caret) = _undo[^1];
		_undo.RemoveAt(_undo.Count - 1);
		_coalesceTyping = false;
		SetTextFromEdit(text, caret);
	}

	void Redo()
	{
		if (_redo.Count == 0 || _isReadOnly)
			return;
		_undo.Add((_text, _caret));
		var (text, caret) = _redo[^1];
		_redo.RemoveAt(_redo.Count - 1);
		_coalesceTyping = false;
		SetTextFromEdit(text, caret);
	}

	void Copy()
	{
		if (!HasSelection || _isPassword)
			return;
		_ = Root?.Host.Clipboard.SetTextAsync(_text[SelectionStart..SelectionEnd]);
	}

	void Cut()
	{
		if (!HasSelection || _isPassword || _isReadOnly)
			return;
		Copy();
		Replace(SelectionStart, SelectionEnd, "", coalesce: false);
	}

	async Task PasteAsync()
	{
		if (_isReadOnly || Root?.Host.Clipboard is not { } clipboard)
			return;
		var text = await clipboard.GetTextAsync();
		if (!string.IsNullOrEmpty(text))
			OnTextInput(text);
	}

	// ── Text navigation ─────────────────────────────────────────────────────

	// One grapheme cluster: an emoji ZWJ sequence, a flag, or a letter and its marks go as one.
	int PreviousCharacter(int index) => TextBoundaries.PreviousGrapheme(_text, index);

	int NextCharacter(int index) => TextBoundaries.NextGrapheme(_text, index);

	bool CaretLineIsRightToLeft()
	{
		var layout = CurrentLayout;
		return layout.Lines[layout.LineIndexOf(_caret)].IsRightToLeft;
	}

	static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '\'';

	int PreviousWord(int index)
	{
		var i = Math.Min(index, _text.Length);
		while (i > 0 && !IsWordChar(_text[i - 1]))
			i--;
		while (i > 0 && IsWordChar(_text[i - 1]))
			i--;
		return i;
	}

	int NextWord(int index)
	{
		var i = Math.Max(index, 0);
		while (i < _text.Length && !IsWordChar(_text[i]))
			i++;
		while (i < _text.Length && IsWordChar(_text[i]))
			i++;
		return i;
	}

	(int Start, int End) WordAt(int index)
	{
		if (_text.Length == 0 || _isPassword)
			return (0, _text.Length);
		index = Math.Clamp(index, 0, _text.Length);
		var probe = index < _text.Length ? index : index - 1;
		var wordy = IsWordChar(_text[probe]);
		var start = probe;
		while (start > 0 && IsWordChar(_text[start - 1]) == wordy && !char.IsWhiteSpace(_text[start - 1]) == !char.IsWhiteSpace(_text[probe]))
			start--;
		var end = probe + 1;
		while (end < _text.Length && IsWordChar(_text[end]) == wordy && !char.IsWhiteSpace(_text[end]) == !char.IsWhiteSpace(_text[probe]))
			end++;
		return (start, end);
	}

	/// <summary>The visual line around <paramref name="index"/>, without its trailing line break.</summary>
	(int Start, int End) LineAt(int index)
	{
		var layout = CurrentLayout;
		var line = layout.Lines[layout.LineIndexOf(index)];
		var end = line.End;
		while (end > line.Start && end <= _text.Length && (_text[end - 1] == '\n' || _text[end - 1] == '\r'))
			end--;
		return (line.Start, Math.Min(end, _text.Length));
	}

	int VerticalMove(int direction)
	{
		var layout = CurrentLayout;
		var content = ContentRect;
		var lineIndex = layout.LineIndexOf(_caret);
		var target = lineIndex + direction;
		if (target < 0)
			return 0;
		if (target >= layout.Lines.Count)
			return _text.Length;
		var caret = layout.CaretBounds(_caret, (float)content.Width);
		var line = layout.Lines[target];
		return Math.Clamp(layout.IndexAt(new Point(caret.X, line.Top + line.Height / 2), (float)content.Width), 0, _text.Length);
	}
}

/// <summary>
/// A clipboard where the platform's own paste delivers the text (the browser pastes into the host's hidden text input),
/// so text fields leave Ctrl/⌘+V to it instead of reading the clipboard themselves.
/// </summary>
public interface IBrowserClipboard : IImpellerClipboard
{
}

/// <summary>Which MAUI field a <see cref="ImpellerTextBoxView"/> draws, choosing its frame in <see cref="ImpellerControlStyle"/>.</summary>
public enum ImpellerTextFieldKind
{
	/// <summary>An Entry (and the prompt dialog's field): <see cref="ImpellerControlStyle.EntryFrame"/>.</summary>
	Entry,
	/// <summary>An Editor: <see cref="ImpellerControlStyle.EditorFrame"/>.</summary>
	Editor,
	/// <summary>A SearchBar: <see cref="ImpellerControlStyle.SearchBarFrame"/>.</summary>
	SearchBar,
}
