using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Cells;
using Shiny.Maui.Controls.Sections;
using Shiny.Maui.Controls.TvOS;
using SwitchCell = Shiny.Maui.Controls.Cells.SwitchCell;
using TableRoot = Shiny.Maui.Controls.Sections.TableRoot;
using TableSection = Shiny.Maui.Controls.Sections.TableSection;
using TableView = Shiny.Maui.Controls.TableView;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's layout controls on Apple TV: an accordion of expanders, a TableView settings screen and an onboarding
/// wizard. Headers, cells and wizard buttons take the remote's focus; Select expands, toggles and steps.
/// SAMPLETV_FOCUS=settings or wizard starts the focus in that column.
/// </summary>
public class AdaptedLayoutPage : ContentPage
{
    public AdaptedLayoutPage()
    {
        Background = Theme.PageBackground;
        var tv = TvTheme.Current;

        // ── accordion ─────────────────────────────────────────────────────
        var accordion = new Accordion
        {
            SelectionMode = AccordionSelectionMode.Single,
            CornerRadius = 22,
            Spacing = 16,
            HeaderBackgroundColor = tv.Surface,
            ContentBackgroundColor = tv.Surface,
            Children =
            {
                Section("Season 1", "8 episodes · 2025", Theme.Body("Orbital follows a crew of six keeping a failing station alive. Every episode is available in 4K HDR with Dolby Atmos.", 26)),
                Section("Cast & Crew", "Mara Lin, Theo Akande, June Park", Theme.Body("Created by Sasha Moreau. Music by the Halcyon Ensemble.", 26)),
                Section("Audio & Subtitles", "English, Español, Français", Theme.Body("Audio: English (Atmos), Spanish, French. Subtitles: 14 languages, SDH.", 26)),
            },
        };
        ((Expander)accordion.Children[0]).IsExpanded = true;

        // ── settings ──────────────────────────────────────────────────────
        var settings = new TableView
        {
            SeparatorColor = tv.Hairline,
            HeightRequest = 740,
            Root = new TableRoot
            {
                Sections =
                {
                    new TableSection
                    {
                        Title = "Playback",
                        Cells =
                        {
                            new SwitchCell { Title = "Autoplay Next Episode", On = true },
                            new SwitchCell { Title = "Autoplay Previews", Description = "Trailers play while you browse" },
                            new TextPickerCell { Title = "Video Quality", ItemsSource = new[] { "Automatic", "4K HDR", "1080p", "Data Saver" }, SelectedIndex = 1, PickerTitle = "Video Quality" },
                            // DisplayMember: the picker lists each track by its Name (a record prints every field)
                            new TextPickerCell { Title = "Audio", ItemsSource = AudioTracks, DisplayMember = nameof(AudioTrack.Name), SelectedIndex = 0, PickerTitle = "Audio Language" },
                        },
                    },
                    new TableSection
                    {
                        Title = "Account",
                        Cells =
                        {
                            new LabelCell { Title = "Signed in as", ValueText = "allan@example.com" },
                            new CommandCell { Title = "Manage Profiles", ValueText = "4", ShowArrow = true, Command = new Command(() => { }) },
                            new ButtonCell { Title = "Sign Out", ButtonTextColor = tv.Live, Command = new Command(() => { }) },
                        },
                    },
                },
            },
        };

        // ── onboarding wizard ────────────────────────────────────────────
        var wizard = new Wizard
        {
            ProgressStyle = WizardProgressStyle.Dots,
            ShowStepTitles = true,
            NextText = "Continue",
            FinishText = "Start Watching",
            HeightRequest = 620,
            Steps =
            {
                Step("Welcome", "🍿", "Welcome to Orbital+", "Thousands of films and series, in 4K, on every screen in your home."),
                Step("Profiles", "👪", "Who's watching?", "Give everyone their own profile, Up Next and recommendations."),
                Step("Ready", "✨", "You're all set", "Press Select on anything to start watching."),
            },
        };

        // ── a top tab bar, tvOS style: text tabs in a floating pill ───────
        var tabs = new ShinyTabBar
        {
            BarStyle = TabBarStyle.Floating,
            LabelMode = TabLabelMode.Always,
            IndicatorStyle = TabIndicatorStyle.Underline,
            FontSize = 26,
            BarHeight = 76,
            BarCornerRadius = 38,
            BarBackgroundColor = tv.Surface,
            SelectedColor = tv.TextPrimary,
            UnselectedColor = tv.TextMuted,
            IndicatorColor = tv.Accent,
            RespectSafeArea = false,
            HasShadow = false,
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.End,
            VerticalOptions = LayoutOptions.Start,
            Items =
            {
                new ShinyTabItem { Title = "Overview" },
                new ShinyTabItem { Title = "Episodes" },
                new ShinyTabItem { Title = "Settings" },
            },
        };

        var columns = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 56,
        };
        columns.Add(Column("Accordion", accordion), 0);
        columns.Add(Column("Settings", settings), 1);
        columns.Add(Column("Onboarding", Theme.Card(wizard, 28, new Thickness(36, 32))), 2);

        Content = new VerticalStackLayout
        {
            Spacing = 32,
            Padding = new Thickness(Theme.Gutter, 60, Theme.Gutter, 40),
            Children =
            {
                new Grid
                {
                    Children =
                    {
                        AdaptedDemo.Header("Adapted · Layout", "Expanders, settings and onboarding",
                            "Shiny's Accordion, TableView, Wizard and ShinyTabBar with the remote: Select expands, toggles, steps and switches tabs."),
                        tabs,
                    },
                },
                columns,
            },
        };

        VisualElement start = AdaptedDemo.Mode switch
        {
            "settings" => settings,
            "wizard" => wizard,
            "tabs" => tabs,
            _ => accordion,
        };
        AdaptedDemo.FocusOnShown(this, start);
    }

    static View Column(string title, View content) => new VerticalStackLayout
    {
        Spacing = 20,
        Children = { AdaptedDemo.Section(title), content },
    };

    internal record AudioTrack(string Name, string Code);

    static readonly AudioTrack[] AudioTracks = [new("English (Dolby Atmos)", "en"), new("Español", "es"), new("Français", "fr"), new("Deutsch", "de")];

    static Expander Section(string title, string detail, View body) => new()
    {
        HeaderText = title,
        HeaderDetail = detail,
        HeaderFontSize = 30,
        HeaderFontAttributes = FontAttributes.Bold,
        HeaderPadding = new Thickness(28, 22),
        Content = new ContentView { Padding = new Thickness(28, 0, 28, 26), Content = body },
    };

    static WizardStep Step(string name, string glyph, string title, string body) => new()
    {
        Name = name,
        Title = name,
        Content = new VerticalStackLayout
        {
            Spacing = 18,
            Padding = new Thickness(0, 28),
            Children =
            {
                new Label { Text = glyph, FontSize = 96, HorizontalOptions = LayoutOptions.Center },
                new Label { Text = title, FontSize = 38, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary, HorizontalTextAlignment = TextAlignment.Center },
                new Label { Text = body, FontSize = 26, TextColor = Theme.TextSecondary, HorizontalTextAlignment = TextAlignment.Center },
            },
        },
    };
}
