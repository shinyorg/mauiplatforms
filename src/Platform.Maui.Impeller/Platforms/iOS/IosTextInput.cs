using System.Runtime.InteropServices;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform.Impeller.iOS;

/// <summary>
/// The responder the on-screen keyboard types into while a drawn text field is focused. It is the field's UITextInput:
/// UIKit reads the text around the caret through it and edits it directly, which is what autocorrection, predictive
/// text, automatic capitalization, dictation, the input methods that compose text (marked text: Chinese, Japanese,
/// Korean keyboards), the space bar's caret trackpad and the keyboard's caret rects need. The field's document comes
/// from the focused view's <see cref="IImpellerTextEditingClient"/>, read live, never a snapshot. Hardware keys are offered
/// to the scene first, as on the Mac, and typed by UIKit only when nothing handled them.
/// </summary>
/// <remarks>
/// <para>
/// The protocols and their members are declared explicitly ([Adopts], [Export]): implementing the managed protocol
/// interfaces alone registered them only with the simulator's dynamic registrar. On a device (static registrar) the
/// class didn't conform and had no insertText:, deleteBackward or hasText, so the keyboard came up for the traits but
/// the first key press found no responder method and the keyboard went away.
/// </para>
/// <para>
/// Changes that don't come from UIKit (a tap moving the caret, a hardware key, the app setting Text) are reported to
/// the input delegate, so the keyboard drops its suggestions and re-reads the text (shift state, corrections).
/// Rects are in this view's superview, the Metal view the scene draws into (<c>textInputView</c>).
/// </para>
/// </remarks>
[Adopts("UIKeyInput")]
[Adopts("UITextInput")]
sealed class ImpellerKeyInputView : UIView
{
	readonly IosImpellerWindowHost _host;
	ImpellerTextInputState? _state;
	(UIKeyboardType, bool, UIReturnKeyType, UITextAutocapitalizationType, UITextAutocorrectionType, UITextSpellCheckingType, ImpellerTextContentKind) _appliedTraits;
	NSObject? _inputDelegate;
	NSObject? _tokenizer;
	NSDictionary? _markedTextStyle;

	// What the keyboard was last told (or learned by its own edits): a difference after a change from elsewhere is
	// reported to the input delegate.
	object? _syncedEditor;
	string _syncedText = "";
	(int Start, int Length) _syncedSelection;
	// Inside a call from UIKit: its own edits aren't reported back to it.
	int _uikitCalls;

	public ImpellerKeyInputView(IosImpellerWindowHost host) => _host = host;

	public ImpellerTextInputState? State
	{
		get => _state;
		set
		{
			_state = value;
			SyncKeyboard();
		}
	}

	/// <summary>The focused field's editing document; null while no field is focused.</summary>
	IImpellerTextEditingClient? Editor => _state is null ? null : _host.Root?.FocusedView as IImpellerTextEditingClient;

	string Document => Editor?.EditingText ?? "";

	/// <summary>Whether the focused field wants another keyboard than the one showing (reloadInputViews applies it).</summary>
	public bool TraitsChanged => _appliedTraits != CurrentTraits;

	(UIKeyboardType, bool, UIReturnKeyType, UITextAutocapitalizationType, UITextAutocorrectionType, UITextSpellCheckingType, ImpellerTextContentKind) CurrentTraits
		=> (KeyboardType, SecureTextEntry, ReturnKeyType, AutocapitalizationType, AutocorrectionType, SpellCheckingType, ContentKind);

	public override bool CanBecomeFirstResponder => _state is not null;

	public override bool BecomeFirstResponder()
	{
		_appliedTraits = CurrentTraits;
		return base.BecomeFirstResponder();
	}

	public override void ReloadInputViews()
	{
		_appliedTraits = CurrentTraits;
		base.ReloadInputViews();
	}

	UIToolbar? _doneBar;

	/// <summary>
	/// The number and phone pads have no return key: a Done bar above them ends editing, as MAUI's iOS Entry does
	/// (MauiDoneAccessoryView).
	/// </summary>
	public override UIView? InputAccessoryView
	{
		get
		{
			if (_state is { IsMultiline: true } || KeyboardType is not (UIKeyboardType.DecimalPad or UIKeyboardType.PhonePad or UIKeyboardType.NumberPad))
				return null;
			if (_doneBar is null)
			{
				_doneBar = new UIToolbar(new CGRect(0, 0, 320, 44));
				_doneBar.SetItems(
				[
					new UIBarButtonItem(UIBarButtonSystemItem.FlexibleSpace),
					new UIBarButtonItem(UIBarButtonSystemItem.Done, (_, _) => InsertText("\n")),
				], false);
				_doneBar.SizeToFit();
			}
			return _doneBar;
		}
	}

	// ── Telling the keyboard about changes it didn't make ───────────────────

	/// <summary>
	/// Called with every state the field reports. A change UIKit didn't make itself is passed on to the input delegate
	/// (text or selection will/did change), so the keyboard drops stale suggestions and re-reads the text.
	/// </summary>
	void SyncKeyboard()
	{
		var editor = Editor;
		var text = editor?.EditingText ?? "";
		var selection = editor?.EditingSelection ?? (0, 0);
		var textChanged = !ReferenceEquals(editor, _syncedEditor) || text != _syncedText;
		var selectionChanged = selection != _syncedSelection;
		_syncedEditor = editor;
		_syncedText = text;
		_syncedSelection = selection;
		if (_uikitCalls > 0 || _inputDelegate is null || !IsFirstResponder)
			return;
		if (textChanged)
		{
			SendDelegate(TextWillChangeSelector);
			SendDelegate(TextDidChangeSelector);
		}
		else if (selectionChanged)
		{
			SendDelegate(SelectionWillChangeSelector);
			SendDelegate(SelectionDidChangeSelector);
		}
	}

	static readonly Selector TextWillChangeSelector = new("textWillChange:");
	static readonly Selector TextDidChangeSelector = new("textDidChange:");
	static readonly Selector SelectionWillChangeSelector = new("selectionWillChange:");
	static readonly Selector SelectionDidChangeSelector = new("selectionDidChange:");

	// The input delegate is UIKit's own object: its methods are sent as messages (no managed wrapper type needed).
	[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
	static extern void SendIntPtr(IntPtr receiver, IntPtr selector, IntPtr argument);

	void SendDelegate(Selector selector)
	{
		if (_inputDelegate is { } inputDelegate && inputDelegate.RespondsToSelector(selector))
			SendIntPtr(inputDelegate.Handle, selector.Handle, Handle);
	}

	/// <summary>Runs an edit UIKit asked for: the scene's resulting state isn't reported back to UIKit as a change.</summary>
	void FromUIKit(Action<IImpellerTextEditingClient> edit)
	{
		if (Editor is not { } editor)
			return;
		_uikitCalls++;
		try
		{
			edit(editor);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("text input", ex);
		}
		finally
		{
			_uikitCalls--;
			// Whatever the edit led to is what UIKit now knows.
			_syncedEditor = Editor;
			_syncedText = Document;
			_syncedSelection = Editor?.EditingSelection ?? (0, 0);
		}
	}

	/// <summary>A touch is about to reach the scene: the composition becomes text first, as in a native text view.</summary>
	internal void CommitMarkedText()
	{
		if (Editor is { EditingMarkedRange: not null } editor)
		{
			editor.UnmarkEditingText();
			SyncKeyboard();
		}
	}

	// ── UIKeyInput ──────────────────────────────────────────────────────────

	[Export("hasText")]
	public bool HasText => Document.Length > 0;

	/// <summary>Runs before typed text or a backspace is applied (the window hides its edit menu).</summary>
	internal Action? BeforeEdit { get; set; }

	[Export("insertText:")]
	public void InsertText(string text)
	{
		BeforeEdit?.Invoke();
		if (_host.Root is not { } root)
			return;
		if (text == "\n")
		{
			var field = root.FocusedView;
			var multiline = _state is { IsMultiline: true };
			_uikitCalls++;
			try
			{
				// Return commits a composition first, as on a native field.
				Editor?.UnmarkEditingText();
				if (!root.OnKeyDown("Enter", ImpellerKeyModifiers.None) && multiline)
					root.OnTextInput(text);
				root.OnKeyUp("Enter", ImpellerKeyModifiers.None);
			}
			finally
			{
				_uikitCalls--;
			}
			SyncKeyboard();
			// The Done key of a single-line field ends editing, as on a native iOS Entry: Completed has fired, and the
			// keyboard goes away unless the app moved focus elsewhere from Completed.
			if (!multiline && field is not null && root.FocusedView == field)
				root.Focus(null);
			return;
		}
		if (IsAutofilledPassword(text))
		{
			FromUIKit(_ => root.OnAutofill(ContentKind, text));
			return;
		}
		// Text typed over marked text replaces it: the composition stands in for the selection, which the text replaces.
		FromUIKit(_ => root.OnTextInput(text));
	}

	[Export("deleteBackward")]
	public void DeleteBackward()
	{
		BeforeEdit?.Invoke();
		if (_host.Root is not { } root)
			return;
		FromUIKit(_ =>
		{
			root.OnKeyDown("Backspace", ImpellerKeyModifiers.None);
			root.OnKeyUp("Backspace", ImpellerKeyModifiers.None);
		});
	}

	// ── UITextInput: the document ───────────────────────────────────────────

	[Export("textInRange:")]
	public string? TextInRange(UITextRange range)
	{
		var text = Document;
		var (start, end) = RangeBounds(range, text.Length);
		return text[start..end];
	}

	[Export("replaceRange:withText:")]
	public void ReplaceText(UITextRange range, string text)
	{
		BeforeEdit?.Invoke();
		var (start, end) = RangeBounds(range, Document.Length);
		FromUIKit(editor => editor.ReplaceEditingText(start, end - start, text ?? ""));
	}

	[Export("shouldChangeTextInRange:replacementText:")]
	public bool ShouldChangeTextInRange(UITextRange range, string replacementText) => _state is not null;

	[Export("selectedTextRange")]
	public UITextRange? SelectedTextRange
	{
		get
		{
			if (Editor is not { } editor)
				return null;
			var (start, length) = editor.EditingSelection;
			return new ImpellerTextRange(start, start + length);
		}
		[Export("setSelectedTextRange:")]
		set
		{
			if (value is null)
				return;
			var (start, end) = RangeBounds(value, Document.Length);
			FromUIKit(editor => editor.SetEditingSelection(start, end - start));
		}
	}

	[Export("markedTextRange")]
	public UITextRange? MarkedTextRange
		=> Editor?.EditingMarkedRange is { } marked ? new ImpellerTextRange(marked.Start, marked.Start + marked.Length) : null;

	[Export("markedTextStyle")]
	public NSDictionary? MarkedTextStyle
	{
		get => _markedTextStyle;
		[Export("setMarkedTextStyle:")]
		set => _markedTextStyle = value;
	}

	[Export("setMarkedText:selectedRange:")]
	public void SetMarkedText(string? markedText, NSRange selectedRange)
	{
		BeforeEdit?.Invoke();
		var text = markedText ?? "";
		var start = selectedRange.Location == NSRange.NotFound ? text.Length : (int)Math.Clamp(selectedRange.Location, 0, text.Length);
		var length = (int)Math.Clamp(selectedRange.Length, 0, text.Length - start);
		FromUIKit(editor => editor.SetEditingMarkedText(text, start, length));
	}

	[Export("unmarkText")]
	public void UnmarkText() => FromUIKit(editor => editor.UnmarkEditingText());

	[Export("beginningOfDocument")]
	public UITextPosition BeginningOfDocument => new ImpellerTextPosition(0);

	[Export("endOfDocument")]
	public UITextPosition EndOfDocument => new ImpellerTextPosition(Document.Length);

	[Export("textRangeFromPosition:toPosition:")]
	public UITextRange? GetTextRange(UITextPosition fromPosition, UITextPosition toPosition)
	{
		var length = Document.Length;
		var a = Index(fromPosition, length);
		var b = Index(toPosition, length);
		return new ImpellerTextRange(Math.Min(a, b), Math.Max(a, b));
	}

	[Export("positionFromPosition:offset:")]
	public UITextPosition? GetPosition(UITextPosition fromPosition, nint offset)
	{
		var length = Document.Length;
		var index = Index(fromPosition, length) + (long)offset;
		return index < 0 || index > length ? null : new ImpellerTextPosition((int)index);
	}

	[Export("positionFromPosition:inDirection:offset:")]
	public UITextPosition? GetPosition(UITextPosition fromPosition, UITextLayoutDirection inDirection, nint offset)
	{
		var length = Document.Length;
		var index = Index(fromPosition, length);
		switch (inDirection)
		{
			case UITextLayoutDirection.Left:
				return new ImpellerTextPosition((int)Math.Max(0, index - (long)offset));
			case UITextLayoutDirection.Right:
				return new ImpellerTextPosition((int)Math.Min(length, index + (long)offset));
			default:
				// Up and down: the caret's rect moved by whole lines, then the offset nearest that point.
				if (Editor is not { } editor)
					return new ImpellerTextPosition(index);
				var rects = editor.GetEditingRangeRects(index, 0);
				if (rects.Length == 0)
					return new ImpellerTextPosition(index);
				var caret = rects[0];
				var lines = inDirection == UITextLayoutDirection.Up ? -(double)offset : offset;
				var target = new Point(caret.X, caret.Center.Y + lines * caret.Height);
				var found = editor.GetEditingOffsetAt(target);
				return new ImpellerTextPosition(found < 0 ? index : found);
		}
	}

	[Export("comparePosition:toPosition:")]
	public NSComparisonResult ComparePosition(UITextPosition first, UITextPosition second)
	{
		var a = Index(first, int.MaxValue);
		var b = Index(second, int.MaxValue);
		return a < b ? NSComparisonResult.Ascending : a > b ? NSComparisonResult.Descending : NSComparisonResult.Same;
	}

	[Export("offsetFromPosition:toPosition:")]
	public nint GetOffsetFromPosition(UITextPosition fromPosition, UITextPosition toPosition)
		=> Index(toPosition, int.MaxValue) - Index(fromPosition, int.MaxValue);

	[Export("inputDelegate")]
	public NSObject? WeakInputDelegate
	{
		get => _inputDelegate;
		[Export("setInputDelegate:")]
		set => _inputDelegate = value;
	}

	[Export("tokenizer")]
	public NSObject WeakTokenizer => _tokenizer ??= CreateTokenizer();

	[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
	static extern IntPtr SendIntPtrReturning(IntPtr receiver, IntPtr selector, IntPtr argument);

	[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
	static extern IntPtr SendReturning(IntPtr receiver, IntPtr selector);

	/// <summary>UIKit's string tokenizer over this input (words, sentences, paragraphs for the keyboard).</summary>
	NSObject CreateTokenizer()
	{
		var allocated = SendReturning(Class.GetHandle("UITextInputStringTokenizer"), Selector.GetHandle("alloc"));
		var handle = SendIntPtrReturning(allocated, Selector.GetHandle("initWithTextInput:"), Handle);
		return Runtime.GetNSObject<UITextInputStringTokenizer>(handle, owns: true)!;
	}

	[Export("positionWithinRange:farthestInDirection:")]
	public UITextPosition? GetPositionWithinRange(UITextRange range, UITextLayoutDirection direction)
	{
		var (start, end) = RangeBounds(range, Document.Length);
		return new ImpellerTextPosition(direction is UITextLayoutDirection.Left or UITextLayoutDirection.Up ? start : end);
	}

	[Export("characterRangeByExtendingPosition:inDirection:")]
	public UITextRange? GetCharacterRange(UITextPosition byExtendingPosition, UITextLayoutDirection direction)
	{
		var length = Document.Length;
		var index = Index(byExtendingPosition, length);
		return direction is UITextLayoutDirection.Left or UITextLayoutDirection.Up
			? new ImpellerTextRange(Math.Max(0, index - 1), index)
			: new ImpellerTextRange(index, Math.Min(length, index + 1));
	}

	[Export("baseWritingDirectionForPosition:inDirection:")]
	public NSWritingDirection GetBaseWritingDirection(UITextPosition forPosition, UITextStorageDirection direction)
		=> _host.Root?.FocusedView is { IsRightToLeft: true } ? NSWritingDirection.RightToLeft : NSWritingDirection.LeftToRight;

	[Export("setBaseWritingDirection:forRange:")]
	public void SetBaseWritingDirectionforRange(NSWritingDirection writingDirection, UITextRange range)
	{
		// The field's direction comes from MAUI's FlowDirection.
	}

	// ── UITextInput: geometry ───────────────────────────────────────────────

	/// <summary>The coordinate space of every rect and point below: the Metal view the scene draws into.</summary>
	[Export("textInputView")]
	public UIView TextInputView => Superview ?? this;

	[Export("firstRectForRange:")]
	public CGRect GetFirstRectForRange(UITextRange range)
	{
		var (start, end) = RangeBounds(range, Document.Length);
		return Editor?.GetEditingRangeRects(start, end - start) is [var first, ..] ? ToView(first) : CGRect.Empty;
	}

	[Export("caretRectForPosition:")]
	public CGRect GetCaretRectForPosition(UITextPosition? position)
	{
		var index = Index(position, Document.Length);
		if (Editor?.GetEditingRangeRects(index, 0) is not [var caret, ..])
			return CGRect.Empty;
		var rect = ToView(caret);
		// UIKit's caret width.
		return new CGRect(rect.X - 1, rect.Y, 2, rect.Height);
	}

	[Export("selectionRectsForRange:")]
	public UITextSelectionRect[] GetSelectionRects(UITextRange range)
	{
		var (start, end) = RangeBounds(range, Document.Length);
		if (end <= start || Editor?.GetEditingRangeRects(start, end - start) is not { Length: > 0 } rects)
			return [];
		var rtl = _host.Root?.FocusedView is { IsRightToLeft: true };
		return rects
			.Select((r, i) => new ImpellerTextSelectionRect(ToView(r), i == 0, i == rects.Length - 1, rtl))
			.ToArray<UITextSelectionRect>();
	}

	[Export("closestPositionToPoint:")]
	public UITextPosition? GetClosestPositionToPoint(CGPoint point)
	{
		if (Editor is not { } editor)
			return null;
		var offset = editor.GetEditingOffsetAt(_host.ToScene(ToSuperview(point)));
		return offset < 0 ? null : new ImpellerTextPosition(offset);
	}

	[Export("closestPositionToPoint:withinRange:")]
	public UITextPosition? GetClosestPositionToPoint(CGPoint point, UITextRange withinRange)
	{
		if (GetClosestPositionToPoint(point) is not ImpellerTextPosition position)
			return null;
		var (start, end) = RangeBounds(withinRange, Document.Length);
		return new ImpellerTextPosition(Math.Clamp(position.Index, start, end));
	}

	[Export("characterRangeAtPoint:")]
	public UITextRange? GetCharacterRangeAtPoint(CGPoint point)
	{
		if (GetClosestPositionToPoint(point) is not ImpellerTextPosition position)
			return null;
		var length = Document.Length;
		return position.Index >= length
			? new ImpellerTextRange(Math.Max(0, length - 1), length)
			: new ImpellerTextRange(position.Index, position.Index + 1);
	}

	/// <summary>A rect in the scene's window coordinates, in the Metal view's.</summary>
	CGRect ToView(Rect scene)
	{
		var insets = _host.ContentInsets;
		return new CGRect(scene.X + insets.Left, scene.Y + insets.Top, scene.Width, scene.Height);
	}

	/// <summary>A point in <see cref="TextInputView"/>, in the Metal view (they're the same view unless this one is detached).</summary>
	CGPoint ToSuperview(CGPoint point) => Superview is null ? ConvertPointToView(point, null) : point;

	// ── Positions and ranges ────────────────────────────────────────────────

	static int Index(UITextPosition? position, int length)
		=> position is ImpellerTextPosition p ? Math.Clamp(p.Index, 0, Math.Max(0, length)) : 0;

	static (int Start, int End) RangeBounds(UITextRange? range, int length)
	{
		if (range is not ImpellerTextRange r)
			return (0, 0);
		var start = Math.Clamp(r.StartIndex, 0, length);
		return (start, Math.Clamp(r.EndIndex, start, length));
	}

	// ── UIResponderStandardEditActions ──────────────────────────────────────
	// What the edit menu offers, run as the scene's own shortcuts (the field copies and pastes through the host
	// clipboard, UIPasteboard).

	public override bool CanPerform(Selector action, NSObject? withSender)
	{
		if (_state is not { } state)
			return false;
		return action.Name switch
		{
			"cut:" or "copy:" => state.SelectionLength > 0 && !state.IsPassword,
			"paste:" => UIPasteboard.General.HasStrings,
			"selectAll:" => state.Text.Length > 0 && state.SelectionLength < state.Text.Length,
			_ => false,
		};
	}

	public override void Cut(NSObject? sender) => Shortcut("x");

	public override void Copy(NSObject? sender) => Shortcut("c");

	public override void Paste(NSObject? sender) => Shortcut("v");

	public override void SelectAll(NSObject? sender) => Shortcut("a");

	void Shortcut(string key)
	{
		if (_host.Root is not { } root)
			return;
		root.OnKeyDown(key, ImpellerKeyModifiers.Meta);
		root.OnKeyUp(key, ImpellerKeyModifiers.Meta);
	}

	// ── UITextInputTraits: what keyboard the focused field asks for ──────────

	[Export("keyboardType")]
	public UIKeyboardType KeyboardType
	{
		get
		{
			var keyboard = _state?.Keyboard;
			if (keyboard == Keyboard.Numeric) return UIKeyboardType.DecimalPad;
			if (keyboard == Keyboard.Telephone) return UIKeyboardType.PhonePad;
			if (keyboard == Keyboard.Email) return UIKeyboardType.EmailAddress;
			if (keyboard == Keyboard.Url) return UIKeyboardType.Url;
			return UIKeyboardType.Default;
		}
	}

	[Export("returnKeyType")]
	public UIReturnKeyType ReturnKeyType => _state switch
	{
		{ IsMultiline: true } => UIReturnKeyType.Default,
		{ ReturnType: ReturnType.Go } => UIReturnKeyType.Go,
		{ ReturnType: ReturnType.Next } => UIReturnKeyType.Next,
		{ ReturnType: ReturnType.Search } => UIReturnKeyType.Search,
		{ ReturnType: ReturnType.Send } => UIReturnKeyType.Send,
		_ => UIReturnKeyType.Done,
	};

	[Export("secureTextEntry")]
	public bool SecureTextEntry => _state?.IsPassword == true;

	/// <summary>
	/// A login form's fields as iOS's Password AutoFill knows them (the root tells them apart by the fields around
	/// them): the QuickType bar offers saved credentials for a username or password field, and a strong password for a
	/// new one.
	/// </summary>
	[Export("textContentType")]
	public NSString? TextContentType => ContentKind switch
	{
		ImpellerTextContentKind.Username => UITextContentType.Username,
		ImpellerTextContentKind.Password => UITextContentType.Password,
		ImpellerTextContentKind.NewPassword => UITextContentType.NewPassword,
		_ => null,
	};

	ImpellerTextContentKind ContentKind => _state?.ContentKind ?? ImpellerTextContentKind.Text;

	/// <summary>
	/// AutoFill puts a whole password in at once; typing a password goes a character at a time (password fields get
	/// no predictions or dictation, and pastes come through paste:). A filled password replaces the field's text.
	/// </summary>
	bool IsAutofilledPassword(string text) => text.Length > 1 && ContentKind is ImpellerTextContentKind.Password or ImpellerTextContentKind.NewPassword;

	/// <summary>Whether the keyboard's own words belong here: not for passwords, addresses, numbers, or a plain keyboard.</summary>
	bool WordsKeyboard
	{
		get
		{
			if (_state is not { IsPassword: false } state)
				return false;
			var keyboard = state.Keyboard;
			if (keyboard is CustomKeyboard custom)
				return custom.Flags.HasFlag(KeyboardFlags.Suggestions) || custom.Flags.HasFlag(KeyboardFlags.Spellcheck);
			return keyboard is null || keyboard == Keyboard.Default || keyboard == Keyboard.Chat || keyboard == Keyboard.Text;
		}
	}

	// As MAUI's iOS Entry: IsTextPredictionEnabled turns autocorrection off, IsSpellCheckEnabled spell checking.
	[Export("autocorrectionType")]
	public UITextAutocorrectionType AutocorrectionType
	{
		get
		{
			var suggestions = _state?.Keyboard is CustomKeyboard custom ? custom.Flags.HasFlag(KeyboardFlags.Suggestions) : WordsKeyboard;
			return suggestions && WordsKeyboard && _state is { IsTextPredictionEnabled: true } ? UITextAutocorrectionType.Default : UITextAutocorrectionType.No;
		}
	}

	[Export("spellCheckingType")]
	public UITextSpellCheckingType SpellCheckingType
	{
		get
		{
			var spellcheck = _state?.Keyboard is CustomKeyboard custom ? custom.Flags.HasFlag(KeyboardFlags.Spellcheck) : WordsKeyboard;
			return spellcheck && WordsKeyboard && _state is { IsSpellCheckEnabled: true } ? UITextSpellCheckingType.Default : UITextSpellCheckingType.No;
		}
	}

	[Export("smartQuotesType")]
	public UITextSmartQuotesType SmartQuotesType => WordsKeyboard && _state is { IsTextPredictionEnabled: true } ? UITextSmartQuotesType.Default : UITextSmartQuotesType.No;

	[Export("smartDashesType")]
	public UITextSmartDashesType SmartDashesType => WordsKeyboard && _state is { IsTextPredictionEnabled: true } ? UITextSmartDashesType.Default : UITextSmartDashesType.No;

	// As MAUI's iOS Entry: sentences for the default, chat and text keyboards, none for the others; a custom keyboard
	// says so in its flags.
	[Export("autocapitalizationType")]
	public UITextAutocapitalizationType AutocapitalizationType
	{
		get
		{
			var keyboard = _state?.Keyboard;
			if (keyboard is CustomKeyboard custom)
			{
				if (custom.Flags.HasFlag(KeyboardFlags.CapitalizeCharacter)) return UITextAutocapitalizationType.AllCharacters;
				if (custom.Flags.HasFlag(KeyboardFlags.CapitalizeWord)) return UITextAutocapitalizationType.Words;
				if (custom.Flags.HasFlag(KeyboardFlags.CapitalizeSentence)) return UITextAutocapitalizationType.Sentences;
				return UITextAutocapitalizationType.None;
			}
			return keyboard is null || keyboard == Keyboard.Default || keyboard == Keyboard.Chat || keyboard == Keyboard.Text
				? UITextAutocapitalizationType.Sentences
				: UITextAutocapitalizationType.None;
		}
	}

	// ── Hardware keys ───────────────────────────────────────────────────────

	public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
	{
		if (!IosKeys.Down(_host.Root, presses))
			base.PressesBegan(presses, evt);
		else
			SyncKeyboard();
	}

	public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
	{
		IosKeys.Up(_host.Root, presses);
		base.PressesEnded(presses, evt);
	}
}

/// <summary>A place in the editing document: a UTF-16 offset.</summary>
sealed class ImpellerTextPosition : UITextPosition
{
	public ImpellerTextPosition(int index) => Index = index;

	public int Index { get; }

	public override string ToString() => Index.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>A range of the editing document, start before end.</summary>
sealed class ImpellerTextRange : UITextRange
{
	readonly ImpellerTextPosition _start;
	readonly ImpellerTextPosition _end;

	public ImpellerTextRange(int start, int end)
	{
		_start = new ImpellerTextPosition(Math.Min(start, end));
		_end = new ImpellerTextPosition(Math.Max(start, end));
	}

	public int StartIndex => _start.Index;

	public int EndIndex => _end.Index;

	public override UITextPosition Start => _start;

	public override UITextPosition End => _end;

	public override bool IsEmpty => _start.Index == _end.Index;
}

/// <summary>One line piece of a selection, for the keyboard and the system's selection UI.</summary>
sealed class ImpellerTextSelectionRect : UITextSelectionRect
{
	readonly CGRect _rect;
	readonly bool _containsStart;
	readonly bool _containsEnd;
	readonly bool _rightToLeft;

	public ImpellerTextSelectionRect(CGRect rect, bool containsStart, bool containsEnd, bool rightToLeft)
	{
		_rect = rect;
		_containsStart = containsStart;
		_containsEnd = containsEnd;
		_rightToLeft = rightToLeft;
	}

	public override CGRect Rect => _rect;

	public override NSWritingDirection WritingDirection => _rightToLeft ? NSWritingDirection.RightToLeft : NSWritingDirection.LeftToRight;

	public override bool ContainsStart => _containsStart;

	public override bool ContainsEnd => _containsEnd;

	public override bool IsVertical => false;
}
