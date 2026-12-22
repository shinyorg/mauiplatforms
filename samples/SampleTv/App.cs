namespace Sample;

public class App : Microsoft.Maui.Controls.Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        // SAMPLETV_DUMP=1 lists the gallery (key, area, title, description) in the log, for tooling
        if (Environment.GetEnvironmentVariable("SAMPLETV_DUMP") == "1")
        {
            foreach (var e in Sample.Gallery.GalleryRegistry.All)
                Console.WriteLine($"[gallery]\t{e.Key}\t{e.Area}\t{e.Title}\t{e.Description}");
        }

        // SAMPLETV_CHECK_HANDLERS=1 lists every control type that still resolves to one of MAUI's throwing stubs (the
        // tvOS counterpart of the web's HandlerRegistrationTests, which can't run off a device): "[handlers] ok" when none
        if (Environment.GetEnvironmentVariable("SAMPLETV_CHECK_HANDLERS") == "1" && activationState?.Context.Services is { } services)
            Sample.HandlerCheck.Report(services);

        // SAMPLETV_PAGE=<gallery key> opens one demo full screen: how the headless snapshots reach each control
        if (Sample.Gallery.GalleryRegistry.Find(Environment.GetEnvironmentVariable("SAMPLETV_PAGE")) is { } entry)
            return new Window(entry.Create());

        var browse = new BrowsePage();
        var controls = new ControlsPage();

        var tabs = new TabbedPage { BackgroundColor = Theme.Background };

        var home = new NavigationPage(new HomePage(
            browseGenre: genre =>
            {
                browse.ShowGenre(genre);
                tabs.CurrentPage = browse;
            },
            showControls: () => tabs.CurrentPage = controls))
        {
            Title = "Home",
            BackgroundColor = Theme.Background,
        };

        // the Shiny TV gallery first (the app opens on it); then the backend's original sample screens
        var gallery = new Sample.Gallery.GalleryPage();
        tabs.Children.Add(gallery);
        tabs.Children.Add(home);
        tabs.Children.Add(browse);
        tabs.Children.Add(controls);
        tabs.Children.Add(new DevicePage());
        tabs.Children.Add(new MapPage());
        tabs.CurrentPage = gallery;

        var window = new Window(tabs);
        window.Activated += (s, e) => Console.WriteLine("[Lifecycle] Window Activated");
        window.Deactivated += (s, e) => Console.WriteLine("[Lifecycle] Window Deactivated");
        window.Stopped += (s, e) => Console.WriteLine("[Lifecycle] Window Stopped");
        window.Resumed += (s, e) => Console.WriteLine("[Lifecycle] Window Resumed");
        return window;
    }
}
