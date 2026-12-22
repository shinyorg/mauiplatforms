using Sample.Gallery.Backend;

namespace Sample.Gallery;

public static partial class GalleryRegistry
{
    static partial void AddBackend(List<GalleryEntry> entries)
    {
        entries.Add(new("backend-layouts", "Backend layouts", "FlexLayout wrapping inside a stack; BoxView gradients.", "tvOS backend", () => new BackendLayoutsPage()));
        entries.Add(new("backend-dynamic", "Backend growing content", "Rows added after layout inside a Border in a ScrollView.", "tvOS backend", () => new BackendDynamicPage()));
        entries.Add(new("backend-inputs", "Backend inputs", "CheckBox, RadioButton (plain and templated), Stepper and Editor.", "tvOS backend", () => new BackendInputsPage()));
        entries.Add(new("backend-pickers", "Backend pickers", "DatePicker and TimePicker sheets, ImageButton, IndicatorView.", "tvOS backend", () => new BackendPickersPage()));
        entries.Add(new("backend-groups", "Backend grouped list", "A grouped CollectionView grid with group headers and footers, Header and Footer.", "tvOS backend", () => new BackendGroupsPage()));
        entries.Add(new("backend-unsupported", "Backend: not on Apple TV", "WebView, ListView, TableView placeholders; SwipeView and RefreshView content.", "tvOS backend", () => new BackendUnsupportedPage()));
        entries.Add(new("backend-canvas", "Backend canvas", "Attributed text, shadows under rotation, EXIF orientation, Select as a touch.", "tvOS backend", () => new BackendCanvasPage()));
    }
}
