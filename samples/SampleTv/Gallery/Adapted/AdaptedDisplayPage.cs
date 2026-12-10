using Microsoft.Maui.Controls.Shapes;
using Shiny.Maui.Controls;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's display controls on Apple TV: badges, pills, avatars, chips, a segmented button group, a state view, a
/// skeleton and a timeline, themed by the TV Shiny theme (10-foot type) and reachable with the remote where they act.
/// </summary>
public class AdaptedDisplayPage : ContentPage
{
    public AdaptedDisplayPage()
    {
        Background = Theme.PageBackground;
        var tv = TvTheme.Current;

        // ── badges & pills ────────────────────────────────────────────────
        var badges = new HorizontalStackLayout
        {
            Spacing = 56,
            Children =
            {
                Badged(Icon("📥"), "3"),
                Badged(Icon("🔔"), "128", max: 99),
                Badged(Icon("💬"), string.Empty, dot: true),
                Badged(new Avatar { Name = "Mia Chen", Size = 96 }, "2", BadgePosition.BottomRight),
            },
        };

        var pills = new VerticalStackLayout
        {
            Spacing = 18,
            Children =
            {
                new HorizontalStackLayout { Spacing = 18, Children = { Pill("4K", PillType.None), Pill("New Episode", PillType.Info), Pill("Downloaded", PillType.Success) } },
                new HorizontalStackLayout { Spacing = 18, Children = { Pill("Leaving Soon", PillType.Warning), Pill("Expires Tonight", PillType.Caution), Pill("Unavailable", PillType.Critical) } },
            },
        };

        // ── avatars ───────────────────────────────────────────────────────
        var avatars = new HorizontalStackLayout
        {
            Spacing = 32,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                Profile("Allan Ritchie", AvatarStatus.Online),
                Profile("Mia Chen", AvatarStatus.Busy),
                Profile("Leo Park", AvatarStatus.Away),
                Profile("Kids", AvatarStatus.None, "🧸"),
            },
        };
        var group = new AvatarGroup
        {
            Size = 80,
            Max = 4,
            Overlap = 22,
            RingColor = Theme.Background,
            RingThickness = 4,
            VerticalOptions = LayoutOptions.Center,
            ItemsSource = new[] { "Allan Ritchie", "Mia Chen", "Leo Park", "Ava Stone", "Noah Kim", "Zoe Hart", "Eli Moss" },
            ItemTemplate = new DataTemplate(() =>
            {
                var avatar = new Avatar { ColorFromName = true };
                avatar.SetBinding(Avatar.NameProperty, static (string name) => name);
                return avatar;
            }),
        };

        // ── chips & segmented buttons ─────────────────────────────────────
        var chips = new ChipGroup
        {
            ItemsSource = Catalog.Genres.Select(g => g.Name).ToList(),
            SelectionMode = ChipSelectionMode.Single,
            SelectedItem = "Sci-Fi",
            ShowSelectionCheck = true,
            Wrap = true,
            HorizontalSpacing = 20,
            VerticalSpacing = 20,
            ChipCornerRadius = 28,
        };

        var segments = new ButtonGroup
        {
            SelectionMode = ButtonGroupSelectionMode.Single,
            CornerRadius = 18,
            HorizontalOptions = LayoutOptions.Start,
            Children =
            {
                Segment("Episodes"),
                Segment("Extras"),
                Segment("Details"),
            },
        };

        // ── state view: the segments pick the state ──────────────────────
        var state = new StateView
        {
            CurrentState = "Episodes",
            HeightRequest = 130,
            States =
            {
                new StateViewState { Name = "Episodes", Content = StateCard("▶︎", "8 episodes", "Season 1 · All available") },
                new StateViewState { Name = "Extras", Content = StateCard("🎬", "No extras yet", "Trailers arrive closer to the premiere") },
                new StateViewState { Name = "Details", Content = StateCard("ℹ︎", "TV-14 · 2025", "Sci-Fi · 4K HDR · Dolby Atmos") },
            },
        };
        segments.SelectedIndex = 0;
        segments.SelectionChangedCommand = new Command(() =>
            state.CurrentState = segments.SelectedIndex switch { 1 => "Extras", 2 => "Details", _ => "Episodes" });

        // ── skeleton (no shimmer) ─────────────────────────────────────────
        var skeleton = new SkeletonView
        {
            IsBusy = true,
            ShimmerEnabled = false,
            ItemCount = 2,
            ItemHeight = 40,
            ItemSpacing = 18,
            CornerRadius = 12,
            BaseColor = tv.SurfaceRaised,
            Content = Theme.Body("Loaded."),
        };

        // ── timeline: a watch history ────────────────────────────────────
        var timeline = new TimelineView
        {
            ActiveIndex = 2,
            MarkerSize = 26,
            LineThickness = 4,
            ItemSpacing = 22,
            RailSpacing = 28,
            ActiveColor = tv.Accent,
            PendingColor = tv.Hairline,
            ItemsSource = new[]
            {
                new Watched("Episode 1 · Launch", "Watched Monday"),
                new Watched("Episode 2 · Drift", "Watched Tuesday"),
                new Watched("Episode 3 · Silence", "32 min left"),
            },
            ItemTemplate = new DataTemplate(() =>
            {
                var title = new Label { FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary };
                title.SetBinding(Label.TextProperty, static (Watched item) => item.Title);
                var when = new Label { FontSize = 22, TextColor = Theme.TextSecondary };
                when.SetBinding(Label.TextProperty, static (Watched item) => item.When);
                return new VerticalStackLayout { Spacing = 2, Children = { title, when } };
            }),
        };

        // two rows, so the chips and the segments share a row: Left and Right move between them
        var columns = new Grid
        {
            ColumnDefinitions = { new(new GridLength(1.1, GridUnitType.Star)), new(GridLength.Star) },
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 80,
            RowSpacing = 18,
        };
        columns.Add(Column(
            AdaptedDemo.Section("Badges"), badges,
            AdaptedDemo.Section("Pills"), pills,
            AdaptedDemo.Section("Avatars"), new HorizontalStackLayout { Spacing = 56, Children = { avatars, group } }), 0, 0);
        columns.Add(Column(
            AdaptedDemo.Section("Timeline"), timeline,
            AdaptedDemo.Section("Skeleton"), skeleton), 1, 0);
        columns.Add(Column(AdaptedDemo.Section("Chips"), chips), 0, 1);
        columns.Add(Column(AdaptedDemo.Section("Button group & state view"), segments, state), 1, 1);

        // SAMPLETV_FOCUS=avatar or chip moves the starting focus there (for snapshots of their focus looks)
        VisualElement start = AdaptedDemo.Mode switch
        {
            "avatar" => (VisualElement)((Layout)avatars.Children[1]).Children[0],
            "chip" => chips,
            _ => segments.Children.OfType<ShinyButton>().First(),
        };
        AdaptedDemo.FocusOnShown(this, start);

        // a page ScrollView around a TimelineView left scrollable (its own ScrollView nests inside)
        Content = Theme.PageScroll(new VerticalStackLayout
        {
            Spacing = 28,
            Padding = new Thickness(Theme.Gutter, 60, Theme.Gutter, 40),
            Children =
            {
                AdaptedDemo.Header("Adapted · Display", "Badges, chips, avatars and more",
                    "Shiny's display controls with the TV Shiny theme. Chips, segments and avatars take the remote's focus; Select toggles them."),
                columns,
            },
        });
    }

    internal record Watched(string Title, string When);

    static VerticalStackLayout Column(params View[] views)
    {
        var column = new VerticalStackLayout { Spacing = 18 };
        foreach (var view in views)
            column.Children.Add(view);
        return column;
    }

    static View Icon(string glyph) => new Border
    {
        WidthRequest = 96,
        HeightRequest = 96,
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = 24 },
        BackgroundColor = Theme.SurfaceRaised,
        Content = new Label { Text = glyph, FontSize = 44, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center },
    };

    static BadgeView Badged(View content, string text, BadgePosition position = BadgePosition.TopRight, bool dot = false, int max = 0) => new()
    {
        Content = content,
        Text = text,
        IsDot = dot,
        DotSize = 22,
        MaxCount = max,
        FontSize = 22,
        FontAttributes = FontAttributes.Bold,
        BadgePadding = new Thickness(12, 4),
        CornerRadius = 18,
        Position = position,
        BadgeColor = Theme.Coral,
        BadgeBorderColor = Theme.Background,
        BadgeBorderThickness = 3,
    };

    static PillView Pill(string text, PillType type) => new()
    {
        Text = text,
        Type = type,
        FontSize = 24,
        FontAttributes = FontAttributes.Bold,
        CornerRadius = 22,
    };

    static View Profile(string name, AvatarStatus status, string? initials = null)
    {
        var avatar = new Avatar
        {
            Name = name,
            Initials = initials,
            Size = 96,
            Status = status,
            ColorFromName = true,
            FontSize = 34,
            Command = new Command(() => { }),
        };
        SemanticProperties.SetDescription(avatar, name);
        return new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                avatar,
                new Label { Text = name.Split(' ')[0], FontSize = 22, TextColor = Theme.TextSecondary, HorizontalTextAlignment = TextAlignment.Center },
            },
        };
    }

    static ShinyButton Segment(string text) => new()
    {
        Text = text,
        FontSize = 26,
        ContentPadding = new Thickness(36, 16),
    };

    static View StateCard(string glyph, string title, string body) => Theme.Card(new HorizontalStackLayout
    {
        Spacing = 28,
        Children =
        {
            new Label { Text = glyph, FontSize = 52, VerticalOptions = LayoutOptions.Center },
            new VerticalStackLayout
            {
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = title, FontSize = 32, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary },
                    Theme.Body(body, 24),
                },
            },
        },
    }, 24, new Thickness(36, 24));
}
