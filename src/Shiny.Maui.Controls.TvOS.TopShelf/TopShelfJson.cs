using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Shiny.Maui.Controls.TvOS.TopShelf;

/// <summary>
/// The Top Shelf document's JSON (camelCase names, enums as their names, nulls left out), written with
/// <see cref="Utf8JsonWriter"/> and read with <see cref="JsonDocument"/>: no reflection, not even the metadata
/// System.Text.Json's generated contexts carry, so it trims and AOT-compiles (AGENTS.md).
/// </summary>
public static class TopShelfJson
{
    static readonly JsonWriterOptions WriterOptions = new() { Indented = true };

    /// <summary>The document as JSON text.</summary>
    public static string Serialize(TopShelfDocument document)
    {
        using var stream = new MemoryStream();
        Serialize(stream, document);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    /// <summary>Writes the document to a stream as UTF-8 JSON.</summary>
    public static void Serialize(Stream stream, TopShelfDocument document)
    {
        using var writer = new Utf8JsonWriter(stream, WriterOptions);
        WriteDocument(writer, document);
    }

    /// <summary>Reads a document; throws <see cref="JsonException"/> for malformed JSON.</summary>
    public static TopShelfDocument? Deserialize(string json)
    {
        using var document = JsonDocument.Parse(json);
        return ReadDocument(document.RootElement);
    }

    /// <summary>Reads a document from a UTF-8 stream; throws <see cref="JsonException"/> for malformed JSON.</summary>
    public static TopShelfDocument? Deserialize(Stream stream)
    {
        using var document = JsonDocument.Parse(stream);
        return ReadDocument(document.RootElement);
    }

    // ── Writing ──────────────────────────────────────────────────────────

    static void WriteDocument(Utf8JsonWriter writer, TopShelfDocument document)
    {
        writer.WriteStartObject();
        writer.WriteNumber("version", document.Version);
        writer.WriteString("kind", document.Kind.ToString());
        if (document.Carousel is { } carousel)
        {
            writer.WritePropertyName("carousel");
            WriteCarousel(writer, carousel);
        }
        if (document.Sections is { } sections)
        {
            writer.WriteStartArray("sections");
            foreach (var section in sections)
                WriteSection(writer, section);
            writer.WriteEndArray();
        }
        writer.WriteString("updatedAt", document.UpdatedAt);
        writer.WriteEndObject();
    }

    static void WriteCarousel(Utf8JsonWriter writer, TopShelfCarousel carousel)
    {
        writer.WriteStartObject();
        writer.WriteString("style", carousel.Style.ToString());
        writer.WriteStartArray("items");
        foreach (var item in carousel.Items)
            WriteCarouselItem(writer, item);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    static void WriteCarouselItem(Utf8JsonWriter writer, TopShelfCarouselItem item)
    {
        writer.WriteStartObject();
        writer.WriteString("id", item.Id);
        WriteOptional(writer, "title", item.Title);
        WriteOptional(writer, "contextTitle", item.ContextTitle);
        WriteOptional(writer, "summary", item.Summary);
        WriteOptional(writer, "genre", item.Genre);
        if (item.Duration is { } duration)
            writer.WriteString("duration", duration.ToString("c", CultureInfo.InvariantCulture));
        if (item.CreationDate is { } created)
            writer.WriteString("creationDate", created);
        WriteOptional(writer, "imageUrl", item.ImageUrl);
        WriteOptional(writer, "imageUrl2x", item.ImageUrl2x);
        WriteOptional(writer, "previewVideoUrl", item.PreviewVideoUrl);
        WriteOptional(writer, "playUrl", item.PlayUrl);
        WriteOptional(writer, "displayUrl", item.DisplayUrl);
        writer.WriteString("mediaOptions", item.MediaOptions.ToString());
        if (item.Attributes is { } attributes)
        {
            writer.WriteStartArray("attributes");
            foreach (var attribute in attributes)
            {
                writer.WriteStartObject();
                writer.WriteString("name", attribute.Name);
                writer.WriteStartArray("values");
                foreach (var value in attribute.Values)
                    writer.WriteStringValue(value);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        writer.WriteEndObject();
    }

    static void WriteSection(Utf8JsonWriter writer, TopShelfSection section)
    {
        writer.WriteStartObject();
        WriteOptional(writer, "title", section.Title);
        writer.WriteString("shape", section.Shape.ToString());
        writer.WriteStartArray("items");
        foreach (var item in section.Items)
        {
            writer.WriteStartObject();
            writer.WriteString("id", item.Id);
            WriteOptional(writer, "title", item.Title);
            WriteOptional(writer, "imageUrl", item.ImageUrl);
            WriteOptional(writer, "imageUrl2x", item.ImageUrl2x);
            WriteOptional(writer, "playUrl", item.PlayUrl);
            WriteOptional(writer, "displayUrl", item.DisplayUrl);
            if (item.PlaybackProgress is { } progress)
                writer.WriteNumber("playbackProgress", progress);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    static void WriteOptional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
            writer.WriteString(name, value);
    }

    // ── Reading ──────────────────────────────────────────────────────────

    static TopShelfDocument? ReadDocument(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return null;
        return new TopShelfDocument
        {
            Version = Int(root, "version") ?? 1,
            Kind = Enum<TopShelfContentKind>(root, "kind") ?? TopShelfContentKind.None,
            Carousel = Object(root, "carousel") is { } carousel ? ReadCarousel(carousel) : null,
            Sections = Array(root, "sections") is { } sections
                ? sections.EnumerateArray().Where(IsObject).Select(ReadSection).ToList()
                : null,
            UpdatedAt = Date(root, "updatedAt") ?? default,
        };
    }

    static TopShelfCarousel ReadCarousel(JsonElement element) => new()
    {
        Style = Enum<TopShelfCarouselStyle>(element, "style") ?? TopShelfCarouselStyle.Actions,
        Items = Array(element, "items") is { } items
            ? items.EnumerateArray().Where(IsObject).Select(ReadCarouselItem).ToList()
            : [],
    };

    static TopShelfCarouselItem ReadCarouselItem(JsonElement element) => new()
    {
        Id = String(element, "id") ?? string.Empty,
        Title = String(element, "title"),
        ContextTitle = String(element, "contextTitle"),
        Summary = String(element, "summary"),
        Genre = String(element, "genre"),
        Duration = TimeSpan.TryParse(String(element, "duration"), CultureInfo.InvariantCulture, out var duration) ? duration : null,
        CreationDate = Date(element, "creationDate"),
        ImageUrl = String(element, "imageUrl"),
        ImageUrl2x = String(element, "imageUrl2x"),
        PreviewVideoUrl = String(element, "previewVideoUrl"),
        PlayUrl = String(element, "playUrl"),
        DisplayUrl = String(element, "displayUrl"),
        MediaOptions = Enum<TopShelfMediaOptions>(element, "mediaOptions") ?? TopShelfMediaOptions.None,
        Attributes = Array(element, "attributes") is { } attributes
            ? attributes.EnumerateArray().Where(IsObject).Select(attribute => new TopShelfNamedAttribute(
                String(attribute, "name") ?? string.Empty,
                Array(attribute, "values") is { } values
                    ? values.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!).ToList()
                    : [])).ToList()
            : null,
    };

    static TopShelfSection ReadSection(JsonElement element) => new()
    {
        Title = String(element, "title"),
        Shape = Enum<TopShelfImageShape>(element, "shape") ?? TopShelfImageShape.Poster,
        Items = Array(element, "items") is { } items
            ? items.EnumerateArray().Where(IsObject).Select(item => new TopShelfItem
            {
                Id = String(item, "id") ?? string.Empty,
                Title = String(item, "title"),
                ImageUrl = String(item, "imageUrl"),
                ImageUrl2x = String(item, "imageUrl2x"),
                PlayUrl = String(item, "playUrl"),
                DisplayUrl = String(item, "displayUrl"),
                PlaybackProgress = item.TryGetProperty("playbackProgress", out var p) && p.TryGetDouble(out var progress) ? progress : null,
            }).ToList()
            : [],
    };

    static bool IsObject(JsonElement element) => element.ValueKind == JsonValueKind.Object;

    static JsonElement? Object(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    static JsonElement? Array(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value : null;

    static string? String(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static int? Int(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : null;

    static DateTimeOffset? Date(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var date) ? date : null;

    // Enum names (flags joined with ", ", as System.Text.Json's string enum converter writes them), or numbers.
    static TEnum? Enum<TEnum>(JsonElement element, string name) where TEnum : struct, System.Enum
    {
        if (!element.TryGetProperty(name, out var value))
            return null;
        if (value.ValueKind == JsonValueKind.String && System.Enum.TryParse<TEnum>(value.GetString(), ignoreCase: true, out var parsed))
            return parsed;
        return null;
    }
}
