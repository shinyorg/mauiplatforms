using Foundation;
using ObjCRuntime;
using TVServices;

namespace Shiny.Maui.Controls.TvOS.TopShelf;

/// <summary>
/// The Top Shelf extension's content provider. It reads the <see cref="TopShelfDocument"/> the app wrote to the App
/// Group container and turns it into tvOS's carousel or sectioned content.
/// </summary>
/// <remarks>
/// Subclass it in the extension, register the subclass for Objective-C and name it as the extension's
/// <c>NSExtensionPrincipalClass</c>:
/// <code>
/// [Register("TopShelfProvider")]
/// public class TopShelfProvider : ShinyTopShelfProvider
/// {
///     protected TopShelfProvider(NativeHandle handle) : base(handle) { }
///     protected override string? AppGroup => "group.com.mycompany.myapp";
/// }
/// </code>
/// By default the App Group comes from the extension's Info.plist (<see cref="TopShelfStorage.AppGroupInfoKey"/>).
/// </remarks>
public class ShinyTopShelfProvider : TVTopShelfContentProvider
{
    public ShinyTopShelfProvider() { }

    protected ShinyTopShelfProvider(NativeHandle handle) : base(handle) { }

    /// <summary>The App Group shared with the app; defaults to the extension's Info.plist <c>ShinyTopShelfAppGroup</c>.</summary>
    protected virtual string? AppGroup => TopShelfStorage.AppGroupFromInfoPlist();

    public override void LoadTopShelfContent(Action<ITVTopShelfContent> completionHandler)
    {
        ITVTopShelfContent? content = null;
        try
        {
            var group = AppGroup;
            var document = group == null ? null : TopShelfStorage.Read(group);
            content = document == null ? null : CreateContent(document);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[TopShelf] {ex}");
        }

        // nil tells tvOS there's no dynamic content: it shows the app's static Top Shelf image instead
        completionHandler(content!);
    }

    /// <summary>Turns the document into native content; override to adjust items (or build them some other way).</summary>
    protected virtual ITVTopShelfContent? CreateContent(TopShelfDocument document) => TopShelfContentBuilder.Build(document);
}

/// <summary>Turns a <see cref="TopShelfDocument"/> into <c>TVTopShelfCarouselContent</c> or <c>TVTopShelfSectionedContent</c>.</summary>
public static class TopShelfContentBuilder
{
    /// <summary>The native content, or null when the document has nothing to show.</summary>
    public static ITVTopShelfContent? Build(TopShelfDocument document) => document.Kind switch
    {
        TopShelfContentKind.Carousel when document.Carousel is { Items.Count: > 0 } carousel => BuildCarousel(carousel),
        TopShelfContentKind.Sectioned when document.Sections is { Count: > 0 } sections => BuildSections(sections),
        _ => null,
    };

    public static TVTopShelfCarouselContent BuildCarousel(TopShelfCarousel carousel)
    {
        var style = carousel.Style == TopShelfCarouselStyle.Details
            ? TVTopShelfCarouselContentStyle.Details
            : TVTopShelfCarouselContentStyle.Actions;
        var items = carousel.Items.Select(BuildCarouselItem).ToArray();
        return new TVTopShelfCarouselContent(style, items);
    }

    public static TVTopShelfCarouselItem BuildCarouselItem(TopShelfCarouselItem source)
    {
        var item = new TVTopShelfCarouselItem(source.Id)
        {
            Title = source.Title,
            ContextTitle = source.ContextTitle,
            Summary = source.Summary,
            Genre = source.Genre,
            Duration = source.Duration?.TotalSeconds ?? 0,
            MediaOptions = ToMediaOptions(source.MediaOptions),
        };
        if (source.CreationDate is { } created)
            item.CreationDate = (NSDate)created.UtcDateTime;
        if (ToUrl(source.PreviewVideoUrl) is { } preview)
            item.PreviewVideoUrl = preview;
        if (source.Attributes is { Count: > 0 } attributes)
            item.NamedAttributes = attributes.Select(a => new TVTopShelfNamedAttribute(a.Name, a.Values.ToArray())).ToArray();

        SetCommon(item, source.ImageUrl, source.ImageUrl2x, source.PlayUrl, source.DisplayUrl);
        return item;
    }

    public static TVTopShelfSectionedContent BuildSections(IEnumerable<TopShelfSection> sections)
    {
        var collections = sections
            .Where(s => s.Items.Count > 0)
            .Select(BuildSection)
            .ToArray();
        return new TVTopShelfSectionedContent(collections);
    }

    public static TVTopShelfItemCollection BuildSection(TopShelfSection section)
    {
        var shape = ToShape(section.Shape);
        TVTopShelfItem[] items = section.Items.Select(i => (TVTopShelfItem)BuildSectionedItem(i, shape)).ToArray();
        return new TVTopShelfItemCollection(items) { Title = section.Title };
    }

    public static TVTopShelfSectionedItem BuildSectionedItem(TopShelfItem source, TVTopShelfSectionedItemImageShape shape)
    {
        var item = new TVTopShelfSectionedItem(source.Id)
        {
            Title = source.Title,
            ImageShape = shape,
        };
        if (source.PlaybackProgress is { } progress)
            item.PlaybackProgress = Math.Clamp(progress, 0, 1);

        SetCommon(item, source.ImageUrl, source.ImageUrl2x, source.PlayUrl, source.DisplayUrl);
        return item;
    }

    /// <summary>The 1x image size tvOS draws for <paramref name="shape"/> in a sectioned row.</summary>
    public static (double Width, double Height) ImageSize(TopShelfImageShape shape)
    {
        var size = TVTopShelfSectionedContent.GetImageSize(ToShape(shape));
        return (size.Width, size.Height);
    }

    static void SetCommon(TVTopShelfItem item, string? image, string? image2x, string? play, string? display)
    {
        if (ToUrl(image) is { } url1x)
            item.SetImageUrl(url1x, TVTopShelfItemImageTraits.Scale1x);
        if (ToUrl(image2x ?? image) is { } url2x)
            item.SetImageUrl(url2x, TVTopShelfItemImageTraits.Scale2x);
        if (ToUrl(play) is { } playUrl)
            item.PlayAction = new TVTopShelfAction(playUrl);
        if (ToUrl(display) is { } displayUrl)
            item.DisplayAction = new TVTopShelfAction(displayUrl);
    }

    static NSUrl? ToUrl(string? value) => string.IsNullOrWhiteSpace(value) ? null : NSUrl.FromString(value);

    static TVTopShelfSectionedItemImageShape ToShape(TopShelfImageShape shape) => shape switch
    {
        TopShelfImageShape.Square => TVTopShelfSectionedItemImageShape.Square,
        TopShelfImageShape.Landscape => TVTopShelfSectionedItemImageShape.Hdtv,
        _ => TVTopShelfSectionedItemImageShape.Poster,
    };

    static TVTopShelfCarouselItemMediaOptions ToMediaOptions(TopShelfMediaOptions options)
    {
        TVTopShelfCarouselItemMediaOptions result = 0;
        if (options.HasFlag(TopShelfMediaOptions.HD))
            result |= TVTopShelfCarouselItemMediaOptions.VideoResolutionHD;
        if (options.HasFlag(TopShelfMediaOptions.UltraHD4K))
            result |= TVTopShelfCarouselItemMediaOptions.VideoResolution4K;
        if (options.HasFlag(TopShelfMediaOptions.Hdr))
            result |= TVTopShelfCarouselItemMediaOptions.VideoColorSpaceHdr;
        if (options.HasFlag(TopShelfMediaOptions.DolbyVision))
            result |= TVTopShelfCarouselItemMediaOptions.VideoColorSpaceDolbyVision;
        if (options.HasFlag(TopShelfMediaOptions.DolbyAtmos))
            result |= TVTopShelfCarouselItemMediaOptions.AudioDolbyAtmos;
        if (options.HasFlag(TopShelfMediaOptions.ClosedCaptions))
            result |= TVTopShelfCarouselItemMediaOptions.AudioTranscriptionClosedCaptioning;
        if (options.HasFlag(TopShelfMediaOptions.Sdh))
            result |= TVTopShelfCarouselItemMediaOptions.AudioTranscriptionSdh;
        if (options.HasFlag(TopShelfMediaOptions.AudioDescription))
            result |= TVTopShelfCarouselItemMediaOptions.AudioDescription;
        return result;
    }
}
