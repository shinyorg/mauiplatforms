using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia.Text;
using SkiaSharp;

namespace Microsoft.Maui.Platform.Skia.Controls;

public enum SkiaBarButtonKind
{
	None,
	Back,
	Menu,
	More,
}

/// <summary>A round icon button for bars: back chevron, menu (hamburger), overflow (⋮), or an image.</summary>
public class SkiaIconButton : SkiaView
{
	// Its look follows the pointer (a hover state layer, a darker outline) and the press.
	protected internal override bool DrawsPointerState => true;

	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	SkiaBarButtonKind _kind;
	SKImage? _image;

	public SkiaIconButton()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = SkiaCursor.Hand;
		Semantics.Role = SkiaSemanticRole.Button;
	}

	public event EventHandler? Clicked;

	public SkiaBarButtonKind Kind
	{
		get => _kind;
		set
		{
			_kind = value;
			Invalidate();
		}
	}

	public SKImage? Image { get => _image; set => SetRef(ref _image, value); }

	/// <summary>For the menu button: whether the flyout it opens is open (null: the button doesn't open one).</summary>
	public Func<bool>? FlyoutOpen { get; set; }

	protected internal override bool? SemanticExpanded => _kind == SkiaBarButtonKind.Menu && FlyoutOpen is { } open ? open() : null;

	protected internal override string? SemanticText => _kind switch
	{
		SkiaBarButtonKind.Back => "Back",
		SkiaBarButtonKind.Menu => "Menu",
		SkiaBarButtonKind.More => "More options",
		_ => null,
	};

	public Color? Color { get; set; }

	public override Size Measure(double widthConstraint, double heightConstraint) => new(48, 48);

	protected override void OnDraw(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		var color = (Color?.ToSK() ?? theme.OnSurface).WithOpacity(IsEffectivelyEnabled ? 1 : theme.DisabledOpacity);
		var c = new SKPoint((float)Width / 2, (float)Height / 2);
		var radius = (float)Math.Min(20, Math.Min(Width, Height) / 2);
		var state = SkiaControlChrome.StateLayer(this);
		using var paint = new SKPaint { IsAntialias = true };
		if (state > 0)
		{
			paint.Color = color.WithOpacity(state);
			canvas.DrawCircle(c, radius, paint);
		}

		if (_image is not null)
		{
			const float size = 22;
			using var tint = new SKPaint { IsAntialias = true, ColorFilter = SKColorFilter.CreateBlendMode(color, SKBlendMode.SrcIn) };
			canvas.DrawImage(_image, new SKRect(c.X - size / 2, c.Y - size / 2, c.X + size / 2, c.Y + size / 2), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), tint);
		}
		else
		{
			paint.Color = color;
			paint.Style = SKPaintStyle.Stroke;
			paint.StrokeWidth = 2;
			paint.StrokeCap = SKStrokeCap.Round;
			paint.StrokeJoin = SKStrokeJoin.Round;
			var flip = IsRightToLeft ? -1 : 1;
			using var builder = new SKPathBuilder();
			switch (_kind)
			{
				case SkiaBarButtonKind.Back:
					builder.MoveTo(c.X + 4 * flip, c.Y - 7);
					builder.LineTo(c.X - 3 * flip, c.Y);
					builder.LineTo(c.X + 4 * flip, c.Y + 7);
					break;
				case SkiaBarButtonKind.Menu:
					for (var i = -1; i <= 1; i++)
					{
						builder.MoveTo(c.X - 8, c.Y + i * 6);
						builder.LineTo(c.X + 8, c.Y + i * 6);
					}
					break;
				case SkiaBarButtonKind.More:
					paint.Style = SKPaintStyle.Fill;
					for (var i = -1; i <= 1; i++)
						canvas.DrawCircle(c.X, c.Y + i * 6, 2, paint);
					break;
			}
			using var path = builder.Detach();
			canvas.DrawPath(path, paint);
		}

		if (IsFocused && Root?.ShowFocusRings == true)
			SkiaControlChrome.DrawFocusRing(canvas, new Rect(c.X - radius, c.Y - radius, radius * 2, radius * 2), radius);
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e) => e.Handled = true;

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		if (e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= Width && e.Position.Y <= Height && IsEffectivelyEnabled)
			Clicked?.Invoke(this, EventArgs.Empty);
	}

	protected override void OnKeyDown(SkiaKeyEventArgs e)
	{
		if (e.Key is " " or "Enter")
		{
			e.Handled = true;
			Clicked?.Invoke(this, EventArgs.Empty);
		}
	}
}

/// <summary>A text button for bars (a toolbar item without an icon).</summary>
public class SkiaTextBarButton : SkiaView
{
	// Its look follows the pointer (a hover state layer, a darker outline) and the press.
	protected internal override bool DrawsPointerState => true;

	// It draws its own focus indicator.
	protected internal override bool DrawsDefaultFocusRing => false;

	string _text = "";
	TextLayout? _layout;

	public SkiaTextBarButton()
	{
		HandlesInput = true;
		IsFocusable = true;
		Cursor = SkiaCursor.Hand;
		Semantics.Role = SkiaSemanticRole.Button;
	}

	protected internal override string? SemanticText => _text;

	public event EventHandler? Clicked;

	public Color? Color { get; set; }

	public string Text
	{
		get => _text;
		set
		{
			_text = value ?? "";
			_layout = null;
			Invalidate();
		}
	}

	TextLayout Layout => _layout ??= new TextLayout(_text, new TextStyle { FontSize = 14, FontWeight = 600, Color = Color?.ToSK() ?? SkiaTheme.Current.Primary }, new TextLayoutOptions { LineBreakMode = LineBreakMode.NoWrap });

	protected override void OnThemeChanged()
	{
		_layout = null;
		base.OnThemeChanged();
	}

	public override Size Measure(double widthConstraint, double heightConstraint) => new(Layout.Size.Width + 24, 40);

	protected override void OnDraw(SKCanvas canvas)
	{
		var state = SkiaControlChrome.StateLayer(this);
		if (state > 0)
		{
			using var wash = new SKPaint { IsAntialias = true, Color = (Color?.ToSK() ?? SkiaTheme.Current.Primary).WithOpacity(state) };
			using var shape = SkiaPaints.RoundRect(Bounds, Height / 2);
			canvas.DrawRoundRect(shape, wash);
		}
		var layout = Layout;
		layout.Draw(canvas, 12, (float)(Height - layout.Size.Height) / 2, (float)layout.Size.Width, IsEffectivelyEnabled ? 1 : SkiaTheme.Current.DisabledOpacity);
		if (IsFocused && Root?.ShowFocusRings == true)
			SkiaControlChrome.DrawFocusRing(canvas, Bounds, Height / 2);
	}

	protected override void OnPointerPressed(SkiaPointerEventArgs e) => e.Handled = true;

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		if (e.Position.X >= 0 && e.Position.Y >= 0 && e.Position.X <= Width && e.Position.Y <= Height && IsEffectivelyEnabled)
			Clicked?.Invoke(this, EventArgs.Empty);
	}

	protected override void OnKeyDown(SkiaKeyEventArgs e)
	{
		if (e.Key is " " or "Enter")
		{
			e.Handled = true;
			Clicked?.Invoke(this, EventArgs.Empty);
		}
	}
}

/// <summary>
/// A page's navigation bar, shared by NavigationPage, Shell and TabbedPage: a leading back or menu button, the title
/// (or a MAUI TitleView), and the page's toolbar items (primary ones as buttons, secondary ones in an overflow menu).
/// </summary>
public class SkiaNavigationBar : SkiaView
{
	public const double DefaultHeight = 56;
	readonly SkiaLabelView _title = new();
	readonly List<SkiaView> _items = new();
	readonly SkiaIconButton _more = new() { Kind = SkiaBarButtonKind.More, IsVisible = false };
	List<ToolbarItem> _secondary = new();
	SkiaView? _titleView;
	IView? _titleViewVirtual;
	string? _titleText;
	int _toolbarGeneration;

	public SkiaNavigationBar()
	{
		Add(Leading);
		Add(_title);
		Add(_more);
		_title.Semantics.Role = SkiaSemanticRole.Header;
		_more.Clicked += (_, _) => ShowOverflow();
		// A toolbar holding the back / menu button, the title and the toolbar items.
		Semantics.Role = SkiaSemanticRole.Toolbar;
	}

	public SkiaIconButton Leading { get; } = new() { IsVisible = false };

	public Color? BarBackgroundColor { get; set; }
	public Paint? BarBackground { get; set; }

	public Color? BarTextColor
	{
		get => _barTextColor;
		set
		{
			_barTextColor = value;
			Leading.Color = value;
			_more.Color = value;
			UpdateTitle();
		}
	}

	Color? _barTextColor;

	/// <summary>Draws the hairline under the bar (where the theme's <see cref="SkiaControlStyle.NavigationBarSeparator"/> asks for one).</summary>
	public bool ShowSeparator { get; set; } = true;

	protected override bool HitTestSelf(Point point) => true;

	protected override void OnThemeChanged()
	{
		base.OnThemeChanged();
		UpdateTitle();
	}

	public void SetTitle(string? title)
	{
		_titleText = title;
		UpdateTitle();
	}

	void UpdateTitle()
	{
		var color = _barTextColor?.ToSK() ?? SkiaTheme.Current.OnSurface;
		_title.SetText(_titleText ?? "", new TextStyle { FontSize = 20, FontWeight = 500, Color = color });
		_title.Options = new TextLayoutOptions { LineBreakMode = LineBreakMode.TailTruncation };
		InvalidateLayout();
	}

	/// <summary>A MAUI view shown instead of the title (NavigationPage.TitleView, Shell.TitleView).</summary>
	public void SetTitleView(IView? view, IMauiContext? context)
	{
		if (_titleView is not null)
			Remove(_titleView);
		_titleViewVirtual = view;
		_titleView = view is null || context is null ? null : (SkiaView)Microsoft.Maui.Platform.ElementExtensions.ToPlatform(view, context);
		if (_titleView is not null)
			Insert(1, _titleView);
		_title.IsVisible = _titleView is null;
		InvalidateLayout();
	}

	/// <summary>Shows a page's toolbar items: primary ones in the bar, secondary ones behind the overflow button.</summary>
	public void SetToolbarItems(IEnumerable<ToolbarItem> items)
	{
		foreach (var item in _items)
			Remove(item);
		_items.Clear();
		var generation = ++_toolbarGeneration;
		var all = items.OrderBy(i => i.Priority).ToList();
		_secondary = all.Where(i => i.Order == ToolbarItemOrder.Secondary).ToList();
		foreach (var item in all.Where(i => i.Order != ToolbarItemOrder.Secondary))
		{
			var toolbarItem = item;
			SkiaView button;
			if (item.IconImageSource is { } source && !source.IsEmpty)
			{
				var icon = new SkiaIconButton { Color = _barTextColor, IsEnabled = item.IsEnabled };
				icon.Semantics.Description = item.Text;
				icon.Clicked += (_, _) => ((IMenuItemController)toolbarItem).Activate();
				_ = LoadIconAsync(icon, source, generation);
				button = icon;
			}
			else
			{
				var text = new SkiaTextBarButton { Text = item.Text ?? "", Color = _barTextColor, IsEnabled = item.IsEnabled };
				text.Clicked += (_, _) => ((IMenuItemController)toolbarItem).Activate();
				button = text;
			}
			button.AutomationId = item.AutomationId;
			_items.Add(button);
			Add(button);
		}
		_more.IsVisible = _secondary.Count > 0;
		InvalidateLayout();
	}

	async Task LoadIconAsync(SkiaIconButton button, ImageSource source, int generation)
	{
		var (image, _) = await SkiaImages.LoadAsync(source);
		if (generation == _toolbarGeneration)
			button.Image = image;
	}

	void ShowOverflow()
	{
		if (Root is not { } root)
			return;
		var entries = _secondary.Select(item => new SkiaMenuEntry
		{
			Text = item.Text ?? "",
			IsEnabled = item.IsEnabled,
			Invoked = () => ((IMenuItemController)item).Activate(),
		}).ToList();
		SkiaMenu.ShowBelow(root, entries, _more.BoundsInRoot(), alignEnd: true);
	}

	/// <summary>
	/// The part of the bar under the system's UI (the status bar, a landscape notch): the background covers it, the
	/// buttons and title stay out of it, as UIKit's and Material's bars do. The bar's frame includes it.
	/// </summary>
	public Thickness SafeInsets { get; set; }

	/// <summary>Places the children in a bar <paramref name="frameWidth"/> wide (its <see cref="SafeInsets"/> included).</summary>
	public void LayoutBar(double frameWidth)
	{
		var safe = SafeInsets;
		var top = safe.Top;
		var height = Math.Max(0, (Height > 0 ? Height : DefaultHeight + top) - top);
		var width = Math.Max(0, frameWidth - safe.HorizontalThickness);
		var rtl = IsRightToLeft;
		double Place(double x, double w) => safe.Left + (rtl ? width - x - w : x);

		var left = 4.0;
		if (Leading.IsVisible)
		{
			Leading.Frame = new Rect(Place(left, 48), top + (height - 48) / 2, 48, 48);
			// Material's Toolbar starts the title 72 from the start after a navigation button (contentInsetStartWithNavigation).
			left = Math.Max(left + 52, SkiaTheme.Current.Controls.NavigationBarTitleInsetWithButton);
		}
		else
		{
			left = 16;
		}

		var right = 4.0;
		if (_more.IsVisible)
		{
			_more.Frame = new Rect(Place(width - right - 48, 48), top + (height - 48) / 2, 48, 48);
			right += 48;
		}
		foreach (var item in Enumerable.Reverse(_items))
		{
			var size = item.Measure(double.PositiveInfinity, height);
			item.Frame = new Rect(Place(width - right - size.Width, size.Width), top + (height - size.Height) / 2, size.Width, size.Height);
			right += size.Width + 4;
		}
		right = Math.Max(right, 16);

		var titleWidth = Math.Max(0, width - left - right);
		if (_titleView is not null && _titleViewVirtual is not null)
		{
			var size = _titleViewVirtual.Measure(titleWidth, height);
			var h = Math.Min(height, size.Height > 0 ? size.Height : height);
			_titleViewVirtual.Arrange(new Rect(Place(left, titleWidth), top + (height - h) / 2, titleWidth, h));
		}
		else
		{
			var size = _title.Measure(titleWidth, height);
			_title.Frame = new Rect(Place(left, titleWidth), top + (height - size.Height) / 2, titleWidth, size.Height);
		}
	}

	protected override void DrawBackground(SKCanvas canvas)
	{
		var theme = SkiaTheme.Current;
		using var paint = SkiaPaints.Fill(BarBackground, Bounds) ?? new SKPaint { Color = BarBackgroundColor?.ToSK() ?? theme.Background };
		if (BarBackground is null && BarBackgroundColor is not null)
			paint.Color = BarBackgroundColor.ToSK();
		canvas.DrawRect(Bounds.ToSKRect(), paint);
		// The strip under the status bar, in the host's color (Android: colorPrimary, as MAUI's AppBarLayout draws it).
		if (SafeInsets.Top > 0 && Root?.StatusBarColor is { } statusBar)
		{
			using var strip = new SKPaint { Color = statusBar };
			canvas.DrawRect(0, 0, (float)Width, (float)SafeInsets.Top, strip);
		}
		if (ShowSeparator && theme.Controls.NavigationBarSeparator)
		{
			using var line = new SKPaint { Color = theme.Outline.WithOpacity(0.6) };
			canvas.DrawRect(0, (float)Height - 1, (float)Width, 1, line);
		}
	}
}
