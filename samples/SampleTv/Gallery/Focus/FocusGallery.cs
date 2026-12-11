using Sample.Gallery.Focus;

namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddFocus(List<GalleryEntry> entries)
    {
        entries.Add(new("focus-effects", "Focus effects", "TvFocus.Effect: lift, scale, glow, lift + glow, or your own Focused state.", "Focus & remote", () => new FocusEffectsPage()));
        entries.Add(new("remote-catcher", "Remote catcher", "Take every press and swipe for a mode of your own; FocusGuide bridges gaps.", "Focus & remote", () => new RemoteCatcherPage()));
    }
}
