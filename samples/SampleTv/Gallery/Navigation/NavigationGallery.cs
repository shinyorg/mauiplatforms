namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddNavigation(List<GalleryEntry> entries)
    {
        entries.Add(new GalleryEntry("sidebar", "Sidebar", "The tvOS 18 sidebar: a slim column of icons that widens with titles when the focus moves in.", "Navigation", () => new SidebarDemoPage()));
        entries.Add(new GalleryEntry("sidebar-header", "Sidebar under a top bar", "A sidebar beneath buttons of the page's own: moving from them into the sidebar keeps the focus there.", "Navigation", () => new SidebarHeaderDemoPage()));
        entries.Add(new GalleryEntry("tab-strip", "Tab strip", "A tab strip with a sliding pill, anywhere in a page; focusing a tab selects it.", "Navigation", () => new TabStripDemoPage()));
    }
}
