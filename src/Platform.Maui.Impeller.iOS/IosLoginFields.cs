using System.Globalization;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Platform.Impeller.iOS;

/// <summary>
/// The keyboard's responder while a login form's field is focused (the root tells them apart:
/// <see cref="ImpellerTextContentKind"/>): two hidden UITextFields, a username field and a password field, side by side as
/// iOS's Password AutoFill looks for them. UIKit offers saved credentials (and strong passwords) only to its own text
/// fields, never to a custom UITextInput view like <see cref="ImpellerKeyInputView"/>, so these take the keyboard instead.
/// </summary>
/// <remarks>
/// They show nothing (clear text, caret and background) and let touches through to the scene. Their text is the
/// keyboard's input, forwarded and cleared at once: one character is typing, a whole value is AutoFill (or a QuickType
/// suggestion), which replaces the text of the field it went into. Filling a login fills both: what the field that
/// isn't focused gets goes to the field beside the focused one (<see cref="ImpellerRoot.OnAutofill"/>). Backspace, Return
/// and hardware keys go to the scene as the key input view sends them.
/// </remarks>
sealed class IosLoginFields
{
	readonly IosImpellerWindowHost _host;
	readonly UIView _parent;

	public IosLoginFields(IosImpellerWindowHost host, UIView parent)
	{
		_host = host;
		_parent = parent;
		Username = new ImpellerLoginField(this) { TextContentType = UITextContentType.Username };
		Password = new ImpellerLoginField(this) { TextContentType = UITextContentType.Password, SecureTextEntry = true };
	}

	public ImpellerLoginField Username { get; }

	public ImpellerLoginField Password { get; }

	ImpellerLoginField? _focused;

	internal ImpellerRoot? Root => _host.Root;

	/// <summary>Whether one of the fields has the keyboard.</summary>
	public bool IsEditing => Username.IsFirstResponder || Password.IsFirstResponder;

	/// <summary>
	/// Takes the keyboard for a login form's field (true), or gives it up for any other (false: the key input view
	/// takes it). <paramref name="caret"/> is the caret in the parent view.
	/// </summary>
	public bool Show(ImpellerTextInputState state, CGRect caret)
	{
		if (state.ContentKind == ImpellerTextContentKind.Text)
		{
			Hide();
			return false;
		}
		var focused = state.ContentKind == ImpellerTextContentKind.Username ? Username : Password;
		var partner = focused == Username ? Password : Username;
		Password.TextContentType = state.ContentKind == ImpellerTextContentKind.NewPassword ? UITextContentType.NewPassword : UITextContentType.Password;
		Username.KeyboardType = state.Keyboard == Keyboard.Email ? UIKeyboardType.EmailAddress : UIKeyboardType.Default;
		focused.ReturnKeyType = ReturnKeyType(state.ReturnType);
		partner.ReturnKeyType = UIReturnKeyType.Default;

		// Real sizes in the window: the username above the password, the focused one at the caret.
		var height = (nfloat)Math.Max(30, (double)caret.Height);
		var width = (nfloat)Math.Max(120, (double)(_parent.Bounds.Width - caret.X - 8));
		var frame = new CGRect(caret.X, caret.Y, width, height);
		focused.Frame = frame;
		partner.Frame = focused == Username ? frame with { Y = frame.Y + height } : frame with { Y = frame.Y - height };
		foreach (var field in new[] { Username, Password }.Where(f => f.Superview != _parent))
			_parent.AddSubview(field);
		_focused = focused;
		if (!focused.IsFirstResponder)
			focused.BecomeFirstResponder();
		return true;
	}

	/// <summary>No login field is focused: give up the keyboard and leave the view (AutoFill looks only at fields there).</summary>
	public void Hide()
	{
		_focused = null;
		foreach (var field in new[] { Username, Password }.Where(f => f.Superview is not null))
		{
			if (field.IsFirstResponder)
				field.ResignFirstResponder();
			field.RemoveFromSuperview();
		}
	}

	static UIReturnKeyType ReturnKeyType(ReturnType returnType) => returnType switch
	{
		ReturnType.Go => UIReturnKeyType.Go,
		ReturnType.Next => UIReturnKeyType.Next,
		ReturnType.Search => UIReturnKeyType.Search,
		ReturnType.Send => UIReturnKeyType.Send,
		_ => UIReturnKeyType.Done,
	};

	/// <summary>The keyboard put text in a field: typing (one character in the focused field) or a fill.</summary>
	internal void OnText(ImpellerLoginField field, string text)
	{
		if (Root is not { } root)
			return;
		if (field == _focused && new StringInfo(text).LengthInTextElements == 1)
			root.OnTextInput(text);
		else
			root.OnAutofill(KindOf(field), text);
	}

	ImpellerTextContentKind KindOf(ImpellerLoginField field)
		=> field == Username ? ImpellerTextContentKind.Username
			: Password.TextContentType == UITextContentType.NewPassword ? ImpellerTextContentKind.NewPassword
			: ImpellerTextContentKind.Password;

	internal void OnBackspace()
	{
		if (Root is not { } root)
			return;
		root.OnKeyDown("Backspace", ImpellerKeyModifiers.None);
		root.OnKeyUp("Backspace", ImpellerKeyModifiers.None);
	}

	/// <summary>
	/// The return key: Enter to the field (Completed, ReturnCommand, Next's move to the next field); a Done-like key
	/// then ends editing unless focus moved, as on a native iOS Entry.
	/// </summary>
	internal void OnReturn()
	{
		if (Root is not { } root)
			return;
		var field = root.FocusedView;
		root.OnKeyDown("Enter", ImpellerKeyModifiers.None);
		root.OnKeyUp("Enter", ImpellerKeyModifiers.None);
		if (field is not null && root.FocusedView == field)
			root.Focus(null);
	}
}

/// <summary>One of <see cref="IosLoginFields"/>: a UITextField that shows nothing and hands its input to the scene.</summary>
sealed class ImpellerLoginField : UITextField
{
	readonly IosLoginFields _owner;
	NSObject? _changed;

	public ImpellerLoginField(IosLoginFields owner)
	{
		_owner = owner;
		BorderStyle = UITextBorderStyle.None;
		TextColor = UIColor.Clear;
		TintColor = UIColor.Clear;
		BackgroundColor = UIColor.Clear;
		AutocorrectionType = UITextAutocorrectionType.No;
		SpellCheckingType = UITextSpellCheckingType.No;
		AutocapitalizationType = UITextAutocapitalizationType.None;
		// The scene's own accessibility tree has the field; this is only the keyboard's.
		IsAccessibilityElement = false;
		AccessibilityElementsHidden = true;
		ShouldReturn = _ =>
		{
			_owner.OnReturn();
			return false;
		};
		// Typing raises EditingChanged; AutoFill may set the text without it, which the notification still reports.
		AddTarget((_, _) => Forward(), UIControlEvent.EditingChanged);
		_changed = UITextField.Notifications.ObserveTextFieldTextDidChange(this, (_, _) => Forward());
	}

	void Forward()
	{
		// An input method composing (marked text) commits first.
		if (MarkedTextRange is not null)
			return;
		var text = Text ?? "";
		if (text.Length == 0)
			return;
		Text = "";
		_owner.OnText(this, text);
	}

	public override void DeleteBackward()
	{
		if (string.IsNullOrEmpty(Text))
			_owner.OnBackspace();
		else
			base.DeleteBackward();
	}

	/// <summary>Touches go to the scene beneath.</summary>
	public override UIView? HitTest(CGPoint point, UIEvent? uievent) => null;

	public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
	{
		// The scene gets hardware keys first (arrows, Backspace, shortcuts); what it leaves is typed here.
		if (!IosKeys.Down(_owner.Root, presses))
			base.PressesBegan(presses, evt);
	}

	public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
	{
		IosKeys.Up(_owner.Root, presses);
		base.PressesEnded(presses, evt);
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_changed?.Dispose();
			_changed = null;
		}
		base.Dispose(disposing);
	}
}
