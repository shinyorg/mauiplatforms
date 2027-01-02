using Microsoft.Maui.Controls.Shapes;

namespace SampleWebOS;

/// <summary>
/// The look: a dark, calm 1920x1080 screen seen from the sofa. Large type, generous spacing, and focus you can see from
/// across the room: the focused card or button grows a little (VisualStateManager's Focused state, animated) and the
/// remote draws a white ring around it (WebOSRemote.SetFocusRingAsync in App).
/// </summary>
static class Theme
{
	public static readonly Color Background = Color.FromArgb("#0B0A1A");
	public static readonly Color Surface = Color.FromArgb("#17142E");
	public static readonly Color SurfaceHigh = Color.FromArgb("#231E45");
	public static readonly Color Accent = Color.FromArgb("#8B6CFF");
	public static readonly Color Foreground = Colors.White;
	public static readonly Color Muted = Color.FromArgb("#B9B4D8");
	public static readonly Color Faint = Color.FromArgb("#7E789E");

	/// <summary>The app's font (Program registers it, App makes it every text view's).</summary>
	public const string Font = "InstrumentSans";

	/// <summary>The left and right margin of every screen.</summary>
	public const double Gutter = 96;

	public static Label Text(string text, double size, Color? color = null, bool bold = false) => new()
	{
		Text = text,
		FontSize = size,
		TextColor = color ?? Foreground,
		FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
	};

	/// <summary>A small all-caps label above a title.</summary>
	public static Label Eyebrow(string text) => new()
	{
		Text = text.ToUpperInvariant(),
		FontSize = 20,
		FontAttributes = FontAttributes.Bold,
		CharacterSpacing = 3,
		TextColor = Accent,
	};

	/// <summary>A rounded tag such as a rating or "4K".</summary>
	public static Border Chip(string text) => new()
	{
		Stroke = new SolidColorBrush(Color.FromRgba(255, 255, 255, 0.45)),
		StrokeThickness = 2,
		StrokeShape = new RoundRectangle { CornerRadius = 6 },
		Padding = new Thickness(10, 2),
		VerticalOptions = LayoutOptions.Center,
		Content = Text(text, 18, Muted, bold: true),
	};

	/// <summary>The main action: white, dark text.</summary>
	public static Button PrimaryButton(string text) => Pill(text, Colors.White, Background);

	/// <summary>A secondary action: translucent, white text.</summary>
	public static Button SecondaryButton(string text) => Pill(text, Color.FromRgba(255, 255, 255, 0.16), Foreground);

	static Button Pill(string text, Color background, Color foreground)
	{
		var button = new Button
		{
			Text = text,
			FontSize = 26,
			FontAttributes = FontAttributes.Bold,
			TextColor = foreground,
			BackgroundColor = background,
			CornerRadius = 12,
			HeightRequest = 72,
			Padding = new Thickness(40, 0),
		};
		GrowOnFocus(button, button, 1.06);
		return button;
	}

	/// <summary>A text button for the top bar: brightens when focused.</summary>
	public static Button NavButton(string text, bool selected)
	{
		var button = new Button
		{
			Text = text,
			FontSize = 24,
			FontAttributes = FontAttributes.Bold,
			TextColor = selected ? Foreground : Muted,
			BackgroundColor = selected ? Color.FromRgba(255, 255, 255, 0.14) : Colors.Transparent,
			CornerRadius = 24,
			HeightRequest = 52,
			Padding = new Thickness(26, 0),
		};
		var normal = new VisualState { Name = VisualStateManager.CommonStates.Normal };
		normal.Setters.Add(new Setter { Property = Button.TextColorProperty, Value = selected ? Foreground : Muted });
		var focused = new VisualState { Name = VisualStateManager.CommonStates.Focused };
		focused.Setters.Add(new Setter { Property = Button.TextColorProperty, Value = Foreground });
		var hover = new VisualState { Name = VisualStateManager.CommonStates.PointerOver };
		hover.Setters.Add(new Setter { Property = Button.TextColorProperty, Value = Foreground });
		var group = new VisualStateGroup { Name = "CommonStates" };
		group.States.Add(normal);
		group.States.Add(focused);
		group.States.Add(hover);
		VisualStateManager.GetVisualStateGroups(button).Add(group);
		return button;
	}

	/// <summary>
	/// Grows <paramref name="target"/> while <paramref name="focusable"/> has focus (or the Magic Remote's pointer is over
	/// it). It steps rather than animates, and has no shadow: a TV's GPU redraws the view for every frame of an animated
	/// scale and for a blurred shadow, which makes moving between cards lag.
	/// </summary>
	public static void GrowOnFocus(View focusable, VisualElement target, double scale)
	{
		focusable.Focused += (_, _) => target.Scale = scale;
		focusable.Unfocused += (_, _) => target.Scale = 1;
		var pointer = new PointerGestureRecognizer();
		pointer.PointerEntered += (_, _) => target.Scale = scale;
		pointer.PointerExited += (_, _) =>
		{
			if (!focusable.IsFocused)
				target.Scale = 1;
		};
		focusable.GestureRecognizers.Add(pointer);
	}

	/// <summary>
	/// Focuses a view once its page is on screen: right after a page appears it may still be coming in (the push or pop
	/// transition, slower on a TV), so this tries again for up to a second.
	/// </summary>
	public static void FocusSoon(VisualElement view)
	{
		var attempts = 0;
		view.Dispatcher.StartTimer(TimeSpan.FromMilliseconds(100), () =>
		{
			if (!view.IsFocused)
				view.Focus();
			return !view.IsFocused && ++attempts < 10;
		});
	}

	/// <summary>
	/// Runs the steps one at a time, each a moment after the last: a page makes what's below its first screen this way,
	/// once it's up. A TV builds views slowly (a row of cards takes it about half a second), so the page shows sooner and
	/// the remote keeps working while the rest comes in.
	/// </summary>
	public static void BuildLater(VisualElement page, Queue<Action> steps)
	{
		if (steps.Count == 0)
			return;
		page.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(120), () =>
		{
			if (steps.Count == 0)
				return;
			steps.Dequeue()();
			BuildLater(page, steps);
		});
	}

	/// <summary>A gradient overlay that fades the artwork into the background towards one side.</summary>
	public static BoxView Scrim(Point start, Point end, float solidUntil = 0f, double opacity = 1)
		=> new()
		{
			InputTransparent = true,
			Background = new LinearGradientBrush(
				[
					new GradientStop(Background.WithAlpha((float)opacity), solidUntil),
					new GradientStop(Background.WithAlpha((float)(opacity * 0.6)), (solidUntil + 1) / 2),
					new GradientStop(Colors.Transparent, 1f),
				],
				start, end),
		};
}
