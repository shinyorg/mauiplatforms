# Platform.Maui.Drawn (beta)

Write a .NET MAUI control once and run it on every drawn backend (Skia, Impeller and Microsoft.Maui.Graphics) and on
stock .NET MAUI. A control draws through Microsoft.Maui.Graphics' `ICanvas` and gets pointer, wheel, keyboard,
focus, cursor, screen reader and animation support from the layer. The backends themselves stay unchanged: each one
gets a small adapter package.

| Package | What it is |
|---|---|
| `Platform.Maui.Drawn` | The layer: `DrawnView`, `DrawnRenderer`, `DrawnDecorator`, input and semantics types, and `UseDrawnNative()` for stock .NET MAUI |
| `Platform.Maui.Drawn.Skia` | The adapter for `Platform.Maui.Skia`: `UseDrawnSkia()` |
| `Platform.Maui.Drawn.Impeller` | The adapter for `Platform.Maui.Impeller`: `UseDrawnImpeller()` |
| `Platform.Maui.Drawn.Graphics` | The adapter for `Platform.Maui.Graphics`: `UseDrawnGraphics()` |
| `Platform.Maui.Drawn.DevFlow` | [MAUI DevFlow](https://github.com/dotnet/maui-labs) for apps on any drawn backend: `AddMauiDevFlowAgent()`, in Debug builds |
| `Platform.Maui.Drawn.Essentials` | MAUI Essentials for every drawn backend's macOS (AppKit) and Windows (Win32) hosts: `UseDrawnEssentials()` after the host's `UseMauiApp...` |
| `Platform.Maui.Drawn.Linux.Essentials` | MAUI Essentials for every drawn backend's Linux host (GTK 4, freedesktop): `UseDrawnEssentials()` after the host's `UseMauiApp...` |

## Getting started

Reference the adapter for your backend, then add it after the backend's host:

```csharp
builder.UseMauiAppSkiaMacOS(_ => new App()).UseDrawnSkia();
// or .UseDrawnImpeller(), .UseDrawnGraphics(), or on stock .NET MAUI: builder.UseMauiApp<App>().UseDrawnNative();
```

## A control

```csharp
public class Knob : DrawnView
{
    public Knob()
    {
        IsFocusable = true;
        Cursor = DrawnCursor.Hand;
        SemanticRole = DrawnSemanticRole.Slider;
    }

    protected override void OnDraw(ICanvas canvas, RectF bounds) { /* Microsoft.Maui.Graphics drawing */ }
    protected override void OnPointerMoved(DrawnPointerEventArgs e) { /* e.Position is in the control's coordinates */ }
    protected override void OnKeyDown(DrawnKeyEventArgs e) { /* while the control has the focus */ }
    protected override bool OnSemanticAction(DrawnSemanticAction action) => false; /* screen reader increment / decrement */
}
```

For a view type you don't own, register a `DrawnRenderer` (`builder.AddDrawnRenderer<TView>(...)`): its layout,
drawing and input, optionally hosting MAUI views as content. For a content view the backend already draws but which
needs more drawing (a backdrop blur, an overlay), register a `DrawnDecorator` (`builder.AddDrawnDecorator<TView>(...)`).

The layer uses no reflection and is trim and AOT friendly.

Documentation: https://shinylib.net/mauiplatforms/drawn/
