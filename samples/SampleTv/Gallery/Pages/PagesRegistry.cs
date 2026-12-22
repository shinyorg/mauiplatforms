using Sample.Gallery.Pages;

namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddPages(List<GalleryEntry> entries)
    {
        const string area = "Pages and navigation";
        entries.Add(new("pages-modal", "Modal pages", "PushModalAsync, nested modals, a modal NavigationPage; Menu closes the top one.", area, () => new ModalDemoPage()));
        entries.Add(new("pages-flyout", "FlyoutPage", "The flyout as a side menu: move left or press Menu to open it.", area, () => new FlyoutDemoPage(docked: false)));
        entries.Add(new("pages-flyout-docked", "FlyoutPage, docked", "FlyoutLayoutBehavior.Split: the menu stays beside the detail.", area, () => new FlyoutDemoPage(docked: true)));
        entries.Add(new("pages-shell", "Shell", "Tabs, top tabs, a flyout and routes with query parameters.", area, () => new ShellDemo(FlyoutBehavior.Flyout)));
        entries.Add(new("pages-shell-locked", "Shell, locked flyout", "FlyoutBehavior.Locked: the flyout docked beside the pages.", area, () => new ShellDemo(FlyoutBehavior.Locked)));
    }
}

/// <summary>Demos that must be the window's page (a Shell can't be pushed modally).</summary>
public static class WindowDemo
{
    /// <summary>Puts <paramref name="page"/> in <paramref name="window"/> when it's a Shell demo; its exit item puts the old page back.</summary>
    public static bool TryOpen(Page page, Window? window)
    {
        if (page is not ShellDemo shell || window is null)
            return false;
        var previous = window.Page;
        shell.Exit = () => window.Page = previous;
        window.Page = shell;
        return true;
    }
}
