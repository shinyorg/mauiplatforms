using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Drawn;

/// <summary>
/// A whole control, written once: its layout, drawing, pointer and keyboard input, focus and accessibility. The backend
/// adapter's handler hosts it in a node of the backend's own tree, which still applies the view's common properties
/// (background, opacity, transforms, clip, shadow, visibility, gesture recognizers, semantic description).
/// </summary>
/// <remarks>
/// Use it for a view type you don't own (a third-party control with only native handlers), registered with
/// <see cref="DrawnHostingExtensions.AddDrawnRenderer{TView}"/>. For a new control, subclass <see cref="DrawnView"/>
/// instead: it is a renderer and a MAUI view in one.
/// A renderer can host MAUI views as its content (<see cref="SetContent"/>): a control composed of ScrollViews,
/// CollectionViews and layouts the backend already draws.
/// </remarks>
public abstract class DrawnRenderer : DrawnDecorator
{
	IView? _content;
	bool _contentIsLogicalChild;
	bool _handlesInput;
	bool _isFocusable;
	DrawnCursor _cursor;
	DrawnSemanticRole _role;

	// ── Content ───────────────────────────────────────────────────────────

	/// <summary>The MAUI view hosted inside the control (drawn by the backend between <see cref="DrawnDecorator.Draw"/> and <see cref="DrawOverlay"/>).</summary>
	public IView? Content => _content;

	/// <summary>
	/// Hosts <paramref name="content"/> inside the control, replacing the previous content. As a logical child (the
	/// default) it inherits the control's resources, styles, visibility and binding context as a template's root does;
	/// pass false for a view that already has a parent (a ContentView's own Content).
	/// </summary>
	protected void SetContent(IView? content, bool isLogicalChild = true)
	{
		if (ReferenceEquals(content, _content))
			return;

		var owner = HostOrNull is not null ? VirtualView as Element : null;
		if (_content is Element old && _contentIsLogicalChild && owner is not null)
			owner.RemoveLogicalChild(old);

		_content = content;
		_contentIsLogicalChild = isLogicalChild;

		if (content is Element added && isLogicalChild && owner is not null)
			owner.AddLogicalChild(added);

		(HostOrNull as IDrawnNodeSync)?.SyncContent();
		InvalidateMeasure();
	}

	internal void DetachContent()
	{
		if (_content is Element old && _contentIsLogicalChild && VirtualView is Element owner)
			owner.RemoveLogicalChild(old);
		_content = null;
	}

	// ── Layout ────────────────────────────────────────────────────────────

	/// <summary>
	/// The control's natural size for the constraints (which may be infinite). The adapter then applies the view's
	/// WidthRequest/HeightRequest and minimum/maximum sizes. The default measures a cross-platform layout (a
	/// ContentView, a Layout) as such, else the content, else nothing.
	/// </summary>
	public virtual Size Measure(double widthConstraint, double heightConstraint)
	{
		if (VirtualView is ICrossPlatformLayout layout)
			return layout.CrossPlatformMeasure(widthConstraint, heightConstraint);
		return _content?.Measure(widthConstraint, heightConstraint) ?? Size.Zero;
	}

	/// <summary>Places the content in the control's bounds (origin 0,0). The default fills them.</summary>
	public virtual void Arrange(Rect bounds)
	{
		if (VirtualView is ICrossPlatformLayout layout)
		{
			layout.CrossPlatformArrange(bounds);
			return;
		}
		if (_content is null)
			return;
		_content.Measure(bounds.Width, bounds.Height);
		_content.Arrange(bounds);
	}

	/// <summary>Asks the layout to measure the control again.</summary>
	public void InvalidateMeasure() => HostOrNull?.InvalidateMeasure();

	// ── Input ─────────────────────────────────────────────────────────────

	/// <summary>True when the control takes pointer presses itself (else they fall through to what is under it).</summary>
	public bool HandlesInput
	{
		get => _handlesInput;
		set { _handlesInput = value; Sync(); }
	}

	/// <summary>True when the control can take the keyboard focus (Tab reaches it; a press focuses it).</summary>
	public bool IsFocusable
	{
		get => _isFocusable;
		set { _isFocusable = value; Sync(); }
	}

	/// <summary>The mouse cursor over the control.</summary>
	public DrawnCursor Cursor
	{
		get => _cursor;
		set { _cursor = value; Sync(); }
	}

	/// <summary>True when the control edits text: the host then shows the on-screen keyboard and sends it <see cref="OnTextInput"/>.</summary>
	public virtual bool AcceptsTextInput => false;

	/// <summary>Where the caret is (control coordinates), for the input method's candidate window.</summary>
	public virtual Rect? TextInputCaretBounds => null;

	public virtual void OnPointerPressed(DrawnPointerEventArgs e) { }
	public virtual void OnPointerMoved(DrawnPointerEventArgs e) { }
	public virtual void OnPointerReleased(DrawnPointerEventArgs e) { }
	public virtual void OnPointerCanceled(DrawnPointerEventArgs e) { }
	public virtual void OnPointerEntered(DrawnPointerEventArgs e) { }
	public virtual void OnPointerExited(DrawnPointerEventArgs e) { }
	public virtual void OnPointerWheel(DrawnPointerEventArgs e) { }
	public virtual void OnKeyDown(DrawnKeyEventArgs e) { }
	public virtual void OnKeyUp(DrawnKeyEventArgs e) { }

	/// <summary>Text typed while the control has the focus, after the input method composed it.</summary>
	public virtual void OnTextInput(string text) { }

	public virtual void OnFocusChanged(bool focused) { }

	// ── Accessibility ─────────────────────────────────────────────────────

	/// <summary>What the control is to a screen reader. Its description and hint are the view's SemanticProperties.</summary>
	public DrawnSemanticRole SemanticRole
	{
		get => _role;
		set { _role = value; Sync(); }
	}

	/// <summary>The control's spoken text when it has no description (a label's text).</summary>
	public virtual string? SemanticText => null;

	/// <summary>The control's value ("50%", "3 of 5").</summary>
	public virtual string? SemanticValue => null;

	/// <summary>The checked state of a check box or switch, else null.</summary>
	public virtual bool? SemanticChecked => null;

	/// <summary>Performs a screen reader's action; true when the control did.</summary>
	public virtual bool OnSemanticAction(DrawnSemanticAction action) => false;

	void Sync() => (HostOrNull as IDrawnNodeSync)?.SyncState();
}

/// <summary>What an adapter's node does when the renderer's state changes. Implemented by the backend adapters.</summary>
internal interface IDrawnNodeSync
{
	/// <summary>Input, focus, cursor or semantic state changed.</summary>
	void SyncState();

	/// <summary><see cref="DrawnRenderer.Content"/> changed.</summary>
	void SyncContent();
}
