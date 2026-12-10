using Sample.Gallery.Adapted;

namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddAdapted(List<GalleryEntry> entries)
    {
        const string area = "Adapted Shiny controls";
        entries.Add(new GalleryEntry("adapted-display", "Badges, chips & avatars", "Badges, pills, avatars, chips, a button group, state view, skeleton and timeline.", area, () => Safe(() => new AdaptedDisplayPage())));
        entries.Add(new GalleryEntry("adapted-layout", "Expanders, settings & onboarding", "Accordion, a TableView settings screen and an onboarding wizard.", area, () => Safe(() => new AdaptedLayoutPage())));
        entries.Add(new GalleryEntry("adapted-collections", "Carousel & grids", "CarouselGallery, StaggeredGrid and VirtualizedGrid on native tvOS collection views.", area, () => Safe(() => new AdaptedCollectionsPage())));
        entries.Add(new GalleryEntry("adapted-glass", "Frosted glass & marquee", "FrostedGlassView as real blur / Liquid Glass over artwork, and titles that scroll only on focus.", area, () => Safe(() => new AdaptedGlassPage())));
        entries.Add(new GalleryEntry("adapted-feedback", "Toasts & dialogs", "Shiny's toasts, snackbars, dialogs and loading overlay with the remote.", area, () => Safe(() => new AdaptedFeedbackPage())));
    }

    // a demo that fails to build shows why on screen (the headless snapshots can read it)
    static Page Safe(Func<Page> create)
    {
        try
        {
            return create();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Adapted] {ex}");
            return new ContentPage
            {
                BackgroundColor = Theme.Background,
                Content = new ScrollView { Content = new Label { Text = ex.ToString(), FontSize = 20, TextColor = Theme.Coral, Margin = new Thickness(60) } },
            };
        }
    }
}
