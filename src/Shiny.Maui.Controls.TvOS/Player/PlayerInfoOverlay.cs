using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Platform.TvOS;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// A tab of the <see cref="PlayerInfoOverlay"/>: the description (<see cref="Info"/>), a row of choices such as
/// subtitle or audio tracks (<see cref="Choices"/>), or a view of your own (<see cref="Custom"/>).
/// </summary>
public class PlayerOverlayTab : BindableObject
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(PlayerOverlayTab), "");
    public static readonly BindableProperty OptionsProperty = BindableProperty.Create(nameof(Options), typeof(IReadOnlyList<string>), typeof(PlayerOverlayTab));
    public static readonly BindableProperty SelectedOptionProperty = BindableProperty.Create(nameof(SelectedOption), typeof(int), typeof(PlayerOverlayTab), 0, BindingMode.TwoWay);
    public static readonly BindableProperty ContentProperty = BindableProperty.Create(nameof(Content), typeof(View), typeof(PlayerOverlayTab));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The choices (Off, English, Français...): Left/Right move between them, Select picks one.</summary>
    public IReadOnlyList<string>? Options
    {
        get => (IReadOnlyList<string>?)GetValue(OptionsProperty);
        set => SetValue(OptionsProperty, value);
    }

    public int SelectedOption
    {
        get => (int)GetValue(SelectedOptionProperty);
        set => SetValue(SelectedOptionProperty, value);
    }

    /// <summary>A view of your own for the tab's body (chapters, episodes, a "start over" button...).</summary>
    public View? Content
    {
        get => (View?)GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    /// <summary>Select picked an option (its index).</summary>
    public event EventHandler<int>? OptionSelected;

    internal void RaiseOptionSelected(int index) => OptionSelected?.Invoke(this, index);

    /// <summary>The description tab.</summary>
    public static PlayerOverlayTab Info(string title = "Info") => new() { Title = title };

    /// <summary>A row of choices, such as subtitle or audio tracks.</summary>
    public static PlayerOverlayTab Choices(string title, IReadOnlyList<string> options, int selected = 0) =>
        new() { Title = title, Options = options, SelectedOption = selected };

    /// <summary>A tab whose body is <paramref name="content"/>.</summary>
    public static PlayerOverlayTab Custom(string title, View content) => new() { Title = title, Content = content };
}

public sealed class PlayerOverlayOptionEventArgs(PlayerOverlayTab tab, int index) : EventArgs
{
    public PlayerOverlayTab Tab { get; } = tab;
    public int Index { get; } = index;
    public string? Option => Tab.Options?.ElementAtOrDefault(Index);
}

/// <summary>
/// The info panel that slides up over video, in the Apple TV player's style: title, subtitle, metadata pills, a
/// <see cref="TransportBar"/>, and a tab row (Info / Subtitles / Audio / your own) whose body shows the description,
/// a row of choices or your view. It hides itself after <see cref="AutoHideDelay"/> without a press.
/// Lay it over the whole player. While it's hidden it holds the focus itself: Select, Down or a swipe bring it up,
/// Left/Right skip back and forward (raising the transport bar's SeekRequested). Play/Pause raises
/// <see cref="PlayPausePressed"/> either way. While it shows, Menu puts it away.
/// </summary>
public class PlayerInfoOverlay : Layout
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(PlayerInfoOverlay), null, propertyChanged: (b, _, _) => ((PlayerInfoOverlay)b).UpdateText());
    public static readonly BindableProperty SubtitleProperty = BindableProperty.Create(nameof(Subtitle), typeof(string), typeof(PlayerInfoOverlay), null, propertyChanged: (b, _, _) => ((PlayerInfoOverlay)b).UpdateText());
    public static readonly BindableProperty DescriptionProperty = BindableProperty.Create(nameof(Description), typeof(string), typeof(PlayerInfoOverlay), null, propertyChanged: (b, _, _) => ((PlayerInfoOverlay)b).UpdateText());
    public static readonly BindableProperty PillsProperty = BindableProperty.Create(nameof(Pills), typeof(IReadOnlyList<string>), typeof(PlayerInfoOverlay), null, propertyChanged: (b, _, _) => ((PlayerInfoOverlay)b).UpdatePills());
    public static readonly BindableProperty TabsProperty = BindableProperty.Create(nameof(Tabs), typeof(IReadOnlyList<PlayerOverlayTab>), typeof(PlayerInfoOverlay), null, propertyChanged: (b, _, _) => ((PlayerInfoOverlay)b).UpdateTabs());
    public static readonly BindableProperty SelectedTabIndexProperty = BindableProperty.Create(nameof(SelectedTabIndex), typeof(int), typeof(PlayerInfoOverlay), 0, BindingMode.TwoWay, propertyChanged: (b, _, _) => ((PlayerInfoOverlay)b).UpdateBody());
    public static readonly BindableProperty IsShownProperty = BindableProperty.Create(nameof(IsShown), typeof(bool), typeof(PlayerInfoOverlay), false, BindingMode.TwoWay, propertyChanged: (b, _, _) => ((PlayerInfoOverlay)b).Apply(true));
    public static readonly BindableProperty AutoHideDelayProperty = BindableProperty.Create(nameof(AutoHideDelay), typeof(TimeSpan), typeof(PlayerInfoOverlay), TimeSpan.FromSeconds(6), propertyChanged: (b, _, _) => ((PlayerInfoOverlay)b).RestartHideTimer());

    readonly Grid scrim = new() { InputTransparent = true, Opacity = 0 };
    readonly Grid panel = new() { Opacity = 0 };
    readonly TvGlassView glass = new() { GlassStyle = TvGlassStyle.Dark, CornerRadius = 44, Tint = Colors.Black.WithAlpha(0.28f), BorderColor = Colors.White.WithAlpha(0.1f) };
    readonly Label subtitleLabel = new() { FontSize = 23, FontAttributes = FontAttributes.Bold, CharacterSpacing = 1.5, TextColor = Colors.White.WithAlpha(0.62f) };
    readonly Label titleLabel = new() { FontSize = 50, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, LineBreakMode = LineBreakMode.TailTruncation, MaxLines = 1 };
    readonly HorizontalStackLayout pillsRow = new() { Spacing = 12, Margin = new Thickness(0, 16, 0, 0) };
    readonly TvTabStrip tabStrip = new() { FontSize = 26, Margin = new Thickness(-6, 30, 0, 0) };
    readonly ContentView body = new() { HeightRequest = 100, Margin = new Thickness(0, 18, 0, 0) };
    readonly Label descriptionLabel = new() { FontSize = 27, TextColor = Colors.White.WithAlpha(0.78f), MaxLines = 3, LineBreakMode = LineBreakMode.TailTruncation, LineHeight = 1.15 };
    NSTimer? hideTimer;
    TvTabStrip? optionsStrip;

    public PlayerInfoOverlay()
    {
        Transport = new TransportBar { Margin = new Thickness(0, 34, 0, 0) };
        Transport.ScrubChanged += (_, _) => RestartHideTimer();

        scrim.Background = new LinearGradientBrush(
            [
                new GradientStop(Colors.Transparent, 0.35f),
                new GradientStop(Colors.Black.WithAlpha(0.55f), 0.75f),
                new GradientStop(Colors.Black.WithAlpha(0.8f), 1f),
            ],
            new Point(0, 0), new Point(0, 1));

        panel.Children.Add(glass);
        panel.Children.Add(new VerticalStackLayout
        {
            Padding = new Thickness(60, 46, 60, 40),
            Children = { subtitleLabel, titleLabel, pillsRow, Transport, tabStrip, body },
        });
        tabStrip.SelectionChanged += (_, e) => SelectedTabIndex = e.NewIndex;

        Children.Add(scrim);
        Children.Add(panel);

        Loaded += OnLoaded;
        Unloaded += (_, _) => StopHideTimer();
        UpdateText();
        UpdateTabs();
    }

    /// <summary>The panel's scrub bar: bind Position, Duration, BufferedPosition, Chapters, IsLive and handle SeekRequested on it.</summary>
    public TransportBar Transport { get; }

    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>The line over the title (a series and episode, a channel).</summary>
    public string? Subtitle
    {
        get => (string?)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    /// <summary>What the Info tab says.</summary>
    public string? Description
    {
        get => (string?)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>Metadata pills beside each other under the title: "TV-14", "4K", "Dolby Vision", "CC"...</summary>
    public IReadOnlyList<string>? Pills
    {
        get => (IReadOnlyList<string>?)GetValue(PillsProperty);
        set => SetValue(PillsProperty, value);
    }

    /// <summary>The tab row. Without tabs the panel has a single Info tab and no row.</summary>
    public IReadOnlyList<PlayerOverlayTab>? Tabs
    {
        get => (IReadOnlyList<PlayerOverlayTab>?)GetValue(TabsProperty);
        set => SetValue(TabsProperty, value);
    }

    public int SelectedTabIndex
    {
        get => (int)GetValue(SelectedTabIndexProperty);
        set => SetValue(SelectedTabIndexProperty, value);
    }

    /// <summary>Whether the panel is up. Setting it slides the panel in or out (as <see cref="Show"/> and <see cref="Hide"/> do).</summary>
    public bool IsShown
    {
        get => (bool)GetValue(IsShownProperty);
        set => SetValue(IsShownProperty, value);
    }

    /// <summary>How long the panel stays up without a press or swipe (6 seconds by default; zero keeps it up).</summary>
    public TimeSpan AutoHideDelay
    {
        get => (TimeSpan)GetValue(AutoHideDelayProperty);
        set => SetValue(AutoHideDelayProperty, value);
    }

    /// <summary>Play/Pause was pressed (the panel stays as it is; during a scrub it commits the scrub instead).</summary>
    public event EventHandler? PlayPausePressed;

    /// <summary>An option of a Choices tab was picked.</summary>
    public event EventHandler<PlayerOverlayOptionEventArgs>? OptionSelected;

    /// <summary>Slides the panel up and puts the focus on the transport bar.</summary>
    public void Show() => IsShown = true;

    /// <summary>Slides the panel away; the overlay keeps the focus to bring it back.</summary>
    public void Hide() => IsShown = false;

    protected override ILayoutManager CreateLayoutManager() => new PlayerInfoOverlayLayout(this);

    internal View Scrim => scrim;
    internal View Panel => panel;

    // ── Content ─────────────────────────────────────────────────────────

    void UpdateText()
    {
        titleLabel.Text = Title;
        titleLabel.IsVisible = !string.IsNullOrEmpty(Title);
        subtitleLabel.Text = Subtitle?.ToUpperInvariant();
        subtitleLabel.IsVisible = !string.IsNullOrEmpty(Subtitle);
        descriptionLabel.Text = Description;
    }

    void UpdatePills()
    {
        pillsRow.Children.Clear();
        foreach (var text in Pills ?? [])
            pillsRow.Children.Add(Pill(text));
        pillsRow.IsVisible = pillsRow.Children.Count > 0;
    }

    static Border Pill(string text) => new()
    {
        Stroke = Colors.White.WithAlpha(0.55f),
        StrokeThickness = 1.5,
        StrokeShape = new RoundRectangle { CornerRadius = 8 },
        Padding = new Thickness(12, 3),
        VerticalOptions = LayoutOptions.Center,
        Content = new Label { Text = text, FontSize = 19, FontAttributes = FontAttributes.Bold, TextColor = Colors.White.WithAlpha(0.85f) },
    };

    IReadOnlyList<PlayerOverlayTab> EffectiveTabs => Tabs is { Count: > 0 } tabs ? tabs : [PlayerOverlayTab.Info()];

    void UpdateTabs()
    {
        var tabs = EffectiveTabs;
        tabStrip.Items = tabs.Select(t => t.Title).ToList();
        tabStrip.IsVisible = Tabs is { Count: > 0 };
        tabStrip.SelectedIndex = Math.Clamp(SelectedTabIndex, 0, tabs.Count - 1);
        UpdateBody();
    }

    void UpdateBody()
    {
        var tabs = EffectiveTabs;
        var tab = tabs[Math.Clamp(SelectedTabIndex, 0, tabs.Count - 1)];
        tabStrip.SelectedIndex = SelectedTabIndex;

        View view;
        if (tab.Content != null)
        {
            view = tab.Content;
            optionsStrip = null;
        }
        else if (tab.Options is { Count: > 0 } options)
        {
            var strip = new TvTabStrip
            {
                Items = options,
                SelectedIndex = Math.Clamp(tab.SelectedOption, 0, options.Count - 1),
                SelectionFollowsFocus = false,
                FontSize = 25,
                Margin = new Thickness(-6, 0, 0, 0),
                VerticalOptions = LayoutOptions.Start,
            };
            strip.SelectionChanged += (_, e) =>
            {
                tab.SelectedOption = e.NewIndex;
                tab.RaiseOptionSelected(e.NewIndex);
                OptionSelected?.Invoke(this, new PlayerOverlayOptionEventArgs(tab, e.NewIndex));
                RestartHideTimer();
            };
            optionsStrip = strip;
            view = strip;
        }
        else
        {
            view = descriptionLabel;
            optionsStrip = null;
        }

        if (body.Content == view)
            return;
        body.Content = view;
        if (body.Handler?.PlatformView is UIView native)
        {
            native.Alpha = 0;
            PlayerNavMotion.Ease(0.25, () => native.Alpha = 1);
        }
    }

    // ── Showing and hiding ──────────────────────────────────────────────

    void OnLoaded(object? sender, EventArgs e)
    {
        Apply(false);
        // the player's own focus: the transport bar when the panel's up, the overlay itself when it's not
        NSTimer.CreateScheduledTimer(0.2, false, _ => FocusForState());
    }

    void FocusForState()
    {
        if (IsShown)
            TvFocus.Focus(Transport);
        else if (Handler?.PlatformView is UIView native)
            TvOSFocusSystem.RequestFocus(native);
    }

    double HiddenOffset => panel.Height > 0 ? panel.Height + 120 : 700;

    void Apply(bool animated)
    {
        var shown = IsShown;
        var container = Handler?.PlatformView as PlayerInfoOverlayView;
        var hadFocus = container != null && TvFocus.IsWithin(this);
        if (container != null)
            container.Shown = shown;
        if (panel.Handler?.PlatformView is UIView panelView)
            panelView.UserInteractionEnabled = shown;

        var offset = shown || PlayerNavMotion.ReduceMotion ? 0 : HiddenOffset;
        void Set()
        {
            panel.TranslationY = offset;
            panel.Opacity = shown ? 1 : 0;
            scrim.Opacity = shown ? 1 : 0;
        }

        if (!animated || container == null)
            Set();
        else if (shown)
            PlayerNavMotion.Spring(0.55, Set);
        else
            PlayerNavMotion.Ease(0.35, Set);

        if (shown)
        {
            RestartHideTimer();
            if (container != null)
                TvFocus.Focus(Transport);
        }
        else
        {
            StopHideTimer();
            Transport.CancelScrub();
            if (hadFocus && container != null)
                TvOSFocusSystem.RequestFocus(container);
        }
    }

    internal void RestartHideTimer()
    {
        StopHideTimer();
        if (!IsShown || AutoHideDelay <= TimeSpan.Zero)
            return;
        hideTimer = NSTimer.CreateScheduledTimer(AutoHideDelay.TotalSeconds, false, _ =>
        {
            // never while scrubbing: the scrub's commit or cancel restarts the clock
            if (Transport.IsScrubbing)
                RestartHideTimer();
            else
                Hide();
        });
    }

    void StopHideTimer()
    {
        hideTimer?.Invalidate();
        hideTimer = null;
    }

    // ── From the native container ───────────────────────────────────────

    internal bool OnRemote(UIPressType type)
    {
        if (IsShown)
        {
            RestartHideTimer();
            switch (type)
            {
                case UIPressType.Menu:
                    Hide();
                    return true;
                // play and pause work with the panel up too (a scrub's transport bar takes the press first, to commit)
                case UIPressType.PlayPause:
                    PlayPausePressed?.Invoke(this, EventArgs.Empty);
                    return true;
                default:
                    return false;
            }
        }

        switch (type)
        {
            case UIPressType.Select or UIPressType.DownArrow or UIPressType.UpArrow:
                Show();
                return true;
            case UIPressType.LeftArrow or UIPressType.RightArrow:
                Transport.Skip(type == UIPressType.RightArrow ? 1 : -1);
                Show();
                return true;
            case UIPressType.PlayPause:
                PlayPausePressed?.Invoke(this, EventArgs.Empty);
                return true;
            default:
                return false;
        }
    }

    internal UIView? PreferredFocus =>
        IsShown ? Transport.Handler?.PlatformView as UIView : null;
}

/// <summary>Arranges the overlay: the scrim over everything, the panel along the bottom inside the title-safe area.</summary>
class PlayerInfoOverlayLayout(PlayerInfoOverlay overlay) : ILayoutManager
{
    public Size Measure(double widthConstraint, double heightConstraint)
    {
        var width = double.IsInfinity(widthConstraint) ? 1920 : widthConstraint;
        var height = double.IsInfinity(heightConstraint) ? 1080 : heightConstraint;
        var panelWidth = Math.Max(0, width - TvTheme.Current.Gutter * 2);
        ((IView)overlay.Scrim).Measure(width, height);
        ((IView)overlay.Panel).Measure(panelWidth, height);
        return new Size(width, height);
    }

    public Size ArrangeChildren(Rect bounds)
    {
        var gutter = TvTheme.Current.Gutter;
        var panelWidth = Math.Max(0, bounds.Width - gutter * 2);
        var panelHeight = ((IView)overlay.Panel).Measure(panelWidth, bounds.Height).Height;
        ((IView)overlay.Scrim).Arrange(bounds);
        ((IView)overlay.Panel).Arrange(new Rect(bounds.X + gutter, bounds.Bottom - TvTheme.Current.TopGutter - panelHeight, panelWidth, panelHeight));
        return bounds.Size;
    }
}

/// <summary>The overlay's native container: holds the focus while the panel is hidden, and takes Menu while it shows.</summary>
public class PlayerInfoOverlayView : TvOSContainerView
{
    readonly HashSet<UIPressType> taken = [];

    protected PlayerInfoOverlayView(ObjCRuntime.NativeHandle handle) : base(handle) { }

    public PlayerInfoOverlayView()
    {
        TvOSFocusEffect.SetStyle(this, new TvOSFocusStyle { Kind = TvOSFocusKind.None });
        AddGestureRecognizer(new UIPanGestureRecognizer(OnPan) { AllowedTouchTypes = [new NSNumber((long)UITouchType.Indirect)] });
        IsAccessibilityElement = false;
    }

    internal WeakReference<PlayerInfoOverlay>? Overlay { get; set; }

    PlayerInfoOverlay? Target => Overlay != null && Overlay.TryGetTarget(out var overlay) ? overlay : null;

    public bool Shown { get; set; }

    public override bool CanBecomeFocused => !Shown && UserInteractionEnabled && !Hidden;

    public override IUIFocusEnvironment[] PreferredFocusEnvironments =>
        Target?.PreferredFocus is { } preferred ? [preferred] : base.PreferredFocusEnvironments;

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        if (Shown)
            Target?.RestartHideTimer();
    }

    void OnPan(UIPanGestureRecognizer pan)
    {
        if (!Shown && Focused && pan.State == UIGestureRecognizerState.Began)
            Target?.Show();
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var passed = presses.ToArray().Where(p => !Take(p.Type)).ToArray();
        if (passed.Length > 0)
            base.PressesBegan(new NSSet<UIPress>(passed), evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var passed = presses.ToArray().Where(p => !taken.Remove(p.Type)).ToArray();
        if (passed.Length > 0)
            base.PressesEnded(new NSSet<UIPress>(passed), evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var passed = presses.ToArray().Where(p => !taken.Remove(p.Type)).ToArray();
        if (passed.Length > 0)
            base.PressesCancelled(new NSSet<UIPress>(passed), evt);
    }

    bool Take(UIPressType type)
    {
        var handled = Target?.OnRemote(type) == true;
        if (handled)
            taken.Add(type);
        return handled;
    }
}

public class PlayerInfoOverlayHandler : LayoutHandler
{
    protected override TvOSContainerView CreatePlatformView() => new PlayerInfoOverlayView();

    protected override void ConnectHandler(TvOSContainerView platformView)
    {
        base.ConnectHandler(platformView);
        if (platformView is PlayerInfoOverlayView view && VirtualView is PlayerInfoOverlay overlay)
        {
            view.Overlay = new WeakReference<PlayerInfoOverlay>(overlay);
            view.Shown = overlay.IsShown;
        }
    }

    protected override void DisconnectHandler(TvOSContainerView platformView)
    {
        if (platformView is PlayerInfoOverlayView view)
            view.Overlay = null;
        base.DisconnectHandler(platformView);
    }
}
