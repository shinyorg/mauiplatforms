using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Text;
using MauiControls = Microsoft.Maui.Controls;

namespace Microsoft.Maui.Platform.Impeller.Handlers;

public class LabelHandler : ImpellerViewHandler<ILabel, ImpellerLabelView>, Microsoft.Maui.Handlers.ILabelHandler
{
	object Microsoft.Maui.Handlers.ILabelHandler.PlatformView => PlatformView;

	public static IPropertyMapper<ILabel, LabelHandler> Mapper =
		new PropertyMapper<ILabel, LabelHandler>(ImpellerViewHandler.ViewMapper, MauiMapperChain.Of(Microsoft.Maui.Handlers.LabelHandler.Mapper))
		{
			[nameof(ILabel.Text)] = MapText,
			[nameof(ILabel.TextColor)] = MapText,
			[nameof(ILabel.Font)] = MapText,
			[nameof(ILabel.CharacterSpacing)] = MapText,
			[nameof(ILabel.TextDecorations)] = MapText,
			[nameof(MauiControls.Label.FormattedText)] = MapText,
			[nameof(MauiControls.Label.TextType)] = MapText,
			[nameof(MauiControls.Label.TextTransform)] = MapText,
			[nameof(ILabel.HorizontalTextAlignment)] = MapOptions,
			[nameof(ILabel.LineHeight)] = MapOptions,
			[nameof(MauiControls.Label.MaxLines)] = MapOptions,
			[nameof(MauiControls.Label.LineBreakMode)] = MapOptions,
			[nameof(ILabel.VerticalTextAlignment)] = MapVerticalTextAlignment,
			[nameof(ILabel.Padding)] = MapPadding,
		};

	public LabelHandler() : base(Mapper)
	{
	}

	protected override ImpellerLabelView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerLabelView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.ThemeChanged += OnThemeChanged;
	}

	protected override void DisconnectHandler(ImpellerLabelView platformView)
	{
		platformView.ThemeChanged -= OnThemeChanged;
		base.DisconnectHandler(platformView);
	}

	// Text with no TextColor takes the theme's; its style was built with the old one.
	void OnThemeChanged(object? sender, EventArgs e)
	{
		if (CurrentView is { } label)
			MapText(this, label);
	}

	public static void MapText(LabelHandler handler, ILabel label)
	{
		var color = label.TextColor?.ToRender() ?? ImpellerTheme.Current.OnSurface;
		var style = TextStyle.From(label.Font, color, label.CharacterSpacing, label.TextDecorations);
		// TextTransform, as MAUI's platform handlers apply it: a span's own, else the label's.
		var transform = label is MauiControls.Label { TextTransform: var t } ? t : TextTransform.Default;
		if (label is MauiControls.Label { FormattedText: { Spans.Count: > 0 } formatted })
		{
			var spans = formatted.Spans.Select(span => new TextSpan(MauiControls.Internals.TextTransformUtilities.GetTransformedText(span.Text ?? "", span.TextTransform != TextTransform.Default ? span.TextTransform : transform), style with
			{
				FontFamily = span.FontFamily ?? style.FontFamily,
				FontSize = span.FontSize > 0 ? (float)span.FontSize : style.FontSize,
				FontWeight = span.FontAttributes.HasFlag(MauiControls.FontAttributes.Bold) ? 700 : style.FontWeight,
				Italic = span.FontAttributes.HasFlag(MauiControls.FontAttributes.Italic) || style.Italic,
				Color = span.TextColor?.ToRender() ?? style.Color,
				BackgroundColor = span.BackgroundColor?.ToRender(),
				Decorations = span.TextDecorations != TextDecorations.None ? span.TextDecorations : style.Decorations,
				CharacterSpacing = span.CharacterSpacing != 0 ? (float)span.CharacterSpacing : style.CharacterSpacing,
			})).ToList();
			handler.PlatformView.SetSpans(spans, style);
		}
		else
		{
			var text = label.Text ?? "";
			if (label is MauiControls.Label { TextType: TextType.Html })
				text = StripHtml(text);
			text = MauiControls.Internals.TextTransformUtilities.GetTransformedText(text, transform);
			handler.PlatformView.SetText(text, style);
		}
	}

	// Html text keeps its line breaks and drops the markup until rich HTML rendering lands.
	static string StripHtml(string html)
	{
		var text = System.Text.RegularExpressions.Regex.Replace(html, @"<\s*br\s*/?\s*>|</\s*p\s*>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
		text = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");
		return System.Net.WebUtility.HtmlDecode(text).Trim();
	}

	public static void MapOptions(LabelHandler handler, ILabel label)
	{
		var maxLines = label is MauiControls.Label l ? l.MaxLines : -1;
		var lineBreak = label is MauiControls.Label lb ? lb.LineBreakMode : LineBreakMode.WordWrap;
		handler.PlatformView.Options = new TextLayoutOptions
		{
			Alignment = label.HorizontalTextAlignment,
			LineHeight = (float)Math.Max(0, label.LineHeight),
			MaxLines = maxLines > 0 ? maxLines : 0,
			LineBreakMode = lineBreak,
			IsRightToLeft = handler.PlatformView.IsRightToLeft,
		};
	}

	public static void MapVerticalTextAlignment(LabelHandler handler, ILabel label)
		=> handler.PlatformView.VerticalTextAlignment = label.VerticalTextAlignment;

	public static void MapPadding(LabelHandler handler, ILabel label) => handler.PlatformView.Padding = label.Padding;
}

public class ButtonHandler : ImpellerViewHandler<IButton, ImpellerButtonView>
{
	public static IPropertyMapper<IButton, ButtonHandler> Mapper =
		new PropertyMapper<IButton, ButtonHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(ITextButton.Text)] = MapText,
			[nameof(MauiControls.Button.TextTransform)] = MapText,
			[nameof(ITextStyle.TextColor)] = MapTextColor,
			[nameof(ITextStyle.Font)] = MapFont,
			[nameof(ITextStyle.CharacterSpacing)] = MapCharacterSpacing,
			[nameof(IPadding.Padding)] = MapPadding,
			[nameof(IButtonStroke.CornerRadius)] = MapStroke,
			[nameof(IButtonStroke.StrokeColor)] = MapStroke,
			[nameof(IButtonStroke.StrokeThickness)] = MapStroke,
			[nameof(IImageSourcePart.Source)] = MapImageSource,
			[nameof(MauiControls.Button.LineBreakMode)] = MapLineBreakMode,
		};

	public ButtonHandler() : base(Mapper)
	{
	}

	protected override ImpellerButtonView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerButtonView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Pressed += OnPressed;
		platformView.Released += OnReleased;
		platformView.Clicked += OnClicked;
	}

	protected override void DisconnectHandler(ImpellerButtonView platformView)
	{
		platformView.Pressed -= OnPressed;
		platformView.Released -= OnReleased;
		platformView.Clicked -= OnClicked;
		_imageLoad?.Cancel();
		base.DisconnectHandler(platformView);
	}

	void OnPressed(object? sender, EventArgs e) => CurrentView?.Pressed();
	void OnReleased(object? sender, EventArgs e) => CurrentView?.Released();
	void OnClicked(object? sender, EventArgs e) => CurrentView?.Clicked();

	public static void MapText(ButtonHandler handler, IButton button)
	{
		if (button is not ITextButton text)
			return;
		var value = text.Text ?? "";
		handler.PlatformView.Text = button is MauiControls.Button b ? MauiControls.Internals.TextTransformUtilities.GetTransformedText(value, b.TextTransform) : value;
	}

	public static void MapTextColor(ButtonHandler handler, IButton button)
	{
		if (button is ITextStyle style)
			handler.PlatformView.TextColor = style.TextColor;
	}

	public static void MapFont(ButtonHandler handler, IButton button)
	{
		if (button is ITextStyle style)
			handler.PlatformView.Font = style.Font;
	}

	public static void MapCharacterSpacing(ButtonHandler handler, IButton button)
	{
		if (button is ITextStyle style)
			handler.PlatformView.CharacterSpacing = style.CharacterSpacing;
	}

	public static void MapPadding(ButtonHandler handler, IButton button)
	{
		// MAUI's default button padding is NaN: keep the theme's.
		var p = button.Padding;
		if (!double.IsNaN(p.Left))
			handler.PlatformView.Padding = p;
	}

	public static void MapStroke(ButtonHandler handler, IButton button)
	{
		if (button is not IButtonStroke stroke)
			return;
		handler.PlatformView.CornerRadius = stroke.CornerRadius;
		handler.PlatformView.Stroke = stroke.StrokeColor is null ? null : new SolidPaint(stroke.StrokeColor);
		handler.PlatformView.StrokeThickness = stroke.StrokeThickness;
	}

	public static void MapLineBreakMode(ButtonHandler handler, IButton button)
	{
		if (button is MauiControls.Button b)
			handler.PlatformView.LineBreakMode = b.LineBreakMode;
	}

	CancellationTokenSource? _imageLoad;

	public static void MapImageSource(ButtonHandler handler, IButton button)
	{
		handler._imageLoad?.Cancel();
		if (button is not IImageSourcePart { Source: { } source })
		{
			handler.PlatformView.Image = null;
			return;
		}
		var cts = handler._imageLoad = new CancellationTokenSource();
		_ = LoadAsync();

		async Task LoadAsync()
		{
			var (image, scale) = await ImpellerImages.LoadAsync(source, handler.FontManager, cts.Token);
			if (!cts.IsCancellationRequested)
			{
				handler.PlatformView.ImageScale = scale;
				handler.PlatformView.Image = image;
				handler.InvalidateNativeMeasure();
			}
		}
	}
}

/// <summary>Entry, Editor and SearchBar share the drawn text box.</summary>
public abstract class TextInputHandler<TVirtualView> : ImpellerViewHandler<TVirtualView, ImpellerTextBoxView>
	where TVirtualView : class, IView, ITextInput, ITextStyle, IPlaceholder
{
	public static IPropertyMapper<TVirtualView, TextInputHandler<TVirtualView>> TextMapper =
		new PropertyMapper<TVirtualView, TextInputHandler<TVirtualView>>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(ITextInput.Text)] = (h, v) => h.PlatformView.Text = v.Text ?? "",
			[nameof(ITextStyle.TextColor)] = (h, v) => h.PlatformView.TextColor = v.TextColor,
			[nameof(ITextStyle.Font)] = (h, v) => h.PlatformView.Font = v.Font,
			[nameof(ITextStyle.CharacterSpacing)] = (h, v) => h.PlatformView.CharacterSpacing = v.CharacterSpacing,
			[nameof(IPlaceholder.Placeholder)] = (h, v) => h.PlatformView.Placeholder = v.Placeholder ?? "",
			[nameof(IPlaceholder.PlaceholderColor)] = (h, v) => h.PlatformView.PlaceholderColor = v.PlaceholderColor,
			[nameof(ITextInput.IsReadOnly)] = (h, v) => h.PlatformView.IsReadOnly = v.IsReadOnly,
			[nameof(ITextInput.MaxLength)] = (h, v) => h.PlatformView.MaxLength = v.MaxLength,
			[nameof(ITextInput.Keyboard)] = (h, v) => h.PlatformView.Keyboard = v.Keyboard,
			[nameof(ITextInput.IsTextPredictionEnabled)] = (h, v) => h.PlatformView.IsTextPredictionEnabled = v.IsTextPredictionEnabled,
			[nameof(ITextInput.IsSpellCheckEnabled)] = (h, v) => h.PlatformView.IsSpellCheckEnabled = v.IsSpellCheckEnabled,
			[nameof(ITextInput.CursorPosition)] = (h, v) => h.PlatformView.CursorPosition = v.CursorPosition,
			[nameof(ITextInput.SelectionLength)] = (h, v) => h.PlatformView.SelectionLength = v.SelectionLength,
			[nameof(ITextAlignment.HorizontalTextAlignment)] = MapAlignment,
			[nameof(ITextAlignment.VerticalTextAlignment)] = MapAlignment,
		};

	protected TextInputHandler(IPropertyMapper mapper) : base(mapper)
	{
	}

	protected override void ConnectHandler(ImpellerTextBoxView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.TextEdited += OnTextEdited;
		platformView.SelectionChanged += OnSelectionChanged;
		platformView.Completed += OnCompleted;
	}

	protected override void DisconnectHandler(ImpellerTextBoxView platformView)
	{
		platformView.TextEdited -= OnTextEdited;
		platformView.SelectionChanged -= OnSelectionChanged;
		platformView.Completed -= OnCompleted;
		base.DisconnectHandler(platformView);
	}

	void OnTextEdited(object? sender, string text)
	{
		if (CurrentView is { } view && view.Text != text)
			view.Text = text;
	}

	void OnSelectionChanged(object? sender, EventArgs e)
	{
		if (CurrentView is not { } view)
			return;
		if (view.CursorPosition != PlatformView.CursorPosition)
			view.CursorPosition = PlatformView.CursorPosition;
		if (view.SelectionLength != PlatformView.SelectionLength)
			view.SelectionLength = PlatformView.SelectionLength;
	}

	protected virtual void OnCompleted(object? sender, EventArgs e)
	{
	}

	static void MapAlignment(TextInputHandler<TVirtualView> handler, TVirtualView view)
	{
		if (view is not ITextAlignment alignment)
			return;
		handler.PlatformView.HorizontalTextAlignment = alignment.HorizontalTextAlignment;
		handler.PlatformView.VerticalTextAlignment = alignment.VerticalTextAlignment;
	}
}

public class EntryHandler : TextInputHandler<IEntry>, Microsoft.Maui.Handlers.IEntryHandler
{
	object Microsoft.Maui.Handlers.IEntryHandler.PlatformView => PlatformView;

	public static IPropertyMapper<IEntry, EntryHandler> Mapper =
		new PropertyMapper<IEntry, EntryHandler>(TextMapper, MauiMapperChain.Of(Microsoft.Maui.Handlers.EntryHandler.Mapper))
		{
			[nameof(IEntry.IsPassword)] = (h, v) => h.PlatformView.IsPassword = v.IsPassword,
			[nameof(IEntry.ReturnType)] = (h, v) => h.PlatformView.ReturnType = v.ReturnType,
		};

	public EntryHandler() : base(Mapper)
	{
	}

	protected override ImpellerTextBoxView CreatePlatformView() => new();

	protected override void OnCompleted(object? sender, EventArgs e) => CurrentView?.Completed();
}

public class EditorHandler : TextInputHandler<IEditor>, Microsoft.Maui.Handlers.IEditorHandler
{
	object Microsoft.Maui.Handlers.IEditorHandler.PlatformView => PlatformView;

	public static IPropertyMapper<IEditor, EditorHandler> Mapper = new PropertyMapper<IEditor, EditorHandler>(TextMapper, MauiMapperChain.Of(Microsoft.Maui.Handlers.EditorHandler.Mapper));

	public EditorHandler() : base(Mapper)
	{
	}

	protected override ImpellerTextBoxView CreatePlatformView() => new() { FieldKind = ImpellerTextFieldKind.Editor, IsMultiline = true, VerticalTextAlignment = TextAlignment.Start };

	protected override void ConnectHandler(ImpellerTextBoxView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.FocusChanged += OnFocus;
	}

	protected override void DisconnectHandler(ImpellerTextBoxView platformView)
	{
		platformView.FocusChanged -= OnFocus;
		base.DisconnectHandler(platformView);
	}

	// Editor completes when it loses focus, as on the native platforms.
	void OnFocus(object? sender, bool focused)
	{
		if (!focused)
			CurrentView?.Completed();
	}
}

public class SearchBarHandler : TextInputHandler<ISearchBar>, Microsoft.Maui.Handlers.ISearchBarHandler
{
	object Microsoft.Maui.Handlers.ISearchBarHandler.PlatformView => PlatformView;

	object Microsoft.Maui.Handlers.ISearchBarHandler.QueryEditor => PlatformView;

	public static IPropertyMapper<ISearchBar, SearchBarHandler> Mapper =
		new PropertyMapper<ISearchBar, SearchBarHandler>(TextMapper, MauiMapperChain.Of(Microsoft.Maui.Handlers.SearchBarHandler.Mapper))
		{
			// A search field's return key searches unless the app picks another.
			[nameof(ISearchBar.ReturnType)] = (h, v) => h.PlatformView.ReturnType = v.ReturnType == ReturnType.Default ? ReturnType.Search : v.ReturnType,
		};

	public SearchBarHandler() : base(Mapper)
	{
	}

	protected override ImpellerTextBoxView CreatePlatformView() => new() { FieldKind = ImpellerTextFieldKind.SearchBar };

	protected override void OnCompleted(object? sender, EventArgs e) => CurrentView?.SearchButtonPressed();
}

public class ImageHandler : ImpellerViewHandler<IImage, ImpellerImageView>
{
	public static IPropertyMapper<IImage, ImageHandler> Mapper =
		new PropertyMapper<IImage, ImageHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IImage.Aspect)] = (h, v) => h.PlatformView.Aspect = v.Aspect,
			[nameof(IImageSourcePart.Source)] = MapSource,
		};

	public ImageHandler() : base(Mapper)
	{
	}

	CancellationTokenSource? _load;

	protected override ImpellerImageView CreatePlatformView() => new();

	protected override void DisconnectHandler(ImpellerImageView platformView)
	{
		_load?.Cancel();
		base.DisconnectHandler(platformView);
	}

	public static void MapSource(ImageHandler handler, IImage image)
	{
		handler._load?.Cancel();
		var cts = handler._load = new CancellationTokenSource();
		image.UpdateIsLoading(true);
		_ = LoadAsync();

		async Task LoadAsync()
		{
			var (bitmap, scale) = await ImpellerImages.LoadAsync(image.Source, handler.FontManager, cts.Token);
			if (cts.IsCancellationRequested)
				return;
			handler.PlatformView.ImageScale = scale;
			handler.PlatformView.Image = bitmap;
			handler.InvalidateNativeMeasure();
			handler.PlatformView.InvalidateLayout();
			image.UpdateIsLoading(false);
		}
	}
}

/// <summary>BoxView and the shapes (Rectangle, Ellipse, Line, Path, Polygon, Polyline), drawn by MAUI's ShapeDrawable.</summary>
public class ShapeViewHandler : ImpellerViewHandler<IShapeView, ImpellerDrawableView>
{
	public static IPropertyMapper<IShapeView, ShapeViewHandler> Mapper =
		new PropertyMapper<IShapeView, ShapeViewHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IShapeView.Shape)] = MapShape,
			[nameof(IShapeView.Aspect)] = MapShape,
			[nameof(IShapeView.Fill)] = MapShape,
			[nameof(IStroke.Stroke)] = MapShape,
			[nameof(IStroke.StrokeThickness)] = MapShape,
			[nameof(IStroke.StrokeDashPattern)] = MapShape,
			[nameof(IStroke.StrokeDashOffset)] = MapShape,
			[nameof(IStroke.StrokeLineCap)] = MapShape,
			[nameof(IStroke.StrokeLineJoin)] = MapShape,
			[nameof(IStroke.StrokeMiterLimit)] = MapShape,
			[nameof(MauiControls.BoxView.Color)] = MapShape,
			[nameof(MauiControls.BoxView.CornerRadius)] = MapShape,
			[nameof(MauiControls.Shapes.Polygon.FillRule)] = MapShape,
		};

	public ShapeViewHandler() : base(Mapper)
	{
	}

	protected override ImpellerDrawableView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerDrawableView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Drawable = CreateDrawable(VirtualView);
	}

	// A shape's size comes from its request or its layout, not its content.
	protected override Size MeasureNative(double widthConstraint, double heightConstraint) => Size.Zero;

	static ShapeDrawable CreateDrawable(IShapeView shape)
	{
		var drawable = new ShapeDrawable(shape);
		drawable.UpdateWindingMode(FillRuleOf(shape) == MauiControls.Shapes.FillRule.EvenOdd ? WindingMode.EvenOdd : WindingMode.NonZero);
		return drawable;
	}

	static MauiControls.Shapes.FillRule FillRuleOf(IShapeView shape) => shape switch
	{
		MauiControls.Shapes.Path { Data: MauiControls.Shapes.PathGeometry geometry } => geometry.FillRule,
		MauiControls.Shapes.Path { Data: MauiControls.Shapes.GeometryGroup group } => group.FillRule,
		MauiControls.Shapes.Polygon polygon => polygon.FillRule,
		MauiControls.Shapes.Polyline polyline => polyline.FillRule,
		_ => MauiControls.Shapes.FillRule.Nonzero,
	};

	public static void MapShape(ShapeViewHandler handler, IShapeView shape)
	{
		handler.PlatformView.Drawable = CreateDrawable(shape);
		handler.PlatformView.Invalidate();
	}
}

public class GraphicsViewHandler : ImpellerViewHandler<IGraphicsView, ImpellerDrawableView>
{
	public static IPropertyMapper<IGraphicsView, GraphicsViewHandler> Mapper =
		new PropertyMapper<IGraphicsView, GraphicsViewHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IGraphicsView.Drawable)] = (h, v) => h.PlatformView.Drawable = v.Drawable,
		};

	public static CommandMapper<IGraphicsView, GraphicsViewHandler> CommandMapper = new(ImpellerViewHandler.ViewCommandMapper)
	{
		[nameof(IGraphicsView.Invalidate)] = (h, _, _) => h.PlatformView.Invalidate(),
	};

	public GraphicsViewHandler() : base(Mapper, CommandMapper)
	{
	}

	protected override ImpellerDrawableView CreatePlatformView() => new() { HandlesInput = true };

	protected override void ConnectHandler(ImpellerDrawableView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.PointerPressed += OnPressed;
		platformView.PointerMoved += OnMoved;
		platformView.PointerReleased += OnReleased;
		platformView.PointerCanceled += OnCanceled;
		platformView.PointerEntered += OnEntered;
		platformView.PointerExited += OnExited;
	}

	protected override void DisconnectHandler(ImpellerDrawableView platformView)
	{
		platformView.PointerPressed -= OnPressed;
		platformView.PointerMoved -= OnMoved;
		platformView.PointerReleased -= OnReleased;
		platformView.PointerCanceled -= OnCanceled;
		platformView.PointerEntered -= OnEntered;
		platformView.PointerExited -= OnExited;
		base.DisconnectHandler(platformView);
	}

	static PointF[] Points(ImpellerPointerEventArgs e) => [new((float)e.Position.X, (float)e.Position.Y)];

	void OnPressed(object? sender, ImpellerPointerEventArgs e)
	{
		e.Handled = true;
		CurrentView?.StartInteraction(Points(e));
	}

	// The node is the sender: a press can disconnect the handler before its release (a button that closes its page).
	void OnMoved(object? sender, ImpellerPointerEventArgs e)
	{
		if (sender is ImpellerView { IsPressed: true })
			CurrentView?.DragInteraction(Points(e));
		else
			CurrentView?.MoveHoverInteraction(Points(e));
	}

	void OnReleased(object? sender, ImpellerPointerEventArgs e)
	{
		if (sender is not ImpellerView node)
			return;
		var inside = e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= node.Width && e.Position.Y <= node.Height;
		CurrentView?.EndInteraction(Points(e), inside);
	}

	void OnCanceled(object? sender, ImpellerPointerEventArgs e) => CurrentView?.CancelInteraction();
	void OnEntered(object? sender, ImpellerPointerEventArgs e) => CurrentView?.StartHoverInteraction(Points(e));
	void OnExited(object? sender, ImpellerPointerEventArgs e) => CurrentView?.EndHoverInteraction();
}

public class CheckBoxHandler : ImpellerViewHandler<ICheckBox, ImpellerCheckBoxView>, Microsoft.Maui.Handlers.ICheckBoxHandler
{
	object Microsoft.Maui.Handlers.ICheckBoxHandler.PlatformView => PlatformView;

	public static IPropertyMapper<ICheckBox, CheckBoxHandler> Mapper =
		new PropertyMapper<ICheckBox, CheckBoxHandler>(ImpellerViewHandler.ViewMapper, MauiMapperChain.Of(Microsoft.Maui.Handlers.CheckBoxHandler.Mapper))
		{
			[nameof(ICheckBox.IsChecked)] = (h, v) => h.PlatformView.IsChecked = v.IsChecked,
			[nameof(ICheckBox.Foreground)] = (h, v) => { h.PlatformView.Color = v.Foreground.SolidColor(); h.PlatformView.Invalidate(); },
		};

	public CheckBoxHandler() : base(Mapper)
	{
	}

	protected override ImpellerCheckBoxView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerCheckBoxView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.CheckedChanged += OnChanged;
	}

	protected override void DisconnectHandler(ImpellerCheckBoxView platformView)
	{
		platformView.CheckedChanged -= OnChanged;
		base.DisconnectHandler(platformView);
	}

	void OnChanged(object? sender, bool value)
	{
		if (CurrentView is { } view)
			view.IsChecked = value;
	}
}

public class SwitchHandler : ImpellerViewHandler<ISwitch, ImpellerSwitchView>, Microsoft.Maui.Handlers.ISwitchHandler
{
	object Microsoft.Maui.Handlers.ISwitchHandler.PlatformView => PlatformView;

	public static IPropertyMapper<ISwitch, SwitchHandler> Mapper =
		new PropertyMapper<ISwitch, SwitchHandler>(ImpellerViewHandler.ViewMapper, MauiMapperChain.Of(Microsoft.Maui.Handlers.SwitchHandler.Mapper))
		{
			[nameof(ISwitch.IsOn)] = (h, v) => h.PlatformView.IsOn = v.IsOn,
			[nameof(ISwitch.TrackColor)] = (h, v) => { h.PlatformView.TrackColor = v.TrackColor; h.PlatformView.Invalidate(); },
			[nameof(ISwitch.ThumbColor)] = (h, v) => { h.PlatformView.ThumbColor = v.ThumbColor; h.PlatformView.Invalidate(); },
		};

	public SwitchHandler() : base(Mapper)
	{
	}

	protected override ImpellerSwitchView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerSwitchView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Toggled += OnToggled;
	}

	protected override void DisconnectHandler(ImpellerSwitchView platformView)
	{
		platformView.Toggled -= OnToggled;
		base.DisconnectHandler(platformView);
	}

	void OnToggled(object? sender, bool value)
	{
		if (CurrentView is { } view)
			view.IsOn = value;
	}
}

public class SliderHandler : ImpellerViewHandler<ISlider, ImpellerSliderView>, Microsoft.Maui.Handlers.ISliderHandler
{
	object Microsoft.Maui.Handlers.ISliderHandler.PlatformView => PlatformView;

	public static IPropertyMapper<ISlider, SliderHandler> Mapper =
		new PropertyMapper<ISlider, SliderHandler>(ImpellerViewHandler.ViewMapper, MauiMapperChain.Of(Microsoft.Maui.Handlers.SliderHandler.Mapper))
		{
			[nameof(ISlider.Value)] = (h, v) => h.PlatformView.Value = v.Value,
			[nameof(ISlider.Minimum)] = (h, v) => h.PlatformView.Minimum = v.Minimum,
			[nameof(ISlider.Maximum)] = (h, v) => h.PlatformView.Maximum = v.Maximum,
			[nameof(ISlider.MinimumTrackColor)] = (h, v) => { h.PlatformView.MinimumTrackColor = v.MinimumTrackColor; h.PlatformView.Invalidate(); },
			[nameof(ISlider.MaximumTrackColor)] = (h, v) => { h.PlatformView.MaximumTrackColor = v.MaximumTrackColor; h.PlatformView.Invalidate(); },
			[nameof(ISlider.ThumbColor)] = (h, v) => { h.PlatformView.ThumbColor = v.ThumbColor; h.PlatformView.Invalidate(); },
		};

	public SliderHandler() : base(Mapper)
	{
	}

	protected override ImpellerSliderView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerSliderView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.ValueChanged += OnValueChanged;
		platformView.DragStarted += OnDragStarted;
		platformView.DragCompleted += OnDragCompleted;
	}

	protected override void DisconnectHandler(ImpellerSliderView platformView)
	{
		platformView.ValueChanged -= OnValueChanged;
		platformView.DragStarted -= OnDragStarted;
		platformView.DragCompleted -= OnDragCompleted;
		base.DisconnectHandler(platformView);
	}

	void OnValueChanged(object? sender, double value)
	{
		if (CurrentView is { } view)
			view.Value = value;
	}

	void OnDragStarted(object? sender, EventArgs e) => CurrentView?.DragStarted();
	void OnDragCompleted(object? sender, EventArgs e) => CurrentView?.DragCompleted();
}

public class ProgressBarHandler : ImpellerViewHandler<IProgress, ImpellerProgressView>
{
	public static IPropertyMapper<IProgress, ProgressBarHandler> Mapper =
		new PropertyMapper<IProgress, ProgressBarHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IProgress.Progress)] = (h, v) => h.PlatformView.Progress = v.Progress,
			[nameof(IProgress.ProgressColor)] = (h, v) => { h.PlatformView.ProgressColor = v.ProgressColor; h.PlatformView.Invalidate(); },
		};

	public ProgressBarHandler() : base(Mapper)
	{
	}

	protected override ImpellerProgressView CreatePlatformView() => new();
}

public class ActivityIndicatorHandler : ImpellerViewHandler<IActivityIndicator, ImpellerActivityIndicatorView>
{
	public static IPropertyMapper<IActivityIndicator, ActivityIndicatorHandler> Mapper =
		new PropertyMapper<IActivityIndicator, ActivityIndicatorHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IActivityIndicator.IsRunning)] = (h, v) => h.PlatformView.IsRunning = v.IsRunning,
			[nameof(IActivityIndicator.Color)] = (h, v) => { h.PlatformView.Color = v.Color; h.PlatformView.Invalidate(); },
		};

	public ActivityIndicatorHandler() : base(Mapper)
	{
	}

	protected override ImpellerActivityIndicatorView CreatePlatformView() => new();
}

/// <summary>A view this backend doesn't draw yet: a labelled placeholder rather than a crash.</summary>
public class UnsupportedViewHandler : ImpellerViewHandler<IView, ImpellerLabelView>
{
	public UnsupportedViewHandler() : base(ImpellerViewHandler.ViewMapper)
	{
	}

	protected override ImpellerLabelView CreatePlatformView()
	{
		var label = new ImpellerLabelView { Padding = new Thickness(8) };
		label.SetText("This view is not supported by the Impeller backend yet.",
			new TextStyle { Color = ImpellerTheme.Current.OnSurfaceMuted, FontSize = 12, Italic = true });
		return label;
	}
}

/// <summary>Elements with nothing to draw (menu items, swipe items): resolving them must not hit Controls' throwing stubs.</summary>
public class NullElementHandler : ElementHandler<IElement, object>
{
	public NullElementHandler() : base(ElementMapper)
	{
	}

	protected override object CreatePlatformElement() => new();
}
