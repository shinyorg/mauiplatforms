using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Apple TV's rule for moving text: it only scrolls while the card it belongs to has the remote's focus. Attach
/// <see cref="ScrollOnFocusOfProperty"/> to a Shiny <see cref="Marquee"/> and it runs only while that view (or anything
/// inside it) is focused, and never with Reduce Motion on.
/// </summary>
/// <example><c>&lt;shiny:Marquee tv:TvMarquee.ScrollOnFocusOf="{x:Reference card}" ... /&gt;</c></example>
public static class TvMarquee
{
    public static readonly BindableProperty ScrollOnFocusOfProperty = BindableProperty.CreateAttached(
        "ScrollOnFocusOf", typeof(VisualElement), typeof(TvMarquee), null, propertyChanged: OnSourceChanged);

    public static VisualElement? GetScrollOnFocusOf(BindableObject view) => (VisualElement?)view.GetValue(ScrollOnFocusOfProperty);
    public static void SetScrollOnFocusOf(BindableObject view, VisualElement? value) => view.SetValue(ScrollOnFocusOfProperty, value);

    static readonly BindableProperty WatcherProperty = BindableProperty.CreateAttached(
        "Watcher", typeof(FocusWatcher), typeof(TvMarquee), null);

    static void OnSourceChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not Marquee marquee)
            return;

        (marquee.GetValue(WatcherProperty) as FocusWatcher)?.Dispose();
        marquee.ClearValue(WatcherProperty);
        if (newValue is not VisualElement source)
            return;

        marquee.IsRunning = false;
        var watcher = new FocusWatcher(source, focused => marquee.IsRunning = focused && !UIAccessibility.IsReduceMotionEnabled);
        marquee.SetValue(WatcherProperty, watcher);
    }
}

/// <summary>Calls back when the remote's focus enters or leaves a view.</summary>
sealed class FocusWatcher : IDisposable
{
    readonly WeakReference<VisualElement> source;
    readonly Action<bool> changed;
    bool focused;
    bool disposed;

    public FocusWatcher(VisualElement view, Action<bool> changed)
    {
        source = new WeakReference<VisualElement>(view);
        this.changed = changed;
        TvFocus.Moved += OnMoved;
    }

    void OnMoved()
    {
        if (disposed || !source.TryGetTarget(out var view))
        {
            Dispose();
            return;
        }
        var now = TvFocus.IsWithin(view) || IsInFocusedCell(view);
        if (now == focused)
            return;
        focused = now;
        changed(now);
    }

    // inside a collection the cell, not the item view, has the focus
    static bool IsInFocusedCell(VisualElement view)
    {
        var focused = TvFocus.FocusedView;
        return focused is UICollectionViewCell && view.Handler?.PlatformView is UIView platform && platform.IsDescendantOfView(focused);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        TvFocus.Moved -= OnMoved;
    }
}

/// <summary>
/// A title the way Apple TV shows it on a card: one line, truncated with an ellipsis while the card is idle, and
/// scrolling (Shiny's <see cref="Marquee"/>, started fresh from the beginning each time) only while the card has the
/// remote's focus and the text doesn't fit. With Reduce Motion on it stays truncated.
/// </summary>
public class TvMarqueeLabel : ContentView
{
    public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), typeof(TvMarqueeLabel), null, propertyChanged: (b, _, _) => ((TvMarqueeLabel)b).UpdateText());
    public static readonly BindableProperty FontSizeProperty = BindableProperty.Create(nameof(FontSize), typeof(double), typeof(TvMarqueeLabel), 29d, propertyChanged: (b, _, _) => ((TvMarqueeLabel)b).UpdateText());
    public static readonly BindableProperty FontAttributesProperty = BindableProperty.Create(nameof(FontAttributes), typeof(FontAttributes), typeof(TvMarqueeLabel), FontAttributes.None, propertyChanged: (b, _, _) => ((TvMarqueeLabel)b).UpdateText());
    public static readonly BindableProperty TextColorProperty = BindableProperty.Create(nameof(TextColor), typeof(Color), typeof(TvMarqueeLabel), Colors.White, propertyChanged: (b, _, _) => ((TvMarqueeLabel)b).UpdateText());
    public static readonly BindableProperty FocusSourceProperty = BindableProperty.Create(nameof(FocusSource), typeof(VisualElement), typeof(TvMarqueeLabel), null, propertyChanged: (b, _, _) => ((TvMarqueeLabel)b).Watch());
    public static readonly BindableProperty SpeedProperty = BindableProperty.Create(nameof(Speed), typeof(double), typeof(TvMarqueeLabel), 70d);

    public string? Text { get => (string?)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public FontAttributes FontAttributes { get => (FontAttributes)GetValue(FontAttributesProperty); set => SetValue(FontAttributesProperty, value); }
    public Color TextColor { get => (Color)GetValue(TextColorProperty); set => SetValue(TextColorProperty, value); }

    /// <summary>The card whose focus starts the scrolling; by default the nearest ancestor with a tap (what tvOS focuses).</summary>
    public VisualElement? FocusSource { get => (VisualElement?)GetValue(FocusSourceProperty); set => SetValue(FocusSourceProperty, value); }

    /// <summary>Points per second.</summary>
    public double Speed { get => (double)GetValue(SpeedProperty); set => SetValue(SpeedProperty, value); }

    /// <summary>True while the text is scrolling.</summary>
    public bool IsScrolling => marquee != null;

    readonly Label label;
    readonly Grid root;
    Marquee? marquee;
    FocusWatcher? watcher;
    bool focused;

    public TvMarqueeLabel()
    {
        label = new Label { MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
        root = new Grid { IsClippedToBounds = true, Children = { label } };
        Content = root;
        UpdateText();
        Loaded += (_, _) => Watch();
        Unloaded += (_, _) =>
        {
            watcher?.Dispose();
            watcher = null;
            Stop();
        };
    }

    void UpdateText()
    {
        label.Text = Text;
        label.FontSize = FontSize;
        label.FontAttributes = FontAttributes;
        label.TextColor = TextColor;
        if (marquee != null)
        {
            Stop();
            Start();
        }
    }

    void Watch()
    {
        watcher?.Dispose();
        var source = FocusSource ?? FocusableAncestor();
        watcher = source == null ? null : new FocusWatcher(source, OnFocusChanged);
    }

    VisualElement? FocusableAncestor()
    {
        for (var element = Parent; element != null; element = element.Parent)
        {
            if (element is View view && view.GestureRecognizers.OfType<TapGestureRecognizer>().Any())
                return view;
        }
        return Parent as VisualElement;
    }

    void OnFocusChanged(bool isFocused)
    {
        focused = isFocused;
        if (focused)
            Start();
        else
            Stop();
    }

    bool Overflows()
    {
        if (Width <= 0 || string.IsNullOrEmpty(Text))
            return false;
        var natural = ((IView)label).Measure(double.PositiveInfinity, double.PositiveInfinity);
        return natural.Width > Width + 1;
    }

    void Start()
    {
        if (marquee != null || !focused || UIAccessibility.IsReduceMotionEnabled || !Overflows())
            return;

        marquee = new Marquee
        {
            ItemsSource = new[] { Text ?? string.Empty },
            ItemTemplate = new DataTemplate(() =>
            {
                var item = new Label { FontSize = FontSize, FontAttributes = FontAttributes, TextColor = TextColor, MaxLines = 1 };
                item.SetBinding(Label.TextProperty, static (string s) => s);
                return item;
            }),
            Speed = Speed,
            Gap = FontSize * 3,
            Repeat = 2,
            FadeEdges = false,
            InputTransparent = true,
        };
        label.IsVisible = false;
        root.Children.Add(marquee);
    }

    void Stop()
    {
        if (marquee == null)
            return;
        marquee.IsRunning = false;
        root.Children.Remove(marquee);
        marquee = null;
        label.IsVisible = true;
    }
}
