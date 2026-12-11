using Shiny.Maui.Controls;
using ShinySlider = Shiny.Maui.Controls.Slider;
using ShinyProgressBar = Shiny.Maui.Controls.ProgressBar;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's sliders and progress bars on Apple TV: a slider moves with Left/Right while focused, and Select switches a
/// range's thumb. (Shiny's text-entry controls aren't for TV: see docs/tvos-controls/adapted.md.)
/// </summary>
public class AdaptedInputsPage : ContentPage
{
    public AdaptedInputsPage()
    {
        Background = Theme.PageBackground;

        // ── sliders & progress ────────────────────────────────────────────
        var volumeValue = Theme.Caption("Volume 40");
        var volume = new ShinySlider
        {
            Minimum = 0,
            Maximum = 100,
            Step = 5,
            Value = 40,
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.Start,
        };
        volume.ValueChangedEvent += (_, _) => volumeValue.Text = $"Volume {volume.Value:0}";

        var priceValue = Theme.Caption("Price $20 – $60");
        var price = new RangeSlider
        {
            Minimum = 0,
            Maximum = 100,
            Step = 5,
            LowerValue = 20,
            UpperValue = 60,
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.Start,
        };
        price.RangeChanged += (_, _) => priceValue.Text = $"Price ${price.LowerValue:0} – ${price.UpperValue:0}";

        var download = new ShinyProgressBar
        {
            Value = 0.35,
            Maximum = 1,
            ShowText = true,
            UseGradient = true,
            GradientStartColor = Theme.Violet,
            GradientEndColor = Theme.Cyan,
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.Start,
        };
        var segments = new ShinyProgressBar
        {
            Value = 3,
            Maximum = 5,
            Segments = 5,
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.Start,
        };
        var busy = new ShinyProgressBar
        {
            IsIndeterminate = true,
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.Start,
        };
        var advance = AdaptedDemo.Action("Advance download", () =>
        {
            download.Value = download.Value >= 1 ? 0 : Math.Min(1, download.Value + 0.15);
            segments.Value = segments.Value >= 5 ? 0 : segments.Value + 1;
            return Task.CompletedTask;
        });

        var left = new VerticalStackLayout
        {
            Spacing = 22,
            WidthRequest = 720,
            HorizontalOptions = LayoutOptions.Start,
            Children =
            {
                AdaptedDemo.Section("Slider"),
                volume,
                volumeValue,
                AdaptedDemo.Section("RangeSlider"),
                price,
                priceValue,
                AdaptedDemo.Section("ProgressBar"),
                download,
                segments,
                busy,
                advance,
            },
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(Theme.Gutter, 60),
                Spacing = 36,
                Children =
                {
                    AdaptedDemo.Header("SHINY ON APPLE TV", "Sliders & progress", "Left and Right move a focused slider; Select switches a range's thumb."),
                    left,
                },
            },
        };

        AdaptedDemo.FocusOnShown(this, volume);
    }
}
