using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Ribbons;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's app chrome on Apple TV: a nav bar with actions, a ribbon, a floating toolbar, tooltips shown on focus, a
/// notch that morphs, a Fab and a FabMenu. Everything that acts is a focus stop; Menu closes what opened.
/// </summary>
public class AdaptedChromePage : ContentPage
{
    public AdaptedChromePage()
    {
        Background = Theme.PageBackground;
        var status = Theme.Caption("Use the remote on any control");

        // ── nav bar ───────────────────────────────────────────────────────
        var nav = new ShinyNavBar
        {
            Title = "Library",
            Subtitle = "128 titles",
            IsBackButtonVisible = true,
            BackButtonText = "Home",
            BackButtonCommand = new Command(() => status.Text = "Nav bar: back"),
        };
        nav.RightItems.Add(new NavBarItem { Icon = "search", Text = "Search", Command = new Command(() => status.Text = "Nav bar: search") });
        nav.RightItems.Add(new NavBarItem { Icon = "bell", Text = "Alerts", Badge = "3", Command = new Command(() => status.Text = "Nav bar: alerts") });

        // ── ribbon ────────────────────────────────────────────────────────
        var ribbon = new Ribbon
        {
            ApplicationButtonText = "File",
            ApplicationButtonCommand = new Command(() => status.Text = "Ribbon: file"),
            Tabs =
            {
                new RibbonTab
                {
                    Title = "Playback",
                    Groups =
                    {
                        new RibbonGroup
                        {
                            Title = "Transport",
                            Items =
                            {
                                new RibbonButton { Text = "Play", Icon = "▶︎", Size = RibbonItemSize.Large, Command = new Command(() => status.Text = "Ribbon: play") },
                                new RibbonButton { Text = "Restart", Icon = "⏮", Command = new Command(() => status.Text = "Ribbon: restart") },
                                new RibbonButton { Text = "Next", Icon = "⏭", Command = new Command(() => status.Text = "Ribbon: next") },
                            },
                        },
                        new RibbonGroup
                        {
                            Title = "Options",
                            Items =
                            {
                                new RibbonToggleButton { Text = "Subtitles", Icon = "💬", Command = new Command(() => status.Text = "Ribbon: subtitles") },
                                new RibbonToggleButton { Text = "Shuffle", Icon = "🔀", Command = new Command(() => status.Text = "Ribbon: shuffle") },
                            },
                        },
                    },
                },
                new RibbonTab
                {
                    Title = "Library",
                    Groups =
                    {
                        new RibbonGroup
                        {
                            Title = "Sort",
                            Items =
                            {
                                new RibbonButton { Text = "By title", Icon = "🔤", Command = new Command(() => status.Text = "Ribbon: by title") },
                                new RibbonButton { Text = "By date", Icon = "📅", Command = new Command(() => status.Text = "Ribbon: by date") },
                            },
                        },
                    },
                },
            },
        };

        // ── tooltips, floating toolbar ────────────────────────────────────
        var download = Theme.SecondaryButton("Download");
        download.Clicked += (_, _) => status.Text = "Download pressed";
        var downloadTip = new Tooltip
        {
            Text = "Saves the episode for offline viewing",
            Placement = TooltipPlacement.Top,
            Trigger = TooltipTrigger.Focus,
            Content = download,
        };

        var share = Theme.SecondaryButton("Share");
        TooltipProperties.SetText(share, "Sends a link to this show");
        TooltipProperties.SetTrigger(share, TooltipTrigger.Focus);
        TooltipProperties.SetPlacement(share, TooltipPlacement.Bottom);

        var card = Theme.Card(new Label { Text = "🎬  Orbital · S1 E3", FontSize = 28, TextColor = Theme.TextPrimary }, 20, new Thickness(28, 20));
        card.GestureRecognizers.Add(new TapGestureRecognizer());
        var toolbar = new FloatingToolbar
        {
            Target = card,
            Trigger = TooltipTrigger.Tap,
            Placement = TooltipPlacement.Bottom,
            ShowLabels = true,
        };
        toolbar.Items.Add(new ShinyToolbarItem { Icon = "▶︎", Text = "Play" });
        toolbar.Items.Add(new ShinyToolbarItem { Icon = "＋", Text = "My List" });
        toolbar.Items.Add(new ShinyToolbarItem { Icon = "ℹ︎", Text = "Info" });
        toolbar.ItemClicked += (_, e) => status.Text = $"Toolbar: {e.Item.Text}";

        // ── notch ─────────────────────────────────────────────────────────
        var notch = new NotchView
        {
            HorizontalOptions = LayoutOptions.Start,
            Content = new Label { Text = "● LIVE", FontSize = 24, TextColor = Theme.Coral, FontAttributes = FontAttributes.Bold },
        };
        var expanded = false;
        notch.Tapped += (_, _) =>
        {
            expanded = !expanded;
            notch.Content = expanded
                ? new VerticalStackLayout { Spacing = 6, Children = { new Label { Text = "● LIVE  ·  Match Day", FontSize = 26, TextColor = Theme.TextPrimary, FontAttributes = FontAttributes.Bold }, new Label { Text = "2 – 1  ·  74'", FontSize = 22, TextColor = Theme.TextSecondary } } }
                : new Label { Text = "● LIVE", FontSize = 24, TextColor = Theme.Coral, FontAttributes = FontAttributes.Bold };
            status.Text = expanded ? "Notch: expanded" : "Notch: collapsed";
        };

        // ── fabs ──────────────────────────────────────────────────────────
        var fab = new Fab
        {
            Icon = "＋",
            Text = "New list",
            FabBackgroundColor = Theme.Violet,
            Command = new Command(() => status.Text = "Fab: new list"),
            HorizontalOptions = LayoutOptions.Start,
        };
        var fabMenu = new FabMenu
        {
            Icon = "≡",
            FabBackgroundColor = Theme.Indigo,
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.End,
            Items =
            {
                new FabMenuItem { Icon = "▶︎", Text = "Play", Command = new Command(() => status.Text = "FabMenu: play") },
                new FabMenuItem { Icon = "⬇︎", Text = "Download", Command = new Command(() => status.Text = "FabMenu: download") },
                new FabMenuItem { Icon = "↗︎", Text = "Share", Command = new Command(() => status.Text = "FabMenu: share") },
            },
        };

        var column = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, 30),
            Spacing = 24,
            Children =
            {
                AdaptedDemo.Header("SHINY ON APPLE TV", "App chrome", "Tooltips show on focus; Select opens toolbars and menus, Menu closes them."),
                status,
                AdaptedDemo.Section("Ribbon"),
                ribbon,
                new HorizontalStackLayout
                {
                    Spacing = 80,
                    Children =
                    {
                        new VerticalStackLayout { Spacing = 18, Children = { AdaptedDemo.Section("Tooltip"), new HorizontalStackLayout { Spacing = 30, Children = { downloadTip, share } } } },
                        new VerticalStackLayout { Spacing = 18, Children = { AdaptedDemo.Section("FloatingToolbar"), card, toolbar } },
                        new VerticalStackLayout { Spacing = 18, Children = { AdaptedDemo.Section("Notch"), notch } },
                    },
                },
                new HorizontalStackLayout
                {
                    Spacing = 80,
                    Children =
                    {
                        new VerticalStackLayout { Spacing = 18, Children = { AdaptedDemo.Section("Fab"), fab } },
                        new VerticalStackLayout { Spacing = 18, Children = { AdaptedDemo.Section("FabMenu"), fabMenu } },
                    },
                },
            },
        };

        Content = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Children =
            {
                nav,
                new ScrollView { Content = column }.Row(1),
            },
        };

        AdaptedDemo.FocusOnShown(this, download);
    }
}

static class GridRowExtensions
{
    public static T Row<T>(this T view, int row) where T : View
    {
        Grid.SetRow(view, row);
        return view;
    }
}
