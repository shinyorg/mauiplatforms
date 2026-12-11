using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery;

/// <summary>The frame every card demo sits in: a header, the demo, and a status line that echoes what Select did.</summary>
public abstract class CardDemoPage : ContentPage
{
    protected readonly Label Status = new()
    {
        FontSize = 26,
        TextColor = Theme.TextSecondary,
        Text = "Move with the remote; press Select on a card.",
    };

    protected CardDemoPage(string eyebrow, string title, string description, View demo)
    {
        Background = Theme.PageBackground;
        Content = new Grid
        {
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
            Padding = new Thickness(0, 60, 0, 60),
            Children =
            {
                new VerticalStackLayout
                {
                    Spacing = 8,
                    Padding = new Thickness(Theme.Gutter, 0),
                    Children =
                    {
                        Theme.Eyebrow(eyebrow, Theme.Violet),
                        Theme.Display(title),
                        Theme.Body(description, 30),
                    },
                },
                Row(demo, 1),
                Row(new ContentView { Padding = new Thickness(Theme.Gutter, 0), Content = Status }, 2),
            },
        };
    }

    static View Row(View view, int row)
    {
        Grid.SetRow(view, row);
        return view;
    }

    protected void Echo(string text) => Status.Text = text;

    protected static Label Heading(string text) => new()
    {
        Text = text,
        FontSize = 30,
        FontAttributes = FontAttributes.Bold,
        TextColor = Theme.TextSecondary,
    };
}

public class PosterCardDemoPage : CardDemoPage
{
    public PosterCardDemoPage() : this(new HorizontalStackLayout { Spacing = 56, Padding = new Thickness(Theme.Gutter, 40, Theme.Gutter, 0), VerticalOptions = LayoutOptions.Center }) { }

    PosterCardDemoPage(HorizontalStackLayout row) : base(
        "TVUIKit · TVPosterView",
        "PosterCard",
        "Real tvOS parallax and specular highlight. The title reveals on focus; badges and progress ride the artwork.",
        row)
    {
        var shows = Catalog.Shows;
        row.Children.Add(Card(shows[0], CardShape.Poster, preferred: true));
        row.Children.Add(Card(shows[3], CardShape.Poster));
        row.Children.Add(Card(shows[2], CardShape.Poster, progress: 0.62));
        row.Children.Add(Card(shows[1], CardShape.Landscape, wide: true, progress: 0.35));
        row.Children.Add(Card(shows[6], CardShape.Square));
    }

    PosterCard Card(Show show, CardShape shape, bool preferred = false, bool wide = false, double progress = 0)
    {
        var media = wide ? ShowMedia.Wide(show) : ShowMedia.From(show);
        var card = new PosterCard
        {
            Image = media.Image,
            Title = media.Title,
            Subtitle = media.Subtitle,
            Shape = shape,
            Badge = media.Badge,
            Progress = progress,
            VerticalOptions = LayoutOptions.Start,
        };
        card.Clicked += (_, _) => Echo($"Selected “{show.Title}”");
        if (preferred)
            TvFocus.SetIsPreferred(card, true);
        return card;
    }
}

public class LockupCardDemoPage : CardDemoPage
{
    public LockupCardDemoPage() : this(new HorizontalStackLayout { Spacing = 56, Padding = new Thickness(Theme.Gutter, 40, Theme.Gutter, 0), VerticalOptions = LayoutOptions.Center }) { }

    LockupCardDemoPage(HorizontalStackLayout row) : base(
        "TVUIKit · TVCardView",
        "LockupCard",
        "The system card platter, lift and motion around any MAUI content.",
        row)
    {
        row.Children.Add(Plan("Shiny+", "$9.99 / month", "4K HDR · Dolby Atmos · 6 profiles", Theme.Violet, preferred: true));
        row.Children.Add(Plan("Shiny+ Family", "$14.99 / month", "Everything, plus offline downloads", Theme.Cyan));
        row.Children.Add(Stat("12", "New this week", Theme.Amber));
        row.Children.Add(Stat("4K", "Dolby Vision", Theme.Emerald));
    }

    LockupCard Plan(string name, string price, string detail, Color accent, bool preferred = false)
    {
        var card = new LockupCard
        {
            WidthRequest = 520,
            VerticalOptions = LayoutOptions.Start,
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    Theme.Eyebrow("Plan", accent),
                    new Label { Text = name, FontSize = 44, FontAttributes = FontAttributes.Bold, TextColor = Colors.White },
                    new Label { Text = price, FontSize = 32, TextColor = Theme.TextPrimary },
                    new Label { Text = detail, FontSize = 24, TextColor = Theme.TextSecondary },
                },
            },
        };
        card.Clicked += (_, _) => Echo($"Chose {name}");
        if (preferred)
            TvFocus.SetIsPreferred(card, true);
        return card;
    }

    LockupCard Stat(string value, string caption, Color accent)
    {
        var card = new LockupCard
        {
            WidthRequest = 300,
            VerticalOptions = LayoutOptions.Start,
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Label { Text = value, FontSize = 96, FontAttributes = FontAttributes.Bold, TextColor = accent },
                    new Label { Text = caption, FontSize = 26, TextColor = Theme.TextSecondary },
                },
            },
        };
        card.Clicked += (_, _) => Echo($"{value} {caption}");
        return card;
    }
}

public class MonogramDemoPage : CardDemoPage
{
    public MonogramDemoPage() : this(new HorizontalStackLayout { Spacing = 60, Padding = new Thickness(Theme.Gutter, 40, Theme.Gutter, 0), VerticalOptions = LayoutOptions.Center }) { }

    MonogramDemoPage(HorizontalStackLayout row) : base(
        "MonogramView · profiles & cast",
        "MonogramView",
        "Profiles and cast: a photo, or the person's initials on the system monogram.",
        row)
    {
        var roles = new[] { "Commander Vale", "Dr. Iris Chen", "Pilot", "Engineer", "Navigator", "Medic" };
        for (var i = 0; i < 6; i++)
        {
            var name = ShowMedia.Cast[i];
            var person = new MonogramView
            {
                Name = name,
                Subtitle = roles[i],
                Image = i is 1 or 4 ? $"https://picsum.photos/seed/cast{i}/300/300" : null,
                // six across the title-safe width, with room for the focused lift at the ends
                WidthRequest = 220,
                VerticalOptions = LayoutOptions.Start,
            };
            person.Clicked += (_, _) => Echo($"Profile: {name}");
            if (i == 0)
                TvFocus.SetIsPreferred(person, true);
            row.Children.Add(person);
        }
    }
}

public class CaptionButtonDemoPage : CardDemoPage
{
    public CaptionButtonDemoPage() : this(new HorizontalStackLayout { Spacing = 48, Padding = new Thickness(Theme.Gutter, 40, Theme.Gutter, 0), VerticalOptions = LayoutOptions.Center }) { }

    CaptionButtonDemoPage(HorizontalStackLayout row) : base(
        "TVUIKit · TVCaptionButtonView",
        "CaptionButton",
        "The TV app's action row: a platter with a symbol, a caption beneath, and motion as you touch the remote.",
        row)
    {
        row.Children.Add(Button("play.fill", "Play", "S1, E3", preferred: true));
        row.Children.Add(Button("film", "Trailer"));
        row.Children.Add(Button("plus", "Up Next"));
        row.Children.Add(Button("hand.thumbsup", "Rate"));
        row.Children.Add(Button("square.and.arrow.up", "Share"));
        var text = new CaptionButton { Text = "4K", Title = "Quality", VerticalOptions = LayoutOptions.Start };
        text.Clicked += (_, _) => Echo("Quality");
        row.Children.Add(text);
    }

    CaptionButton Button(string symbol, string title, string? subtitle = null, bool preferred = false)
    {
        var button = new CaptionButton { Symbol = symbol, Title = title, Subtitle = subtitle, VerticalOptions = LayoutOptions.Start };
        button.Clicked += (_, _) => Echo(title);
        if (preferred)
            TvFocus.SetIsPreferred(button, true);
        return button;
    }
}

public class DigitEntryDemoPage : CardDemoPage
{
    public DigitEntryDemoPage() : this(new HorizontalStackLayout { Spacing = 48, Padding = new Thickness(Theme.Gutter, 40, Theme.Gutter, 0), VerticalOptions = LayoutOptions.Center }) { }

    DigitEntryDemoPage(HorizontalStackLayout row) : base(
        "TVUIKit · TVDigitEntryViewController",
        "Digit entry",
        "ITvDigitEntry presents the system PIN screen and returns the digits, or null on Menu.",
        row)
    {
        var pin = new CaptionButton { Symbol = "lock.fill", Title = "Profile PIN", Subtitle = "4 digits, hidden", VerticalOptions = LayoutOptions.Start };
        pin.Clicked += async (_, _) =>
        {
            var digits = await Entry.RequestAsync("Enter PIN", "Enter the 4-digit PIN for Maya's profile.");
            Echo(digits == null ? "Cancelled" : $"PIN entered: {digits} ({digits.Length} digits)");
        };
        TvFocus.SetIsPreferred(pin, true);

        var code = new CaptionButton { Symbol = "number", Title = "Sign-in code", Subtitle = "6 digits, shown", VerticalOptions = LayoutOptions.Start };
        code.Clicked += async (_, _) =>
        {
            var digits = await Entry.RequestAsync("Enter Code", "Enter the code shown on shiny.tv/activate.", 6, isSecure: false);
            Echo(digits == null ? "Cancelled" : $"Code: {digits}");
        };

        row.Children.Add(pin);
        row.Children.Add(code);

        // SAMPLETV_FOCUS=digit-entry opens the PIN screen straight away (headless snapshots)
        if (Environment.GetEnvironmentVariable("SAMPLETV_FOCUS") == "digit-entry")
        {
            Loaded += async (_, _) =>
            {
                await Task.Delay(800);
                var digits = await Entry.RequestAsync("Enter PIN", "Enter the 4-digit PIN for Maya's profile.");
                Echo(digits == null ? "Cancelled" : $"PIN entered: {digits} ({digits.Length} digits)");
            };
        }
    }

    static ITvDigitEntry Entry =>
        IPlatformApplication.Current?.Services.GetService<ITvDigitEntry>() ?? TvDigitEntry.Default;
}

public static partial class GalleryRegistry
{
    static partial void AddCards(List<GalleryEntry> entries)
    {
        const string area = "Cards";
        entries.Add(new("poster-card", "PosterCard", "TVPosterView with parallax, badges and progress.", area, () => new PosterCardDemoPage()));
        entries.Add(new("lockup-card", "LockupCard", "TVCardView around any MAUI content.", area, () => new LockupCardDemoPage()));
        entries.Add(new("monogram", "MonogramView", "Profiles and cast: initials or a photo that lifts and tilts under the focus.", area, () => new MonogramDemoPage()));
        entries.Add(new("caption-button", "CaptionButton", "Play / Trailer / Up Next action rows.", area, () => new CaptionButtonDemoPage()));
        entries.Add(new("digit-entry", "Digit entry", "The system PIN screen as an awaitable service.", area, () => new DigitEntryDemoPage()));
    }
}
