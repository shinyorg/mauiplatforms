using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// The TV app's hero: full-bleed artwork under the theme's scrims, with an eyebrow, the title (or its logo), a
/// metadata line, a description and a row of actions. Changing <see cref="Item"/> cross-fades the artwork and text,
/// so bound to <see cref="ShelfStack.FocusedMediaItem"/> the hero follows the focus. With <see cref="AutoAdvance"/>
/// it pages through <see cref="Items"/> on a timer; the artwork drifts in a slow Ken Burns zoom. Both stop when
/// Reduce Motion is on.
/// </summary>
public class HeroBanner : ContentView
{
    public static readonly BindableProperty ItemProperty = BindableProperty.Create(nameof(Item), typeof(ITvMediaItem), typeof(HeroBanner), propertyChanged: (b, o, n) => ((HeroBanner)b).OnItemChanged());
    public static readonly BindableProperty ItemsProperty = BindableProperty.Create(nameof(Items), typeof(IEnumerable), typeof(HeroBanner), propertyChanged: (b, o, n) => ((HeroBanner)b).OnItemsChanged());
    public static readonly BindableProperty ItemMapperProperty = BindableProperty.Create(nameof(ItemMapper), typeof(Func<object, ITvMediaItem>), typeof(HeroBanner), propertyChanged: (b, o, n) => ((HeroBanner)b).OnItemsChanged());
    public static readonly BindableProperty AutoAdvanceProperty = BindableProperty.Create(nameof(AutoAdvance), typeof(bool), typeof(HeroBanner), false, propertyChanged: (b, o, n) => ((HeroBanner)b).UpdateTimer());
    public static readonly BindableProperty AdvanceIntervalProperty = BindableProperty.Create(nameof(AdvanceInterval), typeof(TimeSpan), typeof(HeroBanner), TimeSpan.FromSeconds(8), propertyChanged: (b, o, n) => ((HeroBanner)b).UpdateTimer());
    public static readonly BindableProperty ShowsArtworkProperty = BindableProperty.Create(nameof(ShowsArtwork), typeof(bool), typeof(HeroBanner), true, propertyChanged: (b, o, n) => ((HeroBanner)b).UpdateArtworkVisibility());
    public static readonly BindableProperty KenBurnsProperty = BindableProperty.Create(nameof(KenBurns), typeof(bool), typeof(HeroBanner), true, propertyChanged: (b, o, n) => ((HeroBanner)b).backdrop.KenBurns = (bool)n);

    public static readonly BindableProperty EyebrowProperty = BindableProperty.Create(nameof(Eyebrow), typeof(string), typeof(HeroBanner), propertyChanged: Refresh);
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(HeroBanner), propertyChanged: Refresh);
    public static readonly BindableProperty LogoImageProperty = BindableProperty.Create(nameof(LogoImage), typeof(string), typeof(HeroBanner), propertyChanged: Refresh);
    public static readonly BindableProperty MetadataProperty = BindableProperty.Create(nameof(Metadata), typeof(string), typeof(HeroBanner), propertyChanged: Refresh);
    public static readonly BindableProperty DescriptionProperty = BindableProperty.Create(nameof(Description), typeof(string), typeof(HeroBanner), propertyChanged: Refresh);
    public static readonly BindableProperty ImageProperty = BindableProperty.Create(nameof(Image), typeof(string), typeof(HeroBanner), propertyChanged: Refresh);
    public static readonly BindableProperty EyebrowColorProperty = BindableProperty.Create(nameof(EyebrowColor), typeof(Color), typeof(HeroBanner), propertyChanged: Refresh);
    public static readonly BindableProperty ContentPaddingProperty = BindableProperty.Create(nameof(ContentPadding), typeof(Thickness), typeof(HeroBanner), new Thickness(-1),
        propertyChanged: (b, o, n) => ((HeroBanner)b).UpdatePadding());

    readonly ArtworkView backdrop = new() { KenBurns = true, CrossFadeDuration = 0.8 };
    readonly ArtworkView logo = new() { Aspect = Aspect.AspectFit, CrossFadeDuration = 0.4, HeightRequest = 150, HorizontalOptions = LayoutOptions.Fill, IsVisible = false };
    readonly Label eyebrow = new() { FontAttributes = FontAttributes.Bold, CharacterSpacing = 3 };
    readonly Label title = new() { FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 2 };
    readonly Label metadata = new();
    readonly Label description = new() { MaxLines = 3, LineBreakMode = LineBreakMode.TailTruncation };
    readonly HorizontalStackLayout actions = new() { Spacing = 28, Margin = new Thickness(0, 18, 0, 0), IsVisible = false };
    // a focus guide over the action row while the focus is elsewhere: coming back to the row lands on the action
    // last used (the first at first) rather than whichever is nearest. A layout guide, so it never hides the
    // buttons from the focus engine as a view over them would
    UIFocusGuide? actionGuide;
    View? lastAction;
    readonly HorizontalStackLayout dots = new() { Spacing = 12, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End, IsVisible = false };
    readonly VerticalStackLayout copy;
    readonly Grid root;
    readonly Grid leadingScrim;
    readonly Grid bottomScrim;
    readonly List<ITvMediaItem> pages = [];
    INotifyCollectionChanged? observedItems;
    IDispatcherTimer? timer;
    int page;
    ITvMediaItem? shown;

    public HeroBanner()
    {
        var theme = TvTheme.Current;
        eyebrow.FontSize = theme.CaptionSize;
        title.FontSize = theme.TitleSize;
        title.TextColor = theme.TextPrimary;
        metadata.FontSize = theme.CaptionSize + 1;
        metadata.TextColor = theme.TextSecondary;
        description.FontSize = theme.BodySize;
        description.TextColor = theme.TextPrimary.WithAlpha(0.86f);
        eyebrow.TextColor = theme.Accent;

        copy = new VerticalStackLayout
        {
            Spacing = 14,
            MaximumWidthRequest = 1000,
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.End,
            Children = { eyebrow, logo, title, metadata, description, actions },
        };
        actions.HandlerChanged += (_, _) => AttachActionGuide();

        Actions.CollectionChanged += (_, _) => SyncActions();

        leadingScrim = new Grid { Background = theme.LeadingScrim, InputTransparent = true };
        bottomScrim = new Grid { Background = theme.BottomScrim, InputTransparent = true };
        root = new Grid
        {
            Children = { backdrop, leadingScrim, bottomScrim, copy, dots },
        };
        Content = root;
        UpdatePadding();
        UIView.Notifications.ObserveReduceMotionStatusDidChange((_, _) => Dispatcher.Dispatch(UpdateTimer));
        Loaded += (_, _) => UpdateTimer();
        Unloaded += (_, _) => StopTimer();
        // by handler rather than Loaded: a hero hosted as a ShelfStack header lives in a collection cell and never
        // raises Loaded
        HandlerChanged += (_, _) =>
        {
            TvFocus.Moved -= OnFocusMoved;
            if (Handler != null)
                TvFocus.Moved += OnFocusMoved;
            UpdateActionGuide();
        };
        Apply(false);
    }

    /// <summary>The title to show; bind it to <see cref="ShelfStack.FocusedMediaItem"/> to follow the focus.</summary>
    public ITvMediaItem? Item
    {
        get => (ITvMediaItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    /// <summary>Titles to page through with <see cref="AutoAdvance"/> (the first shows while <see cref="Item"/> is null).</summary>
    public IEnumerable? Items
    {
        get => (IEnumerable?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <summary>Turns <see cref="Items"/> that aren't <see cref="ITvMediaItem"/> into one.</summary>
    public Func<object, ITvMediaItem>? ItemMapper
    {
        get => (Func<object, ITvMediaItem>?)GetValue(ItemMapperProperty);
        set => SetValue(ItemMapperProperty, value);
    }

    /// <summary>Page through <see cref="Items"/> every <see cref="AdvanceInterval"/> (never under Reduce Motion).</summary>
    public bool AutoAdvance
    {
        get => (bool)GetValue(AutoAdvanceProperty);
        set => SetValue(AutoAdvanceProperty, value);
    }

    public TimeSpan AdvanceInterval
    {
        get => (TimeSpan)GetValue(AdvanceIntervalProperty);
        set => SetValue(AdvanceIntervalProperty, value);
    }

    /// <summary>
    /// Whether the hero draws its artwork and scrims (the default). Turn it off when the page draws the artwork
    /// full screen behind everything and the hero only carries the text and actions (e.g. as a ShelfStack header).
    /// </summary>
    public bool ShowsArtwork
    {
        get => (bool)GetValue(ShowsArtworkProperty);
        set => SetValue(ShowsArtworkProperty, value);
    }

    /// <summary>A slow zoom across the artwork (never under Reduce Motion). On by default.</summary>
    public bool KenBurns
    {
        get => (bool)GetValue(KenBurnsProperty);
        set => SetValue(KenBurnsProperty, value);
    }

    /// <summary>Overrides the item's eyebrow (the small line above the title).</summary>
    public string? Eyebrow
    {
        get => (string?)GetValue(EyebrowProperty);
        set => SetValue(EyebrowProperty, value);
    }

    /// <summary>Overrides the item's title.</summary>
    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Overrides the item's title logo: shown instead of the title text.</summary>
    public string? LogoImage
    {
        get => (string?)GetValue(LogoImageProperty);
        set => SetValue(LogoImageProperty, value);
    }

    /// <summary>Overrides the item's metadata line.</summary>
    public string? Metadata
    {
        get => (string?)GetValue(MetadataProperty);
        set => SetValue(MetadataProperty, value);
    }

    /// <summary>Overrides the item's description.</summary>
    public string? Description
    {
        get => (string?)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>Overrides the item's artwork (its backdrop, or its image).</summary>
    public string? Image
    {
        get => (string?)GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

    /// <summary>The eyebrow's colour (the theme's accent by default).</summary>
    public Color? EyebrowColor
    {
        get => (Color?)GetValue(EyebrowColorProperty);
        set => SetValue(EyebrowColorProperty, value);
    }

    /// <summary>Space around the text (the theme's gutters by default).</summary>
    public Thickness ContentPadding
    {
        get => (Thickness)GetValue(ContentPaddingProperty);
        set => SetValue(ContentPaddingProperty, value);
    }

    /// <summary>The views in the action row under the description, e.g. <see cref="CaptionButton"/>s or Buttons.</summary>
    public ObservableCollection<View> Actions { get; } = [];

    /// <summary>The title showing now (the item, or the auto-advance page).</summary>
    public ITvMediaItem? Current => Item ?? (pages.Count > 0 ? pages[page % pages.Count] : null);

    static void Refresh(BindableObject bindable, object oldValue, object newValue) => ((HeroBanner)bindable).Apply(false);

    void SyncActions()
    {
        actions.Children.Clear();
        foreach (var action in Actions)
            actions.Children.Add(action);
        actions.IsVisible = Actions.Count > 0;
        if (lastAction != null && !Actions.Contains(lastAction))
            lastAction = null;
        UpdateActionGuide();
    }

    void OnFocusMoved()
    {
        var focused = Actions.FirstOrDefault(TvFocus.IsWithin);
        if (focused != null)
            lastAction = focused;
        UpdateActionGuide(focused != null);
    }

    /// <summary>The action the focus comes back to: the one last used, or the first.</summary>
    internal View? PreferredAction => lastAction ?? Actions.FirstOrDefault(a => a.IsVisible && a.IsEnabled);

    /// <summary>Off when a ShelfStack hosts the hero as its header and brings the focus back to the action itself.</summary>
    internal bool UsesActionGuide
    {
        get => usesActionGuide;
        set
        {
            usesActionGuide = value;
            UpdateActionGuide();
        }
    }

    bool usesActionGuide = true;

    void AttachActionGuide()
    {
        actionGuide?.OwningView?.RemoveLayoutGuide(actionGuide);
        actionGuide = null;
        if (actions.Handler?.PlatformView is UIView row)
        {
            actionGuide = new UIFocusGuide { Enabled = false };
            row.AddLayoutGuide(actionGuide);
            NSLayoutConstraint.ActivateConstraints(
            [
                actionGuide.LeadingAnchor.ConstraintEqualTo(row.LeadingAnchor),
                actionGuide.TrailingAnchor.ConstraintEqualTo(row.TrailingAnchor),
                actionGuide.TopAnchor.ConstraintEqualTo(row.TopAnchor),
                actionGuide.BottomAnchor.ConstraintEqualTo(row.BottomAnchor),
            ]);
        }
        UpdateActionGuide();
    }

    void UpdateActionGuide(bool focusInRow = false)
    {
        if (actionGuide == null)
            return;
        var target = focusInRow || !usesActionGuide ? null : PreferredAction?.Handler?.PlatformView as UIView;
        actionGuide.PreferredFocusEnvironments = target == null ? [] : [target];
        actionGuide.Enabled = target != null;
    }

    void UpdateArtworkVisibility()
    {
        backdrop.IsVisible = ShowsArtwork;
        leadingScrim.IsVisible = ShowsArtwork;
        bottomScrim.IsVisible = ShowsArtwork;
    }

    void UpdatePadding()
    {
        var padding = ContentPadding;
        var theme = TvTheme.Current;
        copy.Margin = padding.Left < 0
            ? new Thickness(theme.Gutter, theme.TopGutter, theme.Gutter, theme.TopGutter + 20)
            : padding;
        dots.Margin = new Thickness(0, 0, copy.Margin.Right, copy.Margin.Bottom + 12);
    }

    void OnItemChanged()
    {
        Apply(true);
        // following the focus: the timer starts over so the hero doesn't page away from what's focused
        UpdateTimer();
    }

    void OnItemsChanged()
    {
        if (observedItems != null)
            observedItems.CollectionChanged -= OnItemsCollectionChanged;
        observedItems = Items as INotifyCollectionChanged;
        if (observedItems != null)
            observedItems.CollectionChanged += OnItemsCollectionChanged;
        LoadPages();
    }

    void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => LoadPages();

    void LoadPages()
    {
        pages.Clear();
        foreach (var item in Items ?? Array.Empty<object>())
        {
            var mapped = TvMediaItems.Map(item, ItemMapper);
            if (mapped != null)
                pages.Add(mapped);
        }
        page = 0;
        BuildDots();
        Apply(true);
        UpdateTimer();
    }

    void BuildDots()
    {
        dots.Children.Clear();
        for (var i = 0; i < pages.Count; i++)
        {
            dots.Children.Add(new RoundRectangle
            {
                CornerRadius = 5,
                HeightRequest = 10,
                WidthRequest = 10,
                Fill = new SolidColorBrush(Colors.White),
                StrokeThickness = 0,
                InputTransparent = true,
            });
        }
        UpdateDots();
    }

    void UpdateDots()
    {
        dots.IsVisible = AutoAdvance && Item == null && pages.Count > 1;
        for (var i = 0; i < dots.Children.Count; i++)
        {
            if (dots.Children[i] is RoundRectangle dot)
            {
                var active = i == page % Math.Max(1, pages.Count);
                dot.WidthRequest = active ? 32 : 10;
                dot.Opacity = active ? 1 : 0.4;
            }
        }
    }

    void Apply(bool animated)
    {
        var item = Current;
        var theme = TvTheme.Current;
        var logoSource = LogoImage ?? item?.LogoImage;
        var text = Title ?? item?.Title;
        backdrop.Source = Image ?? item?.BackdropImage ?? item?.Image;
        logo.Source = logoSource;
        logo.IsVisible = !string.IsNullOrWhiteSpace(logoSource);

        void Texts()
        {
            var eyebrowText = Eyebrow ?? item?.Eyebrow;
            eyebrow.Text = eyebrowText?.ToUpperInvariant();
            eyebrow.IsVisible = !string.IsNullOrWhiteSpace(eyebrowText);
            eyebrow.TextColor = EyebrowColor ?? theme.Accent;
            title.Text = text;
            title.IsVisible = !logo.IsVisible && !string.IsNullOrWhiteSpace(text);
            var meta = Metadata ?? item?.Metadata ?? item?.Subtitle;
            metadata.Text = meta;
            metadata.IsVisible = !string.IsNullOrWhiteSpace(meta);
            var about = Description ?? item?.Description;
            description.Text = about;
            description.IsVisible = !string.IsNullOrWhiteSpace(about);
            SemanticProperties.SetDescription(copy, string.Join(". ", new[] { eyebrowText, text, meta, about }.Where(x => !string.IsNullOrWhiteSpace(x))));
        }

        var changed = !ReferenceEquals(shown, item);
        shown = item;
        // the text cross-dissolves with the artwork (a quick fade, not a slide: fine under Reduce Motion)
        if (animated && changed && copy.Handler?.PlatformView is UIView platform && platform.Window != null)
            UIView.Transition(platform, 0.45, UIViewAnimationOptions.TransitionCrossDissolve | UIViewAnimationOptions.AllowUserInteraction, Texts, null!);
        else
            Texts();
        UpdateDots();
    }

    void UpdateTimer()
    {
        var run = AutoAdvance && IsLoaded && Item == null && pages.Count > 1 && !UIAccessibility.IsReduceMotionEnabled;
        if (!run)
        {
            StopTimer();
            UpdateDots();
            return;
        }
        if (timer == null)
        {
            timer = Dispatcher.CreateTimer();
            timer.Tick += (_, _) => Advance();
        }
        timer.Stop();
        timer.Interval = AdvanceInterval;
        timer.Start();
        UpdateDots();
    }

    void StopTimer() => timer?.Stop();

    /// <summary>Shows the next of <see cref="Items"/>.</summary>
    public void Advance()
    {
        if (pages.Count == 0)
            return;
        page = (page + 1) % pages.Count;
        Apply(true);
    }
}
