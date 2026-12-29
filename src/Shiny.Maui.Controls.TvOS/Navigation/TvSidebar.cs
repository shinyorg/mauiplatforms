using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Layouts;
using Microsoft.Maui.Platform.TvOS;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>A destination in a <see cref="TvSidebar"/>: an SF Symbol (or a monogram) and a title, and the view it shows.</summary>
public class TvSidebarItem : BindableObject
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(TvSidebarItem), "", propertyChanged: OnLookChanged);
    public static readonly BindableProperty SymbolProperty = BindableProperty.Create(nameof(Symbol), typeof(string), typeof(TvSidebarItem), null, propertyChanged: OnLookChanged);
    public static readonly BindableProperty MonogramProperty = BindableProperty.Create(nameof(Monogram), typeof(string), typeof(TvSidebarItem), null, propertyChanged: OnLookChanged);

    View? content;

    public TvSidebarItem() { }

    public TvSidebarItem(string title, string symbol, Func<View>? contentTemplate = null)
    {
        Title = title;
        Symbol = symbol;
        ContentTemplate = contentTemplate;
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>An SF Symbol name ("house", "magnifyingglass", "tv", "gearshape"...).</summary>
    public string? Symbol
    {
        get => (string?)GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    /// <summary>Initials in a circle instead of a symbol: a profile.</summary>
    public string? Monogram
    {
        get => (string?)GetValue(MonogramProperty);
        set => SetValue(MonogramProperty, value);
    }

    /// <summary>The view shown while this item is selected (or use <see cref="ContentTemplate"/> to build it on first use).</summary>
    public View? Content
    {
        get => content;
        set => content = value;
    }

    /// <summary>Builds <see cref="Content"/> the first time the item is selected; the view is kept after that.</summary>
    public Func<View>? ContentTemplate { get; set; }

    /// <summary>Items without content are not selected by focus; Select on them raises <see cref="TvSidebar.ItemInvoked"/>.</summary>
    public bool HasContent => content != null || ContentTemplate != null;

    internal View? Resolve() => content ??= ContentTemplate?.Invoke();

    internal event Action? LookChanged;

    static void OnLookChanged(BindableObject bindable, object? oldValue, object? newValue) =>
        ((TvSidebarItem)bindable).LookChanged?.Invoke();
}

public sealed class TvSidebarSelectionChangedEventArgs(TvSidebarItem? oldItem, TvSidebarItem? newItem) : EventArgs
{
    public TvSidebarItem? OldItem { get; } = oldItem;
    public TvSidebarItem? NewItem { get; } = newItem;
}

/// <summary>
/// The tvOS 18 sidebar. Collapsed it's a slim column of icons beside the content; when the focus moves into it, it
/// widens over the dimmed content to show the titles, and folds back when the focus leaves. Focusing an item selects
/// it and swaps the content, as Apple's apps do. Moving Left from anywhere in the content reaches the sidebar (on the
/// selected item), and Right from any item goes back to the content (where the focus was). <see cref="Header"/> sits
/// at the top (a profile monogram) and <see cref="FooterItems"/> at the bottom (Settings). A page's first focus goes to
/// the content; a move into the sidebar from a view outside it (a header row above it) stays in the sidebar.
/// </summary>
public class TvSidebar : Layout
{
    public static readonly BindableProperty SelectedItemProperty = BindableProperty.Create(nameof(SelectedItem), typeof(TvSidebarItem), typeof(TvSidebar), null, BindingMode.TwoWay, propertyChanged: OnSelectedItemChanged);
    public static readonly BindableProperty HeaderProperty = BindableProperty.Create(nameof(Header), typeof(TvSidebarItem), typeof(TvSidebar), null, propertyChanged: OnHeaderChanged);
    public static readonly BindableProperty CollapsedWidthProperty = BindableProperty.Create(nameof(CollapsedWidth), typeof(double), typeof(TvSidebar), 150d, propertyChanged: (b, _, _) => ((TvSidebar)b).OnMetricsChanged());
    public static readonly BindableProperty ContentUnderSidebarProperty = BindableProperty.Create(nameof(ContentUnderSidebar), typeof(bool), typeof(TvSidebar), false, propertyChanged: (b, _, _) => ((TvSidebar)b).InvalidateMeasure());
    public static readonly BindableProperty ExpandedWidthProperty = BindableProperty.Create(nameof(ExpandedWidth), typeof(double), typeof(TvSidebar), 460d, propertyChanged: (b, _, _) => ((TvSidebar)b).OnMetricsChanged());

    static readonly BindablePropertyKey IsExpandedPropertyKey = BindableProperty.CreateReadOnly(nameof(IsExpanded), typeof(bool), typeof(TvSidebar), false);
    public static readonly BindableProperty IsExpandedProperty = IsExpandedPropertyKey.BindableProperty;

    readonly ContentView contentHost = new();

    public TvSidebar()
    {
        Items.CollectionChanged += OnItemsChanged;
        FooterItems.CollectionChanged += OnItemsChanged;
        Children.Add(contentHost);
        Loaded += (_, _) =>
        {
            if (SelectedItem == null)
                SelectedItem = Items.Concat(FooterItems).Concat(Header == null ? [] : new[] { Header }).FirstOrDefault(i => i.HasContent);
            SyncRail();
        };
    }

    /// <summary>The destinations, top to bottom.</summary>
    public ObservableCollection<TvSidebarItem> Items { get; } = [];

    /// <summary>Items at the bottom of the sidebar (Settings).</summary>
    public ObservableCollection<TvSidebarItem> FooterItems { get; } = [];

    /// <summary>The item at the top (a profile: give it a <see cref="TvSidebarItem.Monogram"/>).</summary>
    public TvSidebarItem? Header
    {
        get => (TvSidebarItem?)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public TvSidebarItem? SelectedItem
    {
        get => (TvSidebarItem?)GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    /// <summary>The width the folded sidebar keeps for itself; the content starts here (150 by default).</summary>
    public double CollapsedWidth
    {
        get => (double)GetValue(CollapsedWidthProperty);
        set => SetValue(CollapsedWidthProperty, value);
    }

    /// <summary>The sidebar's width while it has the focus (460 by default).</summary>
    public double ExpandedWidth
    {
        get => (double)GetValue(ExpandedWidthProperty);
        set => SetValue(ExpandedWidthProperty, value);
    }

    /// <summary>
    /// The content runs under the folded sidebar, edge to edge (for full-bleed heroes, as in the TV app); leave
    /// <see cref="CollapsedWidth"/> clear on the left of its text and rows. False (the default) starts the content
    /// beside the folded sidebar.
    /// </summary>
    public bool ContentUnderSidebar
    {
        get => (bool)GetValue(ContentUnderSidebarProperty);
        set => SetValue(ContentUnderSidebarProperty, value);
    }

    /// <summary>True while the focus is in the sidebar.</summary>
    public bool IsExpanded => (bool)GetValue(IsExpandedProperty);

    public event EventHandler<TvSidebarSelectionChangedEventArgs>? SelectionChanged;

    /// <summary>Select was pressed on an item.</summary>
    public event EventHandler<TvSidebarItem>? ItemInvoked;

    /// <summary>Puts the focus in the sidebar, on the selected item.</summary>
    public bool FocusSidebar() => (Handler?.PlatformView as TvSidebarView)?.FocusRail() == true;

    /// <summary>Puts the focus in the content.</summary>
    public bool FocusContent() => (Handler?.PlatformView as TvSidebarView)?.FocusContent() == true;

    internal IEnumerable<TvSidebarItem> AllItems =>
        (Header == null ? [] : new[] { Header }).Concat(Items).Concat(FooterItems);

    internal View ContentHost => contentHost;

    protected override ILayoutManager CreateLayoutManager() => new TvSidebarLayoutManager(this);

    void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // the first destination is selected from the start, so the content is there before the page shows
        if (SelectedItem == null && sender == Items)
            SelectedItem = Items.FirstOrDefault(i => i.HasContent);
        // a renamed item or a new symbol shows straight away
        foreach (var item in e.OldItems?.OfType<TvSidebarItem>() ?? [])
            item.LookChanged -= SyncRail;
        foreach (var item in e.NewItems?.OfType<TvSidebarItem>() ?? [])
            item.LookChanged += SyncRail;
        SyncRail();
    }

    void OnMetricsChanged()
    {
        InvalidateMeasure();
        SyncRail();
    }

    internal void SyncRail() => (Handler?.PlatformView as TvSidebarView)?.Sync(this);

    internal void SetExpanded(bool expanded) => SetValue(IsExpandedPropertyKey, expanded);

    internal void RaiseInvoked(TvSidebarItem item) => ItemInvoked?.Invoke(this, item);

    static void OnHeaderChanged(BindableObject bindable, object? oldValue, object? newValue)
    {
        var sidebar = (TvSidebar)bindable;
        if (oldValue is TvSidebarItem oldItem)
            oldItem.LookChanged -= sidebar.SyncRail;
        if (newValue is TvSidebarItem newItem)
            newItem.LookChanged += sidebar.SyncRail;
        sidebar.SyncRail();
    }

    static void OnSelectedItemChanged(BindableObject bindable, object? oldValue, object? newValue)
    {
        var sidebar = (TvSidebar)bindable;
        var item = newValue as TvSidebarItem;
        sidebar.SwapContent(item?.Resolve());
        sidebar.SyncRail();
        sidebar.SelectionChanged?.Invoke(sidebar, new TvSidebarSelectionChangedEventArgs(oldValue as TvSidebarItem, item));
    }

    void SwapContent(View? view)
    {
        if (contentHost.Content == view)
            return;
        contentHost.Content = view;
        if (contentHost.Handler?.PlatformView is not UIView native)
            return;
        native.Alpha = 0;
        PlayerNavMotion.Ease(0.3, () => native.Alpha = 1);
    }
}

class TvSidebarLayoutManager(TvSidebar sidebar) : ILayoutManager
{
    public Size Measure(double widthConstraint, double heightConstraint)
    {
        var width = double.IsInfinity(widthConstraint) ? 1920 : widthConstraint;
        var height = double.IsInfinity(heightConstraint) ? 1080 : heightConstraint;
        ((IView)sidebar.ContentHost).Measure(Math.Max(0, width - Inset), height);
        return new Size(width, height);
    }

    double Inset => sidebar.ContentUnderSidebar ? 0 : sidebar.CollapsedWidth;

    public Size ArrangeChildren(Rect bounds)
    {
        ((IView)sidebar.ContentHost).Arrange(new Rect(bounds.X + Inset, bounds.Y, Math.Max(0, bounds.Width - Inset), bounds.Height));
        return bounds.Size;
    }
}

/// <summary>One row of the sidebar: the icon (or monogram), the title, and the highlight behind them.</summary>
public class TvSidebarRowView : UIView
{
    readonly UIView highlight = new() { UserInteractionEnabled = false };
    readonly UIImageView icon = new() { ContentMode = UIViewContentMode.ScaleAspectFit };
    readonly UIView monogram = new() { UserInteractionEnabled = false, Hidden = true };
    readonly CAGradientLayer monogramFill = new();
    readonly UILabel monogramLabel = new() { TextAlignment = UITextAlignment.Center, TextColor = UIColor.White };
    readonly UILabel title = new() { Lines = 1 };
    bool pressing;

    public TvSidebarItem? Item { get; private set; }
    public Action<TvSidebarRowView>? Invoked { get; set; }

    public TvSidebarRowView()
    {
        AddSubviews(highlight, icon, monogram, title);
        monogram.Layer.AddSublayer(monogramFill);
        monogram.AddSubview(monogramLabel);
        monogram.ClipsToBounds = true;
        highlight.Layer.CornerRadius = 18;
        highlight.Layer.CornerCurve = CACornerCurve.Continuous;
        title.Font = PlayerNavMotion.Font(29, UIFontWeight.Semibold);
        monogramLabel.Font = PlayerNavMotion.Font(22, UIFontWeight.Bold);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public override bool CanBecomeFocused => UserInteractionEnabled && !Hidden;

    public void Bind(TvSidebarItem item, UIColor accent)
    {
        Item = item;
        title.Text = item.Title;
        AccessibilityLabel = item.Title;
        var hasMonogram = !string.IsNullOrWhiteSpace(item.Monogram);
        monogram.Hidden = !hasMonogram;
        icon.Hidden = hasMonogram;
        monogramLabel.Text = item.Monogram?.ToUpperInvariant();
        monogramFill.Colors = [accent.CGColor, UIColor.FromRGB(139, 92, 246).CGColor];
        monogramFill.StartPoint = new CGPoint(0, 0);
        monogramFill.EndPoint = new CGPoint(1, 1);
        icon.Image = PlayerNavMotion.Symbol(item.Symbol, 30)?.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
    }

    /// <summary>Lays the row out; the icon stays put as the sidebar widens, and the title fades in beside it.</summary>
    public void Arrange(CGRect frame, nfloat iconCenterX, bool expanded, bool focused, bool selected)
    {
        Frame = frame;
        highlight.Frame = Bounds;
        var size = (nfloat)(monogram.Hidden ? 36 : 54);
        var iconFrame = new CGRect(iconCenterX - frame.X - size / 2, (frame.Height - size) / 2, size, size);
        icon.Frame = iconFrame;
        monogram.Frame = iconFrame;
        monogram.Layer.CornerRadius = size / 2;
        monogramFill.Frame = monogram.Bounds;
        monogramLabel.Frame = monogram.Bounds;
        var titleX = iconCenterX - frame.X + 46;
        title.Frame = new CGRect(titleX, 0, Math.Max(0, (double)(frame.Width - titleX - 20)), frame.Height);
        title.Alpha = expanded ? 1 : 0;

        highlight.BackgroundColor = focused ? TvTheme.ToUI(TvTheme.Current.Focused)
            : selected ? UIColor.White.ColorWithAlpha(expanded ? 0.14f : 0.1f)
            : UIColor.Clear;
        var ink = focused ? TvTheme.ToUI(TvTheme.Current.OnFocused) : selected ? UIColor.White : UIColor.White.ColorWithAlpha(0.6f);
        icon.TintColor = ink;
        title.TextColor = ink;
        Transform = focused ? CGAffineTransform.MakeScale(1.04f, 1.04f) : CGAffineTransform.MakeIdentity();
        Layer.ShadowColor = UIColor.Black.CGColor;
        Layer.ShadowOpacity = focused ? 0.35f : 0;
        Layer.ShadowRadius = 16;
        Layer.ShadowOffset = new CGSize(0, 8);
        AccessibilityTraits = UIAccessibilityTrait.Button | (selected ? UIAccessibilityTrait.Selected : UIAccessibilityTrait.None);
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (presses.ToArray().Any(p => p.Type == UIPressType.Select))
        {
            pressing = true;
            return;
        }
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (pressing && presses.ToArray().Any(p => p.Type == UIPressType.Select))
        {
            pressing = false;
            Invoked?.Invoke(this);
            return;
        }
        base.PressesEnded(presses, evt);
    }
}

/// <summary>The sidebar's native container: the content, with the rail (glass panel, rows, dimming) over it.</summary>
public class TvSidebarView : TvOSContainerView
{
    const float RowHeight = 76;
    const float HeaderHeight = 86;
    const float Margin = 28;
    const float RowInset = 12;

    readonly UIView rail = new() { BackgroundColor = UIColor.Clear };
    readonly UIView dim = new() { BackgroundColor = UIColor.Black, Alpha = 0, UserInteractionEnabled = false };
    readonly UIVisualEffectView panel = new(UIBlurEffect.FromStyle(UIBlurEffectStyle.Dark)) { ClipsToBounds = true, UserInteractionEnabled = true };
    readonly UIView panelTint = new() { BackgroundColor = UIColor.Black.ColorWithAlpha(0.25f), UserInteractionEnabled = false };
    readonly UIFocusGuide guide = new();
    readonly UIFocusGuide contentGuide = new() { Enabled = false };
    readonly NSLayoutConstraint? guideWidth;
    readonly NSLayoutConstraint? contentGuideLeading;
    WeakReference<UIView>? lastContentFocus;
    readonly List<TvSidebarRowView> rows = [];
    TvSidebarRowView? header;
    readonly List<TvSidebarRowView> footers = [];
    TvSidebarRowView? focusedRow;
    bool expanded, requested;
    nfloat collapsedWidth = 150, expandedWidth = 460;

    protected TvSidebarView(ObjCRuntime.NativeHandle handle) : base(handle) { }

    public TvSidebarView()
    {
        TvOSFocusEffect.SetStyle(this, new TvOSFocusStyle { Kind = TvOSFocusKind.None });
        panel.Layer.CornerRadius = 36;
        panel.Layer.CornerCurve = CACornerCurve.Continuous;
        panel.Layer.BorderColor = UIColor.White.ColorWithAlpha(0.08f).CGColor;
        panel.Layer.BorderWidth = 1.5f;
        panel.ContentView.AddSubview(panelTint);
        rail.AddSubview(panel);

        // the guide covers the folded sidebar's column, top to bottom
        AddLayoutGuide(guide);
        guide.LeadingAnchor.ConstraintEqualTo(LeadingAnchor).Active = true;
        guide.TopAnchor.ConstraintEqualTo(TopAnchor).Active = true;
        guide.BottomAnchor.ConstraintEqualTo(BottomAnchor).Active = true;
        guideWidth = guide.WidthAnchor.ConstraintEqualTo(collapsedWidth);
        guideWidth.Active = true;

        // and while the sidebar is open, everything right of it sends Right back to the content (to where the focus
        // was there): the content's focusable views may be nowhere level with the item, such as a shelf at the bottom
        AddLayoutGuide(contentGuide);
        contentGuideLeading = contentGuide.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, expandedWidth);
        contentGuideLeading.Active = true;
        contentGuide.TrailingAnchor.ConstraintEqualTo(TrailingAnchor).Active = true;
        contentGuide.TopAnchor.ConstraintEqualTo(TopAnchor).Active = true;
        contentGuide.BottomAnchor.ConstraintEqualTo(BottomAnchor).Active = true;
    }

    internal WeakReference<TvSidebar>? Sidebar { get; set; }

    TvSidebar? Target => Sidebar != null && Sidebar.TryGetTarget(out var sidebar) ? sidebar : null;

    IEnumerable<TvSidebarRowView> AllRows => (header == null ? [] : new[] { header }).Concat(rows).Concat(footers);

    TvSidebarRowView? SelectedRow => AllRows.FirstOrDefault(r => r.Item != null && r.Item == Target?.SelectedItem);

    // the page opens with the focus in the content and the sidebar folded, as Apple's apps do
    public override IUIFocusEnvironment[] PreferredFocusEnvironments
    {
        get
        {
            var content = ContentView;
            var row = SelectedRow ?? rows.FirstOrDefault();
            return new IUIFocusEnvironment?[] { content, row }.OfType<IUIFocusEnvironment>().ToArray();
        }
    }

    /// <summary>Moves the focus into the content (its preferred or first focusable view).</summary>
    public bool FocusContent() =>
        (LastContentFocus ?? ContentView) is { } view && TvOSFocusSystem.RequestFocus(view);

    public bool FocusRail()
    {
        if (SelectedRow is not { } row)
            return false;
        requested = true;
        var landed = TvOSFocusSystem.RequestFocus(row);
        requested = false;
        return landed;
    }

    internal void Sync(TvSidebar sidebar)
    {
        collapsedWidth = (nfloat)sidebar.CollapsedWidth;
        expandedWidth = (nfloat)sidebar.ExpandedWidth;
        if (guideWidth != null)
            guideWidth.Constant = collapsedWidth;
        if (contentGuideLeading != null)
            contentGuideLeading.Constant = expandedWidth;
        var accent = TvTheme.ToUI(TvTheme.Current.Accent);

        header = Reconcile(header, sidebar.Header, accent);
        Reconcile(rows, sidebar.Items, accent);
        Reconcile(footers, sidebar.FooterItems, accent);
        UpdateGuide();
        SetNeedsLayout();
    }

    TvSidebarRowView? Reconcile(TvSidebarRowView? row, TvSidebarItem? item, UIColor accent)
    {
        if (item == null)
        {
            row?.RemoveFromSuperview();
            return null;
        }
        row ??= NewRow();
        row.Bind(item, accent);
        return row;
    }

    void Reconcile(List<TvSidebarRowView> list, IList<TvSidebarItem> items, UIColor accent)
    {
        while (list.Count > items.Count)
        {
            list[^1].RemoveFromSuperview();
            list.RemoveAt(list.Count - 1);
        }
        while (list.Count < items.Count)
            list.Add(NewRow());
        for (var i = 0; i < items.Count; i++)
            list[i].Bind(items[i], accent);
    }

    TvSidebarRowView NewRow()
    {
        var row = new TvSidebarRowView { Invoked = OnRowInvoked };
        panel.ContentView.AddSubview(row);
        return row;
    }

    void OnRowInvoked(TvSidebarRowView row)
    {
        if (Target is not { } sidebar || row.Item is not { } item)
            return;
        if (item.HasContent)
            sidebar.SelectedItem = item;
        sidebar.RaiseInvoked(item);
    }

    // moving Left from anywhere in the content lands on the selected item
    void UpdateGuide()
    {
        var target = SelectedRow ?? rows.FirstOrDefault();
        guide.PreferredFocusEnvironments = target == null ? [] : [target];
        guide.Enabled = focusedRow == null && target != null;

        var content = ContentView;
        var back = LastContentFocus ?? content;
        contentGuide.PreferredFocusEnvironments = back == null ? [] : [back];
        contentGuide.Enabled = focusedRow != null && back != null;
    }

    UIView? ContentView => Target?.ContentHost.Handler?.PlatformView as UIView;

    // the view last focused in the content, while it's still there (a new destination's content starts afresh)
    UIView? LastContentFocus
    {
        get
        {
            var content = ContentView;
            var view = lastContentFocus != null && lastContentFocus.TryGetTarget(out var last) ? last : null;
            return content != null && view != null && view.IsDescendantOfView(content) && view.CanBecomeFocused ? view : null;
        }
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        // the dimming, then the rail, over the content
        var count = Subviews.Length;
        if (count < 2 || Subviews[count - 2] != dim || Subviews[count - 1] != rail)
        {
            AddSubview(dim);
            AddSubview(rail);
        }
        LayoutRail();
    }

    void LayoutRail()
    {
        var bounds = Bounds;
        dim.Frame = bounds;
        dim.Alpha = expanded ? 0.55f : 0;

        var top = (nfloat)TvTheme.Current.TopGutter - 20;
        var panelWidth = (expanded ? expandedWidth : collapsedWidth) - Margin - 14;
        // the rail only spans the panel's column: a view laid over the content hides the content's views from the
        // focus engine, so a full-width rail made the content unreachable from above or below the sidebar
        rail.Frame = new CGRect(0, 0, Margin + panelWidth, bounds.Height);
        panel.Frame = new CGRect(Margin, top, panelWidth, bounds.Height - top * 2);
        panel.Alpha = expanded ? 1 : 0.7f;
        panelTint.Frame = panel.ContentView.Bounds;

        var iconCenter = (collapsedWidth - Margin - 14) / 2;
        var rowWidth = panelWidth - RowInset * 2;
        nfloat y = 20;
        var selected = Target?.SelectedItem;
        if (header != null)
        {
            header.Arrange(new CGRect(RowInset, y, rowWidth, HeaderHeight), iconCenter, expanded, header == focusedRow, header.Item == selected);
            y += HeaderHeight + 26;
        }
        foreach (var row in rows)
        {
            row.Arrange(new CGRect(RowInset, y, rowWidth, RowHeight), iconCenter, expanded, row == focusedRow, row.Item == selected);
            y += RowHeight + 6;
        }
        var bottom = panel.Bounds.Height - 20;
        foreach (var row in Enumerable.Reverse(footers))
        {
            bottom -= RowHeight;
            row.Arrange(new CGRect(RowInset, bottom, rowWidth, RowHeight), iconCenter, expanded, row == focusedRow, row.Item == selected);
            bottom -= 6;
        }
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        var content = ContentView;
        if (content != null && context.NextFocusedView is { } focusedView && focusedView.IsDescendantOfView(content))
            lastContentFocus = new WeakReference<UIView>(focusedView);
        var next = context.NextFocusedView as TvSidebarRowView;
        var inRail = next != null && AllRows.Contains(next);
        var nextRow = inRail ? next : null;
        if (nextRow == focusedRow)
            return;

        focusedRow = nextRow;
        var sidebar = Target;
        // focusing an item selects it, as in Apple's apps - but not the focus engine's first pick on a new page (the
        // top-left item, arriving from nowhere or from another page with no direction pressed), which the sidebar hands
        // to the content instead. A move the user made (a heading: from a header row, a button beside the sidebar)
        // keeps the focus where it landed.
        var previous = context.PreviouslyFocusedView;
        var firstFocus = !requested
            && context.FocusHeading == UIFocusHeading.None
            && (previous == null || !previous.IsDescendantOfView(this));
        requested = false;
        if (!firstFocus && nextRow?.Item is { HasContent: true } item && sidebar != null && sidebar.SelectedItem != item)
            sidebar.SelectedItem = item;
        if (firstFocus && nextRow != null)
            CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => FocusContent());

        var expand = focusedRow != null;
        UpdateGuide();
        if (expand != expanded)
        {
            expanded = expand;
            sidebar?.SetExpanded(expand);
            PlayerNavMotion.Spring(0.5, LayoutRail);
        }
        else
        {
            PlayerNavMotion.WithFocus(coordinator, LayoutRail);
        }
    }
}

public class TvSidebarHandler : LayoutHandler
{
    protected override TvOSContainerView CreatePlatformView() => new TvSidebarView();

    protected override void ConnectHandler(TvOSContainerView platformView)
    {
        base.ConnectHandler(platformView);
        if (platformView is TvSidebarView view && VirtualView is TvSidebar sidebar)
        {
            view.Sidebar = new WeakReference<TvSidebar>(sidebar);
            view.Sync(sidebar);
        }
    }

    protected override void DisconnectHandler(TvOSContainerView platformView)
    {
        if (platformView is TvSidebarView view)
            view.Sidebar = null;
        base.DisconnectHandler(platformView);
    }
}

static partial class TvControlsRegistration
{
    static partial void AddNavigationHandlers(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<TvSidebar>(static _ => new TvSidebarHandler());
        handlers.AddHandler<TvTabStrip>(static _ => new TvTabStripHandler());
    }
}
