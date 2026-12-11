using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Images;
using Shiny.Maui.Controls.Media;
using Shiny.Controls.MotionIcons;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's media and layout controls on Apple TV: a cover flow of posters, cached images, motion icons, a flex
/// layout of genres and the photo strip of a MediaPickerButton.
/// </summary>
public class AdaptedMediaPage : ContentPage
{
    public AdaptedMediaPage()
    {
        Background = Theme.PageBackground;
        var status = Theme.Caption("Left and Right flip the covers; Select opens one");

        // ── cover flow ────────────────────────────────────────────────────
        var covers = new CoverFlowView
        {
            ItemsSource = Catalog.Shows,
            ItemWidth = 300,
            ItemHeight = 450,
            CenterSpacing = 200,
            ItemSpacing = 90,
            HeightRequest = 600,
            ShowReflection = true,
            ItemTemplate = new DataTemplate(() =>
            {
                var image = new Image { Aspect = Aspect.AspectFill };
                image.SetBinding(Image.SourceProperty, static (Show s) => s.PosterUrl);
                return new Border { StrokeThickness = 0, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 }, Content = image };
            }),
            CaptionTemplate = new DataTemplate(() =>
            {
                var label = new Label { FontSize = 30, FontAttributes = FontAttributes.Bold, TextColor = Theme.TextPrimary, HorizontalTextAlignment = TextAlignment.Center };
                label.SetBinding(Label.TextProperty, static (Show s) => s.Title);
                return label;
            }),
        };
        covers.ItemSelected += (_, e) => status.Text = $"Cover: {(e.Item as Show)?.Title}";
        covers.PositionChanged += (_, p) => status.Text = $"Cover {p + 1} of {Catalog.Shows.Count}";

        // ── images ────────────────────────────────────────────────────────
        var images = new HorizontalStackLayout { Spacing = 24 };
        foreach (var show in Catalog.Shows.Take(3))
        {
            images.Children.Add(new Border
            {
                StrokeThickness = 0,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
                Content = new ShinyImage { Uri = show.BackdropUrl, Aspect = Aspect.AspectFill, WidthRequest = 300, HeightRequest = 170 },
            });
        }

        // ── motion icons ──────────────────────────────────────────────────
        // the first loops on its own; the others keep Shiny's default trigger (hover | press): on the TV each plays
        // while it has the focus, and Select plays it again
        var icons = new HorizontalStackLayout { Spacing = 40 };
        foreach (var (name, trigger) in new[] { ("bell", MotionTrigger.Loop), ("heart", MotionTrigger.Hover | MotionTrigger.Press), ("download", MotionTrigger.Hover | MotionTrigger.Press), ("settings", MotionTrigger.Hover | MotionTrigger.Press) })
        {
            icons.Children.Add(new MotionIconView
            {
                Icon = name,
                Trigger = trigger,
                Interval = TimeSpan.FromSeconds(1.5),
                Color = Theme.Cyan,
                WidthRequest = 72,
                HeightRequest = 72,
            });
        }

        // ── flex ──────────────────────────────────────────────────────────
        var flex = new ShinyFlexLayout
        {
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            ColumnSpacing = 18,
            RowSpacing = 18,
            WidthRequest = 1760,
        };
        foreach (var genre in Catalog.Genres.Concat(Catalog.Genres.Skip(1)))
        {
            var chip = Theme.Pill($"{genre.Glyph}  {genre.Name}", genre.Color.WithAlpha(0.3f));
            // flex grows each chip to share its row out (a Start alignment would keep the chip at its own width)
            chip.HorizontalOptions = LayoutOptions.Fill;
            ((Label)chip.Content).FontSize = 26;
            ((Label)chip.Content).HorizontalTextAlignment = TextAlignment.Center;
            ShinyFlexLayout.SetGrow(chip, 1);
            var name = genre.Name;
            chip.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => status.Text = $"Genre: {name}") });
            flex.Children.Add(chip);
        }

        // ── media picker ──────────────────────────────────────────────────
        var picker = new MediaPickerButton
        {
            MaxPhotos = 4,
            WidthRequest = 760,
            HorizontalOptions = LayoutOptions.Start,
        };
        picker.PhotoAdded += (_, _) => { status.Text = $"Photos: {picker.Photos.Count}"; };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(Theme.Gutter, 60),
                Spacing = 28,
                Children =
                {
                    AdaptedDemo.Header("SHINY ON APPLE TV", "Media & layout", "Cover flow, images, motion icons, flex layout and a photo strip."),
                    AdaptedDemo.Section("CoverFlowView"),
                    covers,
                    status,
                    new HorizontalStackLayout
                    {
                        Spacing = 60,
                        Children =
                        {
                            new VerticalStackLayout { Spacing = 16, Children = { AdaptedDemo.Section("ShinyImage"), images } },
                            new VerticalStackLayout { Spacing = 16, Children = { AdaptedDemo.Section("MotionIconView"), icons } },
                        },
                    },
                    AdaptedDemo.Section("MediaPickerButton"),
                    picker,
                    AdaptedDemo.Section("ShinyFlexLayout"),
                    flex,
                },
            },
        };

        AdaptedDemo.FocusOnShown(this, AdaptedDemo.Mode == "picker" ? picker : covers);
    }
}
