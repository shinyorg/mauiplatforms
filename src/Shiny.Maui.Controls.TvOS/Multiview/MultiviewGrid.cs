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

/// <summary>
/// Apple TV's multiview: up to nine tiles (any views - video, artwork) in the system's arrangements: one, two side by
/// side, one large with two small, two by two, and three by three. One tile has the sound (<see cref="FocusedIndex"/>):
/// it carries the accent outline and a speaker badge. The remote moves between tiles; Select gives a tile the sound,
/// and with <see cref="ExpandOnSelect"/> also brings it forward, large over the others in a row (Select again, or
/// Menu, puts it back). Adding and removing tiles animates the arrangement.
/// </summary>
public class MultiviewGrid : Layout
{
    public const int MaxTiles = 9;

    public static readonly BindableProperty FocusedIndexProperty = BindableProperty.Create(nameof(FocusedIndex), typeof(int), typeof(MultiviewGrid), 0, BindingMode.TwoWay, propertyChanged: (b, _, _) => ((MultiviewGrid)b).Refresh(false));
    public static readonly BindableProperty ExpandOnSelectProperty = BindableProperty.Create(nameof(ExpandOnSelect), typeof(bool), typeof(MultiviewGrid), false);
    public static readonly BindableProperty ExpandedIndexProperty = BindableProperty.Create(nameof(ExpandedIndex), typeof(int), typeof(MultiviewGrid), -1, BindingMode.TwoWay, propertyChanged: (b, _, _) => ((MultiviewGrid)b).Refresh(true));
    public static readonly BindableProperty AudioFollowsFocusProperty = BindableProperty.Create(nameof(AudioFollowsFocus), typeof(bool), typeof(MultiviewGrid), false);
    public static readonly BindableProperty SpacingProperty = BindableProperty.Create(nameof(Spacing), typeof(double), typeof(MultiviewGrid), 28d, propertyChanged: (b, _, _) => ((MultiviewGrid)b).Refresh(true));
    public static readonly BindableProperty TileCornerRadiusProperty = BindableProperty.Create(nameof(TileCornerRadius), typeof(double), typeof(MultiviewGrid), 18d, propertyChanged: (b, _, _) => ((MultiviewGrid)b).Refresh(false));
    public static readonly BindableProperty AccentColorProperty = BindableProperty.Create(nameof(AccentColor), typeof(Color), typeof(MultiviewGrid), null, propertyChanged: (b, _, _) => ((MultiviewGrid)b).Refresh(false));

    readonly HashSet<IView> arranged = [];
    internal readonly List<UIView> Entering = [];

    /// <summary>The tile with the sound (speaker badge, accent outline).</summary>
    public int FocusedIndex
    {
        get => (int)GetValue(FocusedIndexProperty);
        set => SetValue(FocusedIndexProperty, value);
    }

    /// <summary>Select also brings the tile forward: large over the others in a row.</summary>
    public bool ExpandOnSelect
    {
        get => (bool)GetValue(ExpandOnSelectProperty);
        set => SetValue(ExpandOnSelectProperty, value);
    }

    /// <summary>The tile brought forward, or -1 for the plain arrangement.</summary>
    public int ExpandedIndex
    {
        get => (int)GetValue(ExpandedIndexProperty);
        set => SetValue(ExpandedIndexProperty, value);
    }

    /// <summary>The sound moves with the focus (instead of on Select), as in the system's multiview.</summary>
    public bool AudioFollowsFocus
    {
        get => (bool)GetValue(AudioFollowsFocusProperty);
        set => SetValue(AudioFollowsFocusProperty, value);
    }

    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public double TileCornerRadius
    {
        get => (double)GetValue(TileCornerRadiusProperty);
        set => SetValue(TileCornerRadiusProperty, value);
    }

    /// <summary>The sound tile's outline (the theme's accent by default).</summary>
    public Color? AccentColor
    {
        get => (Color?)GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    /// <summary>Select on a tile (its index), after the grid has given it the sound.</summary>
    public event EventHandler<int>? TileSelected;

    /// <summary>A tile joined the grid.</summary>
    public event EventHandler<View>? TileAdded;

    /// <summary>A tile left the grid.</summary>
    public event EventHandler<View>? TileRemoved;

    /// <summary>Adds a tile (ignored past <see cref="MaxTiles"/>); it fades and grows in as the others make room.</summary>
    public bool AddTile(View tile)
    {
        if (Children.Count >= MaxTiles)
            return false;
        Children.Add(tile);
        return true;
    }

    /// <summary>Fades and shrinks a tile away, then removes it; the others close the gap.</summary>
    public async Task RemoveTileAsync(View tile)
    {
        if (!Children.Contains(tile))
            return;
        if (tile.Handler?.PlatformView is UIView native && native.Window != null)
        {
            var done = new TaskCompletionSource();
            PlayerNavMotion.Ease(0.25, () =>
            {
                native.Alpha = 0;
                TvOSTransforms.SetFocusScale(native, 0.85f);
            }, () => done.TrySetResult());
            await done.Task;
        }
        Children.Remove(tile);
    }

    /// <summary>Moves the remote's focus to tile <paramref name="index"/>. True when it landed.</summary>
    public bool FocusTile(int index) => (Handler?.PlatformView as MultiviewGridView)?.FocusTile(index) == true;

    protected override ILayoutManager CreateLayoutManager() => new MultiviewLayoutManager(this);

    protected override void OnAdd(int index, IView view)
    {
        base.OnAdd(index, view);
        if (index <= FocusedIndex && Children.Count > 1)
            FocusedIndex++;
        if (view is View tile)
            TileAdded?.Invoke(this, tile);
        AnimateLayout();
    }

    protected override void OnInsert(int index, IView view)
    {
        base.OnInsert(index, view);
        if (index <= FocusedIndex && Children.Count > 1)
            FocusedIndex++;
        if (view is View tile)
            TileAdded?.Invoke(this, tile);
        AnimateLayout();
    }

    protected override void OnRemove(int index, IView view)
    {
        base.OnRemove(index, view);
        arranged.Remove(view);
        if (index == ExpandedIndex)
            ExpandedIndex = -1;
        else if (index < ExpandedIndex)
            ExpandedIndex--;
        if (index < FocusedIndex || FocusedIndex >= Children.Count)
            FocusedIndex = Math.Max(0, FocusedIndex - 1);
        if (view is View tile)
            TileRemoved?.Invoke(this, tile);
        AnimateLayout();
    }

    protected override void OnClear()
    {
        base.OnClear();
        arranged.Clear();
        ExpandedIndex = -1;
        FocusedIndex = 0;
        AnimateLayout();
    }

    /// <summary>Arranges a tile, without animating its very first frame (it fades in where it lands instead).</summary>
    internal void ArrangeTile(IView tile, Rect rect)
    {
        if (arranged.Add(tile))
        {
            UIView.PerformWithoutAnimation(() => tile.Arrange(rect));
            if (tile.Handler?.PlatformView is UIView native && Handler?.PlatformView is MultiviewGridView { HasLaidOut: true })
                Entering.Add(native);
        }
        else
        {
            tile.Arrange(rect);
        }
    }

    internal void OnTileSelected(int index)
    {
        FocusedIndex = index;
        if (ExpandOnSelect)
            ExpandedIndex = ExpandedIndex == index ? -1 : index;
        TileSelected?.Invoke(this, index);
    }

    internal void OnTileFocused(int index)
    {
        if (AudioFollowsFocus)
            FocusedIndex = index;
    }

    void Refresh(bool relayout)
    {
        if (relayout)
            AnimateLayout();
        else
            (Handler?.PlatformView as MultiviewGridView)?.UpdateFrames(true);
    }

    void AnimateLayout()
    {
        if (Handler?.PlatformView is not MultiviewGridView view || view.Window == null)
            return;
        PlayerNavMotion.Spring(0.6, () =>
        {
            view.SetNeedsLayout();
            view.LayoutIfNeeded();
        });
    }
}

/// <summary>The rectangles of Apple's multiview arrangements, every tile 16:9.</summary>
public static class MultiviewArrangement
{
    const double Aspect = 16d / 9d;

    /// <summary>Where each of <paramref name="count"/> tiles goes in <paramref name="area"/>; <paramref name="expanded"/> brings one forward.</summary>
    public static Rect[] Compute(int count, Rect area, double spacing, int expanded = -1)
    {
        if (count <= 0 || area.Width <= 0 || area.Height <= 0)
            return [];
        if (expanded >= 0 && expanded < count && count > 1)
            return Expanded(count, area, spacing, expanded);

        return count switch
        {
            1 => [Center(area, Fit(area.Width, area.Height))],
            2 => Grid(2, 1, count, area, spacing),
            3 => OneLargeTwoSmall(area, spacing),
            4 => Grid(2, 2, count, area, spacing),
            _ => Grid(3, (int)Math.Ceiling(Math.Min(count, MultiviewGrid.MaxTiles) / 3d), Math.Min(count, MultiviewGrid.MaxTiles), area, spacing),
        };
    }

    static Size Fit(double width, double height) =>
        width / height > Aspect ? new Size(height * Aspect, height) : new Size(width, width / Aspect);

    static Rect Center(Rect area, Size size) =>
        new(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height);

    static Rect[] Grid(int columns, int rows, int count, Rect area, double spacing)
    {
        var tile = Fit((area.Width - spacing * (columns - 1)) / columns, (area.Height - spacing * (rows - 1)) / rows);
        var gridHeight = tile.Height * rows + spacing * (rows - 1);
        var top = area.Y + (area.Height - gridHeight) / 2;
        var rects = new Rect[count];
        for (var i = 0; i < count; i++)
        {
            var row = i / columns;
            // a short last row is centred
            var inRow = Math.Min(columns, count - row * columns);
            var rowWidth = tile.Width * inRow + spacing * (inRow - 1);
            var left = area.X + (area.Width - rowWidth) / 2;
            rects[i] = new Rect(left + (i % columns) * (tile.Width + spacing), top + row * (tile.Height + spacing), tile.Width, tile.Height);
        }
        return rects;
    }

    // one large on the left, two small stacked on its right: the large one is exactly two small ones tall
    static Rect[] OneLargeTwoSmall(Rect area, double spacing)
    {
        var byWidth = (area.Width - spacing - spacing * Aspect) / (3 * Aspect);
        var byHeight = (area.Height - spacing) / 2;
        var small = Math.Max(0, Math.Min(byWidth, byHeight));
        var largeHeight = small * 2 + spacing;
        var largeWidth = largeHeight * Aspect;
        var smallWidth = small * Aspect;
        var left = area.X + (area.Width - (largeWidth + spacing + smallWidth)) / 2;
        var top = area.Y + (area.Height - largeHeight) / 2;
        return
        [
            new Rect(left, top, largeWidth, largeHeight),
            new Rect(left + largeWidth + spacing, top, smallWidth, small),
            new Rect(left + largeWidth + spacing, top + small + spacing, smallWidth, small),
        ];
    }

    // the chosen tile large on top, the rest in a row underneath
    static Rect[] Expanded(int count, Rect area, double spacing, int expanded)
    {
        var others = count - 1;
        var smallHeight = Math.Min(area.Height * 0.2, (area.Width - spacing * (others - 1)) / others / Aspect);
        var smallWidth = smallHeight * Aspect;
        var large = Fit(area.Width, area.Height - spacing - smallHeight);
        var totalHeight = large.Height + spacing + smallHeight;
        var top = area.Y + (area.Height - totalHeight) / 2;
        var rowWidth = smallWidth * others + spacing * (others - 1);
        var rowLeft = area.X + (area.Width - rowWidth) / 2;

        var rects = new Rect[count];
        var slot = 0;
        for (var i = 0; i < count; i++)
        {
            if (i == expanded)
            {
                rects[i] = new Rect(area.X + (area.Width - large.Width) / 2, top, large.Width, large.Height);
            }
            else
            {
                rects[i] = new Rect(rowLeft + slot * (smallWidth + spacing), top + large.Height + spacing, smallWidth, smallHeight);
                slot++;
            }
        }
        return rects;
    }
}

class MultiviewLayoutManager(MultiviewGrid grid) : ILayoutManager
{
    public Size Measure(double widthConstraint, double heightConstraint)
    {
        var width = double.IsInfinity(widthConstraint) ? 1920 : widthConstraint;
        var height = double.IsInfinity(heightConstraint) ? 1080 : heightConstraint;
        var rects = MultiviewArrangement.Compute(grid.Count, new Rect(0, 0, width, height), grid.Spacing, grid.ExpandedIndex);
        for (var i = 0; i < rects.Length; i++)
            grid[i].Measure(rects[i].Width, rects[i].Height);
        return new Size(width, height);
    }

    public Size ArrangeChildren(Rect bounds)
    {
        var padding = grid.Padding;
        var area = new Rect(bounds.X + padding.Left, bounds.Y + padding.Top, bounds.Width - padding.HorizontalThickness, bounds.Height - padding.VerticalThickness);
        var rects = MultiviewArrangement.Compute(grid.Count, area, grid.Spacing, grid.ExpandedIndex);
        for (var i = 0; i < grid.Count; i++)
        {
            // past nine tiles: kept, but out of sight
            var rect = i < rects.Length ? rects[i] : new Rect(area.Center.X, area.Center.Y, 0, 0);
            grid.ArrangeTile(grid[i], rect);
        }
        return bounds.Size;
    }
}

/// <summary>The focus, outline and speaker badge laid over one tile.</summary>
public class MultiviewTileFrameView : UIView
{
    readonly UIView dim = new() { BackgroundColor = UIColor.Black, UserInteractionEnabled = false };
    readonly UIView ring = new() { UserInteractionEnabled = false };
    readonly UIVisualEffectView badge = new(UIBlurEffect.FromStyle(UIBlurEffectStyle.Dark)) { ClipsToBounds = true, UserInteractionEnabled = false };
    readonly UIImageView speaker = new() { ContentMode = UIViewContentMode.ScaleAspectFit, TintColor = UIColor.White };
    bool pressing;

    public int Index { get; set; }
    public Action<int>? Selected { get; set; }
    public Func<bool>? Menu { get; set; }
    public Action<int, bool, UIFocusAnimationCoordinator>? FocusChanged { get; set; }
    public bool HasAudio { get; private set; }

    public MultiviewTileFrameView()
    {
        BackgroundColor = UIColor.Clear;
        ClipsToBounds = false;
        AddSubviews(dim, ring, badge);
        badge.ContentView.AddSubview(speaker);
        speaker.Image = PlayerNavMotion.Symbol("speaker.wave.2.fill", 26, UIImageSymbolWeight.Bold);
        ring.Layer.CornerCurve = CACornerCurve.Continuous;
        dim.Layer.CornerCurve = CACornerCurve.Continuous;
        IsAccessibilityElement = true;
        AccessibilityTraits = UIAccessibilityTrait.Button;
    }

    public override bool CanBecomeFocused => UserInteractionEnabled && !Hidden;

    public void Paint(bool hasAudio, UIColor accent, nfloat radius)
    {
        HasAudio = hasAudio;
        var focused = Focused;
        ring.Layer.CornerRadius = radius + 6;
        dim.Layer.CornerRadius = radius;
        ring.Layer.BorderColor = (hasAudio ? accent : focused ? UIColor.White : UIColor.White.ColorWithAlpha(0.16f)).CGColor;
        ring.Layer.BorderWidth = hasAudio || focused ? 6 : 2;
        dim.Alpha = hasAudio || focused ? 0 : 0.22f;
        badge.Alpha = hasAudio ? 1 : 0;
        AccessibilityValue = hasAudio ? "Sound on" : null;
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var bounds = Bounds;
        dim.Frame = bounds;
        ring.Frame = bounds.Inset(-6, -6);
        const float size = 58;
        badge.Frame = new CGRect(bounds.Width - size - 20, 20, size, size);
        badge.Layer.CornerRadius = size / 2;
        speaker.Frame = badge.ContentView.Bounds.Inset(14, 14);
    }

    public override void DidUpdateFocus(UIFocusUpdateContext context, UIFocusAnimationCoordinator coordinator)
    {
        base.DidUpdateFocus(context, coordinator);
        if (context.NextFocusedView == this)
            FocusChanged?.Invoke(Index, true, coordinator);
        else if (context.PreviouslyFocusedView == this)
            FocusChanged?.Invoke(Index, false, coordinator);
    }

    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var types = presses.ToArray().Select(p => p.Type).ToArray();
        if (types.Contains(UIPressType.Select))
        {
            pressing = true;
            return;
        }
        if (types.Contains(UIPressType.Menu) && Menu?.Invoke() == true)
            return;
        base.PressesBegan(presses, evt);
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        var types = presses.ToArray().Select(p => p.Type).ToArray();
        if (pressing && types.Contains(UIPressType.Select))
        {
            pressing = false;
            Selected?.Invoke(Index);
            return;
        }
        base.PressesEnded(presses, evt);
    }
}

/// <summary>The grid's native container: lays the focusable frames over the tiles.</summary>
public class MultiviewGridView : TvOSContainerView
{
    readonly UIView overlay = new() { BackgroundColor = UIColor.Clear };
    readonly List<MultiviewTileFrameView> frames = [];

    protected MultiviewGridView(ObjCRuntime.NativeHandle handle) : base(handle) { }

    public MultiviewGridView()
    {
        TvOSFocusEffect.SetStyle(this, new TvOSFocusStyle { Kind = TvOSFocusKind.None });
        ClipsToBounds = false;
    }

    internal WeakReference<MultiviewGrid>? Grid { get; set; }

    MultiviewGrid? Target => Grid != null && Grid.TryGetTarget(out var grid) ? grid : null;

    internal bool HasLaidOut { get; private set; }

    public override IUIFocusEnvironment[] PreferredFocusEnvironments =>
        Target is { } grid && grid.FocusedIndex >= 0 && grid.FocusedIndex < frames.Count ? [frames[grid.FocusedIndex]] : base.PreferredFocusEnvironments;

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        UpdateFrames(false);

        var grid = Target;
        if (grid != null && grid.Entering.Count > 0)
        {
            var entering = grid.Entering.ToArray();
            grid.Entering.Clear();
            UIView.PerformWithoutAnimation(() =>
            {
                foreach (var tile in entering)
                {
                    tile.Alpha = 0;
                    TvOSTransforms.SetFocusScale(tile, 0.85f);
                }
            });
            PlayerNavMotion.Spring(0.55, () =>
            {
                foreach (var tile in entering)
                {
                    tile.Alpha = 1;
                    TvOSTransforms.SetFocusScale(tile, 1);
                }
            });
        }
        HasLaidOut = Bounds.Width > 0;
    }

    internal void UpdateFrames(bool animated)
    {
        var grid = Target;
        if (grid == null)
            return;

        if (overlay.Superview != this)
            AddSubview(overlay);
        else if (Subviews.LastOrDefault() != overlay)
            BringSubviewToFront(overlay);
        overlay.Frame = Bounds;

        var tiles = grid.Children.Select(c => c.Handler?.PlatformView as UIView).ToList();
        while (frames.Count > tiles.Count)
        {
            frames[^1].RemoveFromSuperview();
            frames.RemoveAt(frames.Count - 1);
        }
        while (frames.Count < tiles.Count)
        {
            var frame = new MultiviewTileFrameView
            {
                Selected = i => Target?.OnTileSelected(i),
                Menu = CollapseOnMenu,
                FocusChanged = OnFrameFocus,
            };
            frames.Add(frame);
            overlay.AddSubview(frame);
        }

        var accent = TvTheme.ToUI(grid.AccentColor ?? TvTheme.Current.Accent);
        var radius = (nfloat)grid.TileCornerRadius;
        for (var i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            var tile = tiles[i];
            frame.Index = i;
            frame.Hidden = tile == null || i >= MultiviewGrid.MaxTiles;
            frame.AccessibilityLabel = grid.Children[i] is VisualElement element
                ? SemanticProperties.GetDescription(element) ?? element.AutomationId ?? $"Tile {i + 1}"
                : $"Tile {i + 1}";
            if (tile != null)
            {
                tile.Layer.CornerRadius = radius;
                tile.Layer.CornerCurve = CACornerCurve.Continuous;
                tile.ClipsToBounds = true;
                // tiles move between slots as others come and go: each takes its slot's focus scale (not while
                // it's fading in or out)
                var scale = FocusScale(grid, i, frame.Focused);
                if (tile.Alpha >= 0.99f)
                    TvOSTransforms.SetFocusScale(tile, scale);
                frame.Bounds = new CGRect(CGPoint.Empty, tile.Bounds.Size);
                frame.Center = new CGPoint(tile.Frame.GetMidX(), tile.Frame.GetMidY());
                frame.Transform = CGAffineTransform.MakeScale(scale, scale);
            }

            var hasAudio = i == grid.FocusedIndex;
            if (animated)
                PlayerNavMotion.Ease(0.25, () => frame.Paint(hasAudio, accent, radius));
            else
                frame.Paint(hasAudio, accent, radius);
        }
    }

    // a focused tile grows, except the one brought forward: it's big already, and growing would cover the row beneath
    static nfloat FocusScale(MultiviewGrid grid, int index, bool focused) =>
        focused && index != grid.ExpandedIndex ? 1.05f : 1;

    internal bool FocusTile(int index)
    {
        UpdateFrames(false);
        return index >= 0 && index < frames.Count && TvOSFocusSystem.RequestFocus(frames[index]);
    }

    bool CollapseOnMenu()
    {
        if (Target is not { ExpandedIndex: >= 0 } grid)
            return false;
        grid.ExpandedIndex = -1;
        return true;
    }

    void OnFrameFocus(int index, bool focused, UIFocusAnimationCoordinator coordinator)
    {
        var grid = Target;
        if (grid == null || index >= grid.Count || index >= frames.Count)
            return;
        var tile = grid[index].Handler?.PlatformView as UIView;
        var frame = frames[index];
        var accent = TvTheme.ToUI(grid.AccentColor ?? TvTheme.Current.Accent);
        var radius = (nfloat)grid.TileCornerRadius;
        PlayerNavMotion.WithFocus(coordinator, () =>
        {
            var scale = FocusScale(grid, index, focused);
            if (tile != null)
                TvOSTransforms.SetFocusScale(tile, scale);
            frame.Transform = CGAffineTransform.MakeScale(scale, scale);
            frame.Paint(index == grid.FocusedIndex, accent, radius);
        });
        // the focused tile above its neighbours while it's grown
        if (focused && tile != null)
        {
            BringSubviewToFront(tile);
            BringSubviewToFront(overlay);
            overlay.BringSubviewToFront(frame);
        }
        if (focused)
            grid.OnTileFocused(index);
    }
}

public class MultiviewGridHandler : LayoutHandler
{
    protected override TvOSContainerView CreatePlatformView() => new MultiviewGridView();

    protected override void ConnectHandler(TvOSContainerView platformView)
    {
        base.ConnectHandler(platformView);
        if (platformView is MultiviewGridView view && VirtualView is MultiviewGrid grid)
            view.Grid = new WeakReference<MultiviewGrid>(grid);
    }

    protected override void DisconnectHandler(TvOSContainerView platformView)
    {
        if (platformView is MultiviewGridView view)
            view.Grid = null;
        base.DisconnectHandler(platformView);
    }
}

static partial class TvControlsRegistration
{
    static partial void AddMultiviewHandlers(IMauiHandlersCollection handlers) =>
        handlers.AddHandler<MultiviewGrid>(static _ => new MultiviewGridHandler());
}
