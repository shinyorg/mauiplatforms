using System.Collections;
using System.Collections.Specialized;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>A tab with an optional SF Symbol, for <see cref="TvTabStrip.Items"/> (plain strings work too).</summary>
public sealed record TvTab(string Title, string? Symbol = null);

/// <summary>Where a <see cref="TvTabStrip"/>'s tabs sit in its width.</summary>
public enum TvTabAlignment
{
    Start,
    Center,
}

public sealed class TvTabSelectionChangedEventArgs(int oldIndex, int newIndex) : EventArgs
{
    public int OldIndex { get; } = oldIndex;
    public int NewIndex { get; } = newIndex;
}

/// <summary>
/// A row of tabs with a pill that slides between them, like the system tab bar but placed anywhere in a page (a
/// segment above a shelf, the player's Info / Subtitles / Audio row). Focusing a tab selects it, as on Apple TV; with
/// <see cref="SelectionFollowsFocus"/> off the focus moves freely and Select picks (a checkmark shows the pick), for
/// option rows like subtitle tracks. Moving into the strip always lands on the selected tab.
/// </summary>
public class TvTabStrip : View
{
    public static readonly BindableProperty ItemsProperty = BindableProperty.Create(nameof(Items), typeof(IEnumerable), typeof(TvTabStrip), propertyChanged: OnItemsChanged);
    public static readonly BindableProperty SelectedIndexProperty = BindableProperty.Create(nameof(SelectedIndex), typeof(int), typeof(TvTabStrip), 0, BindingMode.TwoWay, propertyChanged: OnSelectedIndexChanged);
    public static readonly BindableProperty SelectionFollowsFocusProperty = BindableProperty.Create(nameof(SelectionFollowsFocus), typeof(bool), typeof(TvTabStrip), true);
    public static readonly BindableProperty FontSizeProperty = BindableProperty.Create(nameof(FontSize), typeof(double), typeof(TvTabStrip), 29d);
    public static readonly BindableProperty AlignmentProperty = BindableProperty.Create(nameof(Alignment), typeof(TvTabAlignment), typeof(TvTabStrip), TvTabAlignment.Start);

    /// <summary>The tabs: strings, <see cref="TvTab"/>s, or any objects (their ToString()). An observable collection updates the strip.</summary>
    public IEnumerable? Items
    {
        get => (IEnumerable?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public int SelectedIndex
    {
        get => (int)GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    /// <summary>The selected item from <see cref="Items"/>, or null.</summary>
    public object? SelectedItem => Items?.Cast<object>().ElementAtOrDefault(SelectedIndex);

    /// <summary>True (the default): focusing a tab selects it. False: Select picks, and a checkmark marks the pick.</summary>
    public bool SelectionFollowsFocus
    {
        get => (bool)GetValue(SelectionFollowsFocusProperty);
        set => SetValue(SelectionFollowsFocusProperty, value);
    }

    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public TvTabAlignment Alignment
    {
        get => (TvTabAlignment)GetValue(AlignmentProperty);
        set => SetValue(AlignmentProperty, value);
    }

    /// <summary>The selection moved (by focus, Select or code).</summary>
    public event EventHandler<TvTabSelectionChangedEventArgs>? SelectionChanged;

    /// <summary>Select was pressed on a tab (its index).</summary>
    public event EventHandler<int>? ItemInvoked;

    internal IReadOnlyList<TvTab> Tabs { get; private set; } = [];

    internal event Action? TabsChanged;

    static void OnItemsChanged(BindableObject bindable, object? oldValue, object? newValue)
    {
        var strip = (TvTabStrip)bindable;
        if (oldValue is INotifyCollectionChanged oldCollection)
            oldCollection.CollectionChanged -= strip.OnCollectionChanged;
        if (newValue is INotifyCollectionChanged newCollection)
            newCollection.CollectionChanged += strip.OnCollectionChanged;
        strip.Rebuild();
    }

    void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Rebuild();

    void Rebuild()
    {
        Tabs = Items?.Cast<object>().Select(ToTab).ToList() ?? [];
        TabsChanged?.Invoke();
        InvalidateMeasure();
    }

    static TvTab ToTab(object item) => item switch
    {
        TvTab tab => tab,
        string text => new TvTab(text),
        _ => new TvTab(item.ToString() ?? ""),
    };

    static void OnSelectedIndexChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((TvTabStrip)bindable).SelectionChanged?.Invoke(bindable, new TvTabSelectionChangedEventArgs((int)oldValue, (int)newValue));

    internal void RaiseInvoked(int index) => ItemInvoked?.Invoke(this, index);
}

/// <summary>One tab of a <see cref="TvTabStripView"/>.</summary>
public class TvTabItemView : UIView
{
    public UILabel Label { get; } = new() { TextAlignment = UITextAlignment.Center };
    public UIImageView Icon { get; } = new() { ContentMode = UIViewContentMode.ScaleAspectFit };
    public UIImageView Check { get; } = new() { ContentMode = UIViewContentMode.ScaleAspectFit, Hidden = true };
    public Action? Invoked { get; set; }
    bool pressing;

    public TvTabItemView()
    {
        AddSubviews(Icon, Check, Label);
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public override bool CanBecomeFocused => UserInteractionEnabled && !Hidden;

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (presses.ToArray().Any(p => p.Type == UIPressType.Select))
        {
            pressing = true;
            UIView.Animate(0.1, () => Transform = CGAffineTransform.MakeScale(0.96f, 0.96f));
            return;
        }
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (pressing && presses.ToArray().Any(p => p.Type == UIPressType.Select))
        {
            pressing = false;
            UIView.Animate(0.15, () => Transform = Focused ? CGAffineTransform.MakeScale(1.06f, 1.06f) : CGAffineTransform.MakeIdentity());
            Invoked?.Invoke();
            return;
        }
        base.PressesEnded(presses, evt);
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (pressing && presses.ToArray().Any(p => p.Type == UIPressType.Select))
        {
            pressing = false;
            UIView.Animate(0.15, () => Transform = Focused ? CGAffineTransform.MakeScale(1.06f, 1.06f) : CGAffineTransform.MakeIdentity());
            return;
        }
        base.PressesCancelled(presses, evt);
    }
}

/// <summary>The native strip behind <see cref="TvTabStrip"/>: tabs and the sliding pill.</summary>
public class TvTabStripView : UIView
{
    const float Spacing = 10;

    readonly UIView pill = new() { UserInteractionEnabled = false };
    readonly UIFocusGuide guide = new();
    readonly List<TvTabItemView> items = [];
    IReadOnlyList<TvTab> tabs = [];
    int selected;
    int focusedIndex = -1;
    double fontSize = 29;

    public Action<int>? SelectionChanged { get; set; }
    public Action<int>? Invoked { get; set; }
    public bool FollowsFocus { get; set; } = true;
    public TvTabAlignment Alignment { get; set; }

    public TvTabStripView()
    {
        ClipsToBounds = false;
        pill.Layer.CornerCurve = CACornerCurve.Continuous;
        pill.Layer.ShadowColor = UIColor.Black.CGColor;
        pill.Layer.ShadowOffset = new CGSize(0, 10);
        pill.Layer.ShadowRadius = 18;
        AddSubview(pill);
        AddLayoutGuide(guide);
        guide.LeadingAnchor.ConstraintEqualTo(LeadingAnchor).Active = true;
        guide.TrailingAnchor.ConstraintEqualTo(TrailingAnchor).Active = true;
        guide.TopAnchor.ConstraintEqualTo(TopAnchor).Active = true;
        guide.BottomAnchor.ConstraintEqualTo(BottomAnchor).Active = true;
    }

    nfloat ItemHeight => (nfloat)Math.Round(fontSize * 2.2);

    public double FontSize
    {
        get => fontSize;
        set
        {
            fontSize = value;
            foreach (var item in items)
                Style(item);
            SetNeedsLayout();
        }
    }

    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (selected == value)
                return;
            selected = value;
            UpdateGuide();
            PlayerNavMotion.Spring(0.4, () =>
            {
                LayoutItems();
                Paint();
            });
        }
    }

    public void SetTabs(IReadOnlyList<TvTab> value)
    {
        tabs = value;
        foreach (var item in items)
            item.RemoveFromSuperview();
        items.Clear();

        for (var i = 0; i < tabs.Count; i++)
        {
            var index = i;
            var item = new TvTabItemView { Invoked = () => OnInvoked(index) };
            item.Label.Text = tabs[i].Title;
            item.AccessibilityLabel = tabs[i].Title;
            items.Add(item);
            AddSubview(item);
            Style(item);
        }
        UpdateGuide();
        SetNeedsLayout();
        Paint();
    }

    void Style(TvTabItemView item)
    {
        var index = items.IndexOf(item);
        item.Label.Font = PlayerNavMotion.Font(fontSize, UIFontWeight.Semibold);
        item.Icon.Image = index >= 0 ? PlayerNavMotion.Symbol(tabs[index].Symbol, fontSize * 0.85)?.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate) : null;
        item.Icon.Hidden = item.Icon.Image == null;
        item.Check.Image = PlayerNavMotion.Symbol("checkmark", fontSize * 0.7, UIImageSymbolWeight.Bold)?.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
    }

    void OnInvoked(int index)
    {
        if (!FollowsFocus && index != selected)
        {
            selected = index;
            SelectionChanged?.Invoke(index);
            PlayerNavMotion.Spring(0.35, () =>
            {
                LayoutItems();
                Paint();
            });
        }
        Invoked?.Invoke(index);
    }

    // entering the strip from outside lands on the selected tab, not the nearest one
    void UpdateGuide()
    {
        var target = selected >= 0 && selected < items.Count ? items[selected] : items.FirstOrDefault();
        guide.PreferredFocusEnvironments = target == null ? [] : [target];
        guide.Enabled = focusedIndex < 0 && target != null;
    }

    public override IUIFocusEnvironment[] PreferredFocusEnvironments =>
        selected >= 0 && selected < items.Count ? [items[selected]] : base.PreferredFocusEnvironments;

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        var next = context.NextFocusedView is TvTabItemView item ? items.IndexOf(item) : -1;
        if (next == focusedIndex)
            return;

        focusedIndex = next;
        if (next >= 0 && FollowsFocus && next != selected)
        {
            selected = next;
            SelectionChanged?.Invoke(next);
        }
        UpdateGuide();
        PlayerNavMotion.WithFocus(coordinator, () =>
        {
            LayoutItems();
            Paint();
        });
    }

    public override CGSize SizeThatFits(CGSize size)
    {
        var width = items.Sum(i => (double)ItemWidth(i)) + Spacing * Math.Max(0, items.Count - 1);
        return new CGSize(width, ItemHeight);
    }

    nfloat ItemWidth(TvTabItemView item)
    {
        var text = item.Label.SizeThatFits(new CGSize(1000, ItemHeight)).Width;
        var icon = item.Icon.Hidden ? 0 : fontSize * 0.95 + 12;
        var check = FollowsFocus || items.IndexOf(item) != selected ? 0 : fontSize * 0.75 + 10;
        return (nfloat)Math.Ceiling(text + icon + check + fontSize * 1.9);
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        LayoutItems();
        Paint();
    }

    void LayoutItems()
    {
        var height = ItemHeight;
        var total = (double)SizeThatFits(Bounds.Size).Width;
        var x = Alignment == TvTabAlignment.Center ? Math.Max(0, ((double)Bounds.Width - total) / 2) : 0;
        var y = (Bounds.Height - height) / 2;

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var width = ItemWidth(item);
            item.Transform = CGAffineTransform.MakeIdentity();
            item.Frame = new CGRect(x, y, width, height);

            var pad = (nfloat)(fontSize * 0.95);
            var cursor = pad;
            var showCheck = !FollowsFocus && i == selected;
            item.Check.Hidden = !showCheck;
            item.Check.Alpha = 1;
            if (showCheck)
            {
                var size = (nfloat)(fontSize * 0.75);
                item.Check.Frame = new CGRect(cursor, (height - size) / 2, size, size);
                cursor += size + 10;
            }
            if (!item.Icon.Hidden)
            {
                var size = (nfloat)(fontSize * 0.95);
                item.Icon.Frame = new CGRect(cursor, (height - size) / 2, size, size);
                cursor += size + 12;
            }
            item.Label.Frame = new CGRect(cursor, 0, width - cursor - pad, height);
            var lifted = i == focusedIndex;
            item.Transform = lifted ? CGAffineTransform.MakeScale(1.06f, 1.06f) : CGAffineTransform.MakeIdentity();
            x += (double)width + Spacing;
        }

        var highlight = focusedIndex >= 0 ? focusedIndex : selected;
        if (highlight >= 0 && highlight < items.Count)
        {
            pill.Transform = CGAffineTransform.MakeIdentity();
            pill.Frame = new CGRect(items[highlight].Center.X - items[highlight].Bounds.Width / 2, y, items[highlight].Bounds.Width, height);
            pill.Layer.CornerRadius = height / 2;
            pill.Transform = focusedIndex >= 0 ? CGAffineTransform.MakeScale(1.06f, 1.06f) : CGAffineTransform.MakeIdentity();
        }
    }

    void Paint()
    {
        var focusedHere = focusedIndex >= 0;
        pill.BackgroundColor = focusedHere ? TvTheme.ToUI(TvTheme.Current.Focused) : UIColor.White.ColorWithAlpha(0.16f);
        pill.Alpha = focusedHere || FollowsFocus ? 1 : 0;
        pill.Layer.ShadowOpacity = focusedHere ? 0.45f : 0;

        for (var i = 0; i < items.Count; i++)
        {
            var color = i == focusedIndex ? TvTheme.ToUI(TvTheme.Current.OnFocused)
                : i == selected ? UIColor.White
                : UIColor.White.ColorWithAlpha(0.62f);
            items[i].Label.TextColor = color;
            items[i].Icon.TintColor = color;
            items[i].Check.TintColor = color;
            items[i].AccessibilityTraits = UIAccessibilityTrait.Button | (i == selected ? UIAccessibilityTrait.Selected : UIAccessibilityTrait.None);
        }
    }
}

public class TvTabStripHandler() : TvOSViewHandler<TvTabStrip, TvTabStripView>(Mapper)
{
    public static readonly IPropertyMapper<TvTabStrip, TvTabStripHandler> Mapper = new PropertyMapper<TvTabStrip, TvTabStripHandler>(ViewMapper)
    {
        [nameof(TvTabStrip.Items)] = (h, v) => h.UpdateTabs(),
        [nameof(TvTabStrip.SelectedIndex)] = (h, v) =>
        {
            h.PlatformView.SelectedIndex = v.SelectedIndex;
            // the checkmark widens the picked option
            if (!v.SelectionFollowsFocus)
                ((IView)v).InvalidateMeasure();
        },
        [nameof(TvTabStrip.SelectionFollowsFocus)] = (h, v) =>
        {
            h.PlatformView.FollowsFocus = v.SelectionFollowsFocus;
            h.PlatformView.SetNeedsLayout();
        },
        [nameof(TvTabStrip.FontSize)] = (h, v) => h.PlatformView.FontSize = v.FontSize,
        [nameof(TvTabStrip.Alignment)] = (h, v) =>
        {
            h.PlatformView.Alignment = v.Alignment;
            h.PlatformView.SetNeedsLayout();
        },
    };

    protected override TvTabStripView CreatePlatformView() => new();

    TvTabStrip? Strip => ((IViewHandler)this).VirtualView as TvTabStrip;

    protected override void ConnectHandler(TvTabStripView platformView)
    {
        base.ConnectHandler(platformView);
        VirtualView.TabsChanged += UpdateTabs;
        platformView.SelectionChanged = index =>
        {
            if (Strip is { } strip)
                strip.SelectedIndex = index;
        };
        platformView.Invoked = index => Strip?.RaiseInvoked(index);
    }

    protected override void DisconnectHandler(TvTabStripView platformView)
    {
        VirtualView.TabsChanged -= UpdateTabs;
        platformView.SelectionChanged = null;
        platformView.Invoked = null;
        base.DisconnectHandler(platformView);
    }

    void UpdateTabs()
    {
        if (Strip is not { } strip)
            return;
        PlatformView.SetTabs(strip.Tabs);
        PlatformView.SelectedIndex = strip.SelectedIndex;
    }
}
