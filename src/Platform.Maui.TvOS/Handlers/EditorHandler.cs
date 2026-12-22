using CoreGraphics;
using Foundation;
using Microsoft.Maui.Handlers;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>
/// Multi-line text on tvOS, where UITextView can't be edited: the text shows on a focusable platter (wrapping over as
/// many lines as the editor is tall), and Select opens the TV keyboard on it, as for a text field. The keyboard edits
/// a single line (it has no return key): text set from code shows its line breaks, but editing turns them into spaces.
/// </summary>
public class TvOSEditorView : TvOSControlView
{
    protected TvOSEditorView(ObjCRuntime.NativeHandle handle) : base(handle) { }

    static readonly UIEdgeInsets Inset = new(18, 24, 18, 24);
    const double MinimumHeight = 120;

    readonly UILabel _label = new() { Lines = 0, LineBreakMode = UILineBreakMode.WordWrap };
    string? _text;
    string? _placeholder;
    UIColor? _textColor;
    UIColor? _placeholderColor;

    public TvOSEditorView()
    {
        // the field the keyboard edits: in the hierarchy (a responder needs a window), but never seen or focused
        Field = new KeyboardField { Alpha = 0, Frame = new CGRect(0, 0, 1, 1) };
        AddSubview(Field);
        AddSubview(_label);
        Font = UIFont.SystemFontOfSize(29);
        LayoutContent = bounds => _label.Frame = LabelFrame(bounds);
        MeasureContent = Measure;
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    /// <summary>The hidden field the TV keyboard edits.</summary>
    public UITextField Field { get; } = null!;

    public UIFont Font
    {
        get => _label.Font;
        set { _label.Font = value; Field.Font = value; SetNeedsLayout(); }
    }

    public string? Text
    {
        get => _text;
        set { _text = value; Field.Text = value; Update(); }
    }

    public string? Placeholder
    {
        get => _placeholder;
        set { _placeholder = value; Field.Placeholder = value; Update(); }
    }

    public UIColor? TextColor
    {
        get => _textColor;
        set { _textColor = value; Foreground = value ?? UIColor.White; Update(); }
    }

    public UIColor? PlaceholderColor
    {
        get => _placeholderColor;
        set { _placeholderColor = value; Update(); }
    }

    public UITextAlignment TextAlignment
    {
        get => _label.TextAlignment;
        set => _label.TextAlignment = value;
    }

    /// <summary>Where the text sits when the editor is taller than it: top (the default), center or bottom.</summary>
    public TextAlignment VerticalTextAlignment { get; set; } = Microsoft.Maui.TextAlignment.Start;

    /// <summary>A text field only the keyboard uses: the focus engine never lands on it (the editor is the focus stop).</summary>
    sealed class KeyboardField : UITextField
    {
        public override bool CanBecomeFocused => false;
    }

    /// <summary>Opens the TV keyboard on the text.</summary>
    public bool BeginEditing() => Field.BecomeFirstResponder();

    protected override void ApplyColors(bool focused)
    {
        base.ApplyColors(focused);
        Update();
    }

    void Update()
    {
        var empty = string.IsNullOrEmpty(_text);
        _label.Text = empty ? _placeholder : _text;
        var color = CurrentForeground;
        _label.TextColor = empty
            ? (_placeholderColor ?? color.ColorWithAlpha(0.5f))
            : color;
        AccessibilityValue = _text;
        AccessibilityLabel = _placeholder;
        SetNeedsLayout();
    }

    CGSize Measure(CGSize available)
    {
        var width = available.Width >= nfloat.MaxValue / 2 ? 600 : (double)available.Width;
        var text = _label.SizeThatFits(new CGSize(Math.Max(1, width - Inset.Left - Inset.Right), nfloat.MaxValue));
        return new CGSize(width, Math.Max(MinimumHeight, Math.Ceiling(text.Height + Inset.Top + Inset.Bottom)));
    }

    CGRect LabelFrame(CGRect bounds)
    {
        var inner = new CGRect(Inset.Left, Inset.Top, bounds.Width - Inset.Left - Inset.Right, bounds.Height - Inset.Top - Inset.Bottom);
        var height = Math.Min((double)inner.Height, (double)_label.SizeThatFits(new CGSize(inner.Width, nfloat.MaxValue)).Height);
        var y = VerticalTextAlignment switch
        {
            Microsoft.Maui.TextAlignment.Center => inner.Y + (inner.Height - height) / 2,
            Microsoft.Maui.TextAlignment.End => inner.Bottom - height,
            _ => inner.Y,
        };
        return new CGRect(inner.X, y, inner.Width, height);
    }
}

public partial class EditorHandler : TvOSViewHandler<IEditor, TvOSEditorView>
{
    public static readonly IPropertyMapper<IEditor, EditorHandler> Mapper =
        new PropertyMapper<IEditor, EditorHandler>(ViewMapper)
        {
            [nameof(ITextInput.Text)] = MapText,
            [nameof(ITextStyle.TextColor)] = MapTextColor,
            [nameof(ITextStyle.Font)] = MapFont,
            [nameof(IPlaceholder.Placeholder)] = MapPlaceholder,
            [nameof(IPlaceholder.PlaceholderColor)] = MapPlaceholderColor,
            [nameof(ITextInput.IsReadOnly)] = MapIsReadOnly,
            [nameof(ITextInput.MaxLength)] = MapMaxLength,
            [nameof(ITextAlignment.HorizontalTextAlignment)] = MapHorizontalTextAlignment,
            [nameof(ITextAlignment.VerticalTextAlignment)] = MapVerticalTextAlignment,
            [nameof(ITextInput.Keyboard)] = MapKeyboard,
            [nameof(IView.Background)] = MapBackground,
        };

    bool _updating;

    public EditorHandler() : base(Mapper)
    {
    }

    protected override TvOSEditorView CreatePlatformView() => new();

    protected override void ConnectHandler(TvOSEditorView platformView)
    {
        base.ConnectHandler(platformView);
        platformView.Activated += OnActivated;
        platformView.Field.EditingChanged += OnEditingChanged;
        platformView.Field.EditingDidBegin += OnEditingDidBegin;
        platformView.Field.EditingDidEnd += OnEditingDidEnd;
        platformView.Field.ShouldChangeCharacters = OnShouldChangeCharacters;
        platformView.FocusChanged = focused => UpdateFocusVisualState((Microsoft.Maui.Controls.VisualElement)VirtualView, focused);
    }

    protected override void DisconnectHandler(TvOSEditorView platformView)
    {
        platformView.Activated -= OnActivated;
        platformView.Field.EditingChanged -= OnEditingChanged;
        platformView.Field.EditingDidBegin -= OnEditingDidBegin;
        platformView.Field.EditingDidEnd -= OnEditingDidEnd;
        platformView.Field.ShouldChangeCharacters = null;
        platformView.FocusChanged = null;
        base.DisconnectHandler(platformView);
    }

    void OnActivated(object? sender, EventArgs e)
    {
        if (VirtualView is { IsReadOnly: false })
            PlatformView.BeginEditing();
    }

    // IsFocused means "has the keyboard", as for Entry: from the moment the TV keyboard opens until it closes
    void OnEditingDidBegin(object? sender, EventArgs e)
    {
        if (VirtualView != null)
            VirtualView.IsFocused = true;
    }

    void OnEditingDidEnd(object? sender, EventArgs e)
    {
        if (VirtualView == null)
            return;
        VirtualView.IsFocused = false;
        VirtualView.Completed();
    }

    void OnEditingChanged(object? sender, EventArgs e)
    {
        if (_updating || VirtualView == null)
            return;
        _updating = true;
        try
        {
            var text = PlatformView.Field.Text ?? string.Empty;
            VirtualView.Text = text;
            if (PlatformView.Text != text)
                PlatformView.Text = text;
            VirtualView.InvalidateMeasure();
        }
        finally
        {
            _updating = false;
        }
    }

    bool OnShouldChangeCharacters(UITextField field, NSRange range, string replacement)
    {
        var max = VirtualView?.MaxLength ?? -1;
        if (max < 0)
            return true;
        var length = (field.Text?.Length ?? 0) - (int)range.Length + replacement.Length;
        return length <= max;
    }

    public static void MapText(EditorHandler handler, IEditor editor)
    {
        if (handler._updating)
            return;
        handler.PlatformView.Text = editor.Text;
        editor.InvalidateMeasure();
    }

    public static void MapTextColor(EditorHandler handler, IEditor editor)
    {
        handler.PlatformView.TextColor = editor.TextColor?.ToPlatformColor();
    }

    public static void MapFont(EditorHandler handler, IEditor editor)
    {
        handler.PlatformView.Font = editor.Font.ToUIFont(29);
        editor.InvalidateMeasure();
    }

    public static void MapPlaceholder(EditorHandler handler, IEditor editor)
    {
        handler.PlatformView.Placeholder = editor.Placeholder;
        editor.InvalidateMeasure();
    }

    public static void MapPlaceholderColor(EditorHandler handler, IEditor editor)
    {
        handler.PlatformView.PlaceholderColor = editor.PlaceholderColor?.ToPlatformColor();
    }

    public static void MapIsReadOnly(EditorHandler handler, IEditor editor)
    {
        // a read-only editor still takes the focus (it may scroll into view and be read by VoiceOver), but Select does nothing
        handler.PlatformView.Alpha = editor.IsReadOnly ? 0.75f : 1f;
    }

    public static void MapMaxLength(EditorHandler handler, IEditor editor)
    {
        var text = editor.Text ?? string.Empty;
        if (editor.MaxLength >= 0 && text.Length > editor.MaxLength)
            editor.Text = text[..editor.MaxLength];
    }

    public static void MapHorizontalTextAlignment(EditorHandler handler, IEditor editor)
    {
        handler.PlatformView.TextAlignment = editor.HorizontalTextAlignment switch
        {
            TextAlignment.Center => UITextAlignment.Center,
            TextAlignment.End => UITextAlignment.Right,
            _ => UITextAlignment.Left,
        };
    }

    public static void MapVerticalTextAlignment(EditorHandler handler, IEditor editor)
    {
        handler.PlatformView.VerticalTextAlignment = editor.VerticalTextAlignment;
        handler.PlatformView.SetNeedsLayout();
    }

    public static void MapKeyboard(EditorHandler handler, IEditor editor)
    {
        var field = handler.PlatformView.Field;
        field.KeyboardType = editor.Keyboard == Keyboard.Email ? UIKeyboardType.EmailAddress
            : editor.Keyboard == Keyboard.Url ? UIKeyboardType.Url
            : editor.Keyboard == Keyboard.Numeric ? UIKeyboardType.NumbersAndPunctuation
            : UIKeyboardType.Default;
        field.AutocapitalizationType = editor.Keyboard == Keyboard.Email || editor.Keyboard == Keyboard.Url
            ? UITextAutocapitalizationType.None
            : UITextAutocapitalizationType.Sentences;
    }

    public static void MapBackground(EditorHandler handler, IEditor editor)
    {
        handler.PlatformView.Platter = editor.Background is Graphics.SolidPaint { Color: { } color }
            ? color.ToPlatformColor()
            : TvOSControlView.DefaultPlatter;
    }
}
