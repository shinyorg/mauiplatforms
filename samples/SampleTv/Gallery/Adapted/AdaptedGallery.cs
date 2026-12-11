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
        entries.Add(new GalleryEntry("adapted-inputs", "Sliders & text input", "Slider, RangeSlider, ProgressBar, TextEntry, PasswordStrength, TagEntry, SecurityPin, AutoCompleteEntry and AddressEntry.", area, () => Safe(() => new AdaptedInputsPage())));
        entries.Add(new GalleryEntry("adapted-pickers", "Pickers", "DurationPicker, DateRangePicker and TimeRangePicker.", area, () => Safe(() => new AdaptedPickersPage())));
        entries.Add(new GalleryEntry("adapted-data", "Data grid & tree", "DataGrid and TreeView row by row with the remote.", area, () => Safe(() => new AdaptedDataPage())));
        entries.Add(new GalleryEntry("adapted-schedule", "Calendar, agenda, Gantt & list", "SchedulerCalendarView, SchedulerAgendaView, GanttView and SchedulerCalendarListView.", area, () => Safe(() => new AdaptedSchedulePage())));
        entries.Add(new GalleryEntry("adapted-chrome", "App chrome", "ShinyNavBar, Ribbon, Tooltip, FloatingToolbar, Notch, Fab and FabMenu.", area, () => Safe(() => new AdaptedChromePage())));
        entries.Add(new GalleryEntry("adapted-panels", "Panels & tours", "FloatingPanel, a FlyoutPanel and a Walkthrough on a ShinyContentPage.", area, () => Safe(() => new AdaptedPanelsPage())));
        entries.Add(new GalleryEntry("adapted-media", "Media & layout", "CoverFlowView, ShinyImage, MotionIconView, ShinyFlexLayout and MediaPickerButton.", area, () => Safe(() => new AdaptedMediaPage())));
        entries.Add(new GalleryEntry("adapted-tabs", "Shiny tabbed page", "ShinyTabbedPage with a ParallaxCollectionView home tab.", area, () => Safe(() => new AdaptedTabbedPage())));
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
