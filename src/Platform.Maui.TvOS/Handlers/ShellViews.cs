using CoreGraphics;
using Foundation;
using UIKit;

namespace Microsoft.Maui.Platform.TvOS.Handlers;

/// <summary>
/// Shell's detail on tvOS: the current item's sections as the tab bar along the top (selected as the focus moves along
/// it, as tvOS tab bars do), the current section's contents as a second, smaller row of tabs, and the current page
/// below them. Menu goes back (<see cref="MenuPressed"/>).
/// </summary>
public class TvOSShellSectionView : UIView, ITvOSFocusChooser
{
    // UIKit can hand back this view after its managed wrapper is gone (a Superview lookup); recreate the wrapper
    // rather than throw
    protected TvOSShellSectionView(ObjCRuntime.NativeHandle handle) : base(handle)
    {
        _sectionBar = new TvOSShellTabRow(false);
        _contentBar = new TvOSShellTabRow(true);
        _contentArea = new UIView();
    }

    const double BarTop = 36;
    const double BarGap = 14;

    readonly TvOSShellTabRow _sectionBar;
    readonly TvOSShellTabRow _contentBar;
    readonly UIView _contentArea;
    readonly UIFocusGuide _toSelectedSection = new();
    readonly UIFocusGuide _toSelectedContent = new();
    UIView? _page;
    bool _handledMenu;

    public TvOSShellSectionView()
    {
        BackgroundColor = UIColor.Clear;
        _contentArea = new UIView { BackgroundColor = UIColor.Clear };
        _sectionBar = new TvOSShellTabRow(false) { Selected = i => SectionSelected?.Invoke(i) };
        _contentBar = new TvOSShellTabRow(true) { Selected = i => ContentSelected?.Invoke(i) };
        AddSubview(_contentArea);
        AddSubview(_sectionBar);
        AddSubview(_contentBar);
        // Moving up from the page lands on the selected tab, not the one that happens to sit above the focused item.
        AddLayoutGuide(_toSelectedSection);
        AddLayoutGuide(_toSelectedContent);
        // each guide spans its row's full width, so moving up from anywhere below finds it
        NSLayoutConstraint.ActivateConstraints(new[]
        {
            _toSelectedSection.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            _toSelectedSection.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            _toSelectedSection.TopAnchor.ConstraintEqualTo(_sectionBar.TopAnchor),
            _toSelectedSection.BottomAnchor.ConstraintEqualTo(_sectionBar.BottomAnchor),
            _toSelectedContent.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            _toSelectedContent.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            _toSelectedContent.TopAnchor.ConstraintEqualTo(_contentBar.TopAnchor),
            _toSelectedContent.BottomAnchor.ConstraintEqualTo(_contentBar.BottomAnchor),
        });
    }

    /// <summary>A section tab took the focus (or was chosen): its index.</summary>
    public Action<int>? SectionSelected { get; set; }

    /// <summary>A content tab took the focus (or was chosen): its index.</summary>
    public Action<int>? ContentSelected { get; set; }

    /// <summary>Menu reached the section: return true when it went back (or the app took it).</summary>
    public Func<bool>? MenuPressed { get; set; }

    /// <summary>Lays out the current page in the given bounds (the page area's own coordinates).</summary>
    public Action<CGRect>? PageLayout { get; set; }

    /// <summary>The page on screen.</summary>
    public UIView? Page => _page;

    /// <summary>The view pages go in.</summary>
    public UIView ContentArea => _contentArea;

    /// <summary>
    /// The section tabs (hidden when <paramref name="titles"/> is null or has fewer than two), and the selected one.
    /// The buttons are only rebuilt when the titles change, so a focused tab keeps the focus.
    /// </summary>
    public void SetSections(IReadOnlyList<string>? titles, int selected)
    {
        _sectionBar.SetTabs(titles, selected);
        UpdateGuides();
        SetNeedsLayout();
    }

    /// <summary>The content tabs of the current section, as <see cref="SetSections"/>.</summary>
    public void SetContents(IReadOnlyList<string>? titles, int selected)
    {
        _contentBar.SetTabs(titles, selected);
        UpdateGuides();
        SetNeedsLayout();
    }

    /// <summary>Puts <paramref name="page"/> on screen in place of the current page.</summary>
    public void ShowPage(UIView? page)
    {
        if (_page == page)
            return;
        _page?.RemoveFromSuperview();
        _page = page;
        if (page != null)
        {
            page.Frame = _contentArea.Bounds;
            page.AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
            _contentArea.AddSubview(page);
        }
        SetNeedsLayout();
    }

    void UpdateGuides()
    {
        _toSelectedSection.PreferredFocusEnvironments = _sectionBar.SelectedButton is { } section
            ? new IUIFocusEnvironment[] { section } : Array.Empty<IUIFocusEnvironment>();
        _toSelectedContent.PreferredFocusEnvironments = _contentBar.SelectedButton is { } content
            ? new IUIFocusEnvironment[] { content } : Array.Empty<IUIFocusEnvironment>();
        // a guide only matters while the focus is outside its row
        _toSelectedSection.Enabled = _sectionBar.IsShown && _sectionBar.SelectedButton != null && !_sectionBar.HasFocusedTab;
        _toSelectedContent.Enabled = _contentBar.IsShown && _contentBar.SelectedButton != null && !_contentBar.HasFocusedTab;
    }

    // The page first, then the selected tabs: falling back to the first focusable view would land on the first tab,
    // and tabs select as the focus reaches them.
    public override IUIFocusEnvironment[] PreferredFocusEnvironments
    {
        get
        {
            var preferred = new List<IUIFocusEnvironment>();
            if (_page != null)
                preferred.Add(_page);
            if (_contentBar.IsShown && _contentBar.SelectedButton is { } content)
                preferred.Add(content);
            if (_sectionBar.IsShown && _sectionBar.SelectedButton is { } section)
                preferred.Add(section);
            return preferred.ToArray();
        }
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        UpdateGuides();
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (IsMenu(presses) && MenuPressed?.Invoke() == true)
        {
            _handledMenu = true;
            return;
        }
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (IsMenu(presses) && _handledMenu)
        {
            _handledMenu = false;
            return;
        }
        base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (IsMenu(presses) && _handledMenu)
        {
            _handledMenu = false;
            return;
        }
        base.PressesCancelled(presses, evt);
    }

    static bool IsMenu(NSSet<UIPress> presses) => presses.ToArray().Any(p => p.Type == UIPressType.Menu);

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var y = (nfloat)0;
        if (_sectionBar.IsShown)
        {
            y = (nfloat)BarTop;
            y = Place(_sectionBar, y, bounds.Width) + (nfloat)BarGap;
        }
        if (_contentBar.IsShown)
        {
            if (y == 0)
                y = (nfloat)BarTop;
            y = Place(_contentBar, y, bounds.Width) + (nfloat)BarGap;
        }

        _contentArea.Frame = new CGRect(0, y, bounds.Width, nfloat.Max(0, bounds.Height - y));
        if (_page != null)
            _page.Frame = _contentArea.Bounds;
        PageLayout?.Invoke(_contentArea.Bounds);
    }

    static nfloat Place(TvOSShellTabRow row, nfloat y, nfloat width)
    {
        var size = row.SizeThatFits(new CGSize(width, nfloat.MaxValue));
        var rowWidth = nfloat.Min(size.Width, width - 80);
        row.Frame = new CGRect((width - rowWidth) / 2, y, rowWidth, size.Height);
        return y + size.Height;
    }
}

/// <summary>A row of tabs in a blurred pill: Shell's sections (large) or a section's contents (small).</summary>
public class TvOSShellTabRow : UIView
{
    // UIKit can hand back this view after its managed wrapper is gone (a Superview lookup); recreate the wrapper
    // rather than throw
    protected TvOSShellTabRow(ObjCRuntime.NativeHandle handle) : base(handle)
    {
        _background = new UIVisualEffectView();
        _stack = new UIStackView();
    }

    readonly bool _small;
    readonly UIVisualEffectView _background;
    readonly UIStackView _stack;
    readonly List<TvOSTabButton> _buttons = new();
    IReadOnlyList<string> _titles = Array.Empty<string>();
    int _selected = -1;

    public TvOSShellTabRow(bool small)
    {
        _small = small;
        _background = new UIVisualEffectView(UIBlurEffect.FromStyle(UIBlurEffectStyle.Dark)) { ClipsToBounds = true };
        _background.Layer.CornerRadius = small ? 32 : 40;
        _stack = new UIStackView
        {
            Axis = UILayoutConstraintAxis.Horizontal,
            Alignment = UIStackViewAlignment.Center,
            Spacing = small ? 4 : 8,
        };
        AddSubview(_background);
        _background.ContentView.AddSubview(_stack);
        Hidden = true;
    }

    /// <summary>A tab took the focus or was chosen: its index.</summary>
    public Action<int>? Selected { get; set; }

    public bool IsShown => !Hidden;

    public TvOSTabButton? SelectedButton => _selected >= 0 && _selected < _buttons.Count ? _buttons[_selected] : null;

    public bool HasFocusedTab => _buttons.Any(b => b.Focused);

    /// <summary>Shows the tabs (two or more), rebuilding the buttons only when the titles changed.</summary>
    public void SetTabs(IReadOnlyList<string>? titles, int selected)
    {
        var list = titles ?? Array.Empty<string>();
        if (!list.SequenceEqual(_titles))
        {
            _titles = list.ToArray();
            foreach (var button in _buttons)
                button.RemoveFromSuperview();
            _buttons.Clear();
            for (var i = 0; i < _titles.Count; i++)
                _buttons.Add(MakeButton(_titles[i], i));
            foreach (var button in _buttons)
                _stack.AddArrangedSubview(button);
        }

        Hidden = _titles.Count < 2;
        _selected = selected;
        for (var i = 0; i < _buttons.Count; i++)
            _buttons[i].IsSelectedTab = i == selected;
        SetNeedsLayout();
    }

    TvOSTabButton MakeButton(string title, int index)
    {
        var button = new TvOSTabButton();
        button.SetTitle(title, UIControlState.Normal);
        if (_small)
        {
            button.TitleLabel!.Font = UIFont.SystemFontOfSize(25, UIFontWeight.Medium);
#pragma warning disable CA1422 // ContentEdgeInsets: no UIButtonConfiguration
            button.ContentEdgeInsets = new UIEdgeInsets(8, 28, 8, 28);
#pragma warning restore CA1422
            button.Layer.CornerRadius = 24;
        }
        // tvOS tab bars select as the focus moves along them
        button.GotFocus = () => Selected?.Invoke(index);
        button.PrimaryActionTriggered += (s, e) => Selected?.Invoke(index);
        return button;
    }

    public override CGSize SizeThatFits(CGSize size)
    {
        var fitting = _stack.SystemLayoutSizeFittingSize(UIView.UILayoutFittingCompressedSize);
        return new CGSize(fitting.Width + 20, _small ? 64 : 80);
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        _background.Frame = Bounds;
        var fitting = _stack.SystemLayoutSizeFittingSize(UIView.UILayoutFittingCompressedSize);
        var width = nfloat.Min(fitting.Width, Bounds.Width - 20);
        _stack.Frame = new CGRect(10, (Bounds.Height - fitting.Height) / 2, width, fitting.Height);
    }
}

/// <summary>
/// Shell's flyout on tvOS: the header, the flyout items (or the Shell's FlyoutContent) and the footer, in the side menu
/// (<see cref="TvOSFlyoutView"/>). The focus lands on the current item.
/// </summary>
public class TvOSShellFlyoutList : UIView, ITvOSFocusChooser
{
    // UIKit can hand back this view after its managed wrapper is gone (a Superview lookup); recreate the wrapper
    // rather than throw
    protected TvOSShellFlyoutList(ObjCRuntime.NativeHandle handle) : base(handle)
    {
        _scroll = new UIScrollView();
        _stack = new UIStackView();
    }

    readonly UIScrollView _scroll;
    readonly UIStackView _stack;
    readonly List<TvOSTabButton> _buttons = new();
    IReadOnlyList<IReadOnlyList<string>> _groups = Array.Empty<IReadOnlyList<string>>();
    UIView? _header;
    UIView? _footer;
    UIView? _content;
    int _selected = -1;

    public TvOSShellFlyoutList()
    {
        BackgroundColor = UIColor.Clear;
        _scroll = new UIScrollView { ClipsToBounds = false };
        _stack = new UIStackView
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Alignment = UIStackViewAlignment.Fill,
            Spacing = 6,
        };
        _scroll.AddSubview(_stack);
        AddSubview(_scroll);
    }

    /// <summary>An item was chosen: its index across all groups.</summary>
    public Action<int>? ItemChosen { get; set; }

    /// <summary>Lays out the header, content and footer MAUI views (heights measured by the owner).</summary>
    public Func<CGRect, (nfloat Header, nfloat Footer)>? ChromeLayout { get; set; }

    /// <summary>The items, in groups (a separator between groups), and the index of the current one.</summary>
    public void SetItems(IReadOnlyList<IReadOnlyList<string>> groups, int selected)
    {
        if (!SameGroups(groups))
        {
            _groups = groups.Select(g => (IReadOnlyList<string>)g.ToArray()).ToArray();
            foreach (var view in _stack.ArrangedSubviews)
            {
                _stack.RemoveArrangedSubview(view);
                view.RemoveFromSuperview();
            }
            _buttons.Clear();
            var index = 0;
            for (var g = 0; g < _groups.Count; g++)
            {
                if (g > 0)
                    _stack.AddArrangedSubview(Separator());
                foreach (var title in _groups[g])
                {
                    var button = MakeButton(title, index++);
                    _buttons.Add(button);
                    _stack.AddArrangedSubview(button);
                }
            }
        }

        _selected = selected;
        for (var i = 0; i < _buttons.Count; i++)
            _buttons[i].IsSelectedTab = i == selected;
        SetNeedsLayout();
    }

    bool SameGroups(IReadOnlyList<IReadOnlyList<string>> groups) =>
        groups.Count == _groups.Count && groups.Zip(_groups).All(p => p.First.SequenceEqual(p.Second));

    /// <summary>The Shell's FlyoutHeader, FlyoutFooter and FlyoutContent views; FlyoutContent replaces the items.</summary>
    public void SetChrome(UIView? header, UIView? footer, UIView? content)
    {
        _header = Swap(_header, header);
        _footer = Swap(_footer, footer);
        _content = Swap(_content, content);
        _scroll.Hidden = content != null;
        SetNeedsLayout();
    }

    UIView? Swap(UIView? current, UIView? next)
    {
        if (current == next)
            return current;
        current?.RemoveFromSuperview();
        if (next != null)
            AddSubview(next);
        return next;
    }

    static UIView Separator()
    {
        var line = new UIView { BackgroundColor = UIColor.FromWhiteAlpha(1, 0.18f) };
        line.HeightAnchor.ConstraintEqualTo(2).Active = true;
        return line;
    }

    TvOSTabButton MakeButton(string title, int index)
    {
        var button = new TvOSTabButton { HorizontalAlignment = UIControlContentHorizontalAlignment.Left };
        button.SetTitle(title, UIControlState.Normal);
        button.TitleLabel!.Font = UIFont.SystemFontOfSize(32, UIFontWeight.Semibold);
        button.Layer.CornerRadius = 16;
        button.HeightAnchor.ConstraintEqualTo(76).Active = true;
        button.PrimaryActionTriggered += (s, e) => ItemChosen?.Invoke(index);
        return button;
    }

    public override IUIFocusEnvironment[] PreferredFocusEnvironments
    {
        get
        {
            if (_content != null)
                return new IUIFocusEnvironment[] { _content };
            if (_selected >= 0 && _selected < _buttons.Count)
                return new IUIFocusEnvironment[] { _buttons[_selected] };
            return _buttons.Count > 0 ? new IUIFocusEnvironment[] { _buttons[0] } : base.PreferredFocusEnvironments;
        }
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var (header, footer) = ChromeLayout?.Invoke(bounds) ?? ((nfloat)0, (nfloat)0);
        var inset = (nfloat)40;
        var top = header > 0 ? header : (nfloat)60;
        var middle = new CGRect(inset, top, bounds.Width - inset * 2, nfloat.Max(0, bounds.Height - top - footer - 20));
        _scroll.Frame = middle;
        var fitting = _stack.SystemLayoutSizeFittingSize(new CGSize(middle.Width, 0),
            (float)UILayoutPriority.Required, (float)UILayoutPriority.FittingSizeLevel);
        _stack.Frame = new CGRect(0, 0, middle.Width, fitting.Height);
        _scroll.ContentSize = new CGSize(middle.Width, fitting.Height);
    }
}
