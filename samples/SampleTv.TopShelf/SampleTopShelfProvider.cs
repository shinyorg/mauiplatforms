using Foundation;
using ObjCRuntime;
using Shiny.Maui.Controls.TvOS.TopShelf;

namespace SampleTv.TopShelf;

/// <summary>
/// The extension's principal class (NSExtensionPrincipalClass in Info.plist). Everything is in the base class: it reads
/// the document SampleTv's ITopShelfStore wrote to the App Group named by ShinyTopShelfAppGroup in Info.plist.
/// </summary>
[Register("SampleTopShelfProvider")]
public class SampleTopShelfProvider : ShinyTopShelfProvider
{
    public SampleTopShelfProvider() { }

    // tvOS creates the provider from Objective-C
    protected SampleTopShelfProvider(NativeHandle handle) : base(handle) { }
}
