using Shiny.Maui.Controls;
using ShinySlider = Shiny.Maui.Controls.Slider;
using ShinyProgressBar = Shiny.Maui.Controls.ProgressBar;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's input controls on Apple TV: sliders that move with Left/Right while focused, progress bars, text fields
/// that open the TV keyboard, tags, a PIN, autocomplete and an address search, all driven with the Siri Remote.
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

        // ── text ──────────────────────────────────────────────────────────
        var name = new TextEntry
        {
            Placeholder = "Profile name",
            Variant = TextEntryVariant.Floating,
            HintText = "Shown on the profile picker",
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.Start,
        };
        var password = new PasswordStrength
        {
            Placeholder = "Password",
            MinimumLength = 8,
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.Start,
        };
        var tags = new TagEntry
        {
            Placeholder = "Add a genre",
            Tags = new System.Collections.ObjectModel.ObservableCollection<string> { "Sci-Fi", "Drama" },
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.Start,
        };
        var pinValue = Theme.Caption("Parental PIN");
        var pin = new SecurityPin
        {
            Length = 4,
            HorizontalOptions = LayoutOptions.Start,
        };
        SemanticProperties.SetDescription(pin, "Parental PIN");
        pin.Completed += (_, e) => pinValue.Text = $"Parental PIN set ({e.Value.Length} digits)";
        pin.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SecurityPin.Value))
                pinValue.Text = $"Parental PIN: {pin.Value}";
        };
        var search = new AutoCompleteEntry
        {
            Placeholder = "Search shows",
            ItemsSource = Catalog.Shows.Select(s => s.Title).ToList(),
            Threshold = 1,
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.Start,
        };
        var address = new AddressEntry
        {
            Placeholder = "Billing address",
            SearchProvider = new SampleAddresses(),
            WidthRequest = 640,
            HorizontalOptions = LayoutOptions.Start,
        };

        var right = new VerticalStackLayout
        {
            Spacing = 22,
            WidthRequest = 720,
            Children =
            {
                AdaptedDemo.Section("TextEntry"),
                name,
                AdaptedDemo.Section("PasswordStrength"),
                password,
                AdaptedDemo.Section("TagEntry"),
                tags,
                AdaptedDemo.Section("SecurityPin"),
                pin,
                pinValue,
                AdaptedDemo.Section("AutoCompleteEntry"),
                search,
                AdaptedDemo.Section("AddressEntry"),
                address,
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
                    AdaptedDemo.Header("SHINY ON APPLE TV", "Sliders & text input", "Select on a field opens the TV keyboard; Left and Right move a focused slider, Select switches a range's thumb."),
                    new HorizontalStackLayout { Spacing = 80, Children = { right, left } },
                },
            },
        };

        AdaptedDemo.FocusOnShown(this, name);
    }

    /// <summary>A fixed address book standing in for a geocoder (the demo shouldn't need the network).</summary>
    sealed class SampleAddresses : IAddressSearchProvider
    {
        static readonly Address[] All =
        [
            new("1 Infinite Loop, Cupertino, CA 95014, USA", "1", "Infinite Loop", "Cupertino", "CA", "95014", "USA", "US", 37.3318, -122.0312),
            new("1 Apple Park Way, Cupertino, CA 95014, USA", "1", "Apple Park Way", "Cupertino", "CA", "95014", "USA", "US", 37.3349, -122.0090),
            new("100 Queen St W, Toronto, ON M5H 2N2, Canada", "100", "Queen St W", "Toronto", "ON", "M5H 2N2", "Canada", "CA", 43.6534, -79.3841),
            new("10 Downing Street, London SW1A 2AA, UK", "10", "Downing Street", "London", null, "SW1A 2AA", "United Kingdom", "GB", 51.5034, -0.1276),
            new("221B Baker Street, London NW1 6XE, UK", "221B", "Baker Street", "London", null, "NW1 6XE", "United Kingdom", "GB", 51.5238, -0.1586),
        ];

        public Task<IList<Address>> SearchAsync(string query, string? countryCodes, CancellationToken ct)
        {
            IList<Address> found = All.Where(a => a.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            return Task.FromResult(found);
        }
    }
}
