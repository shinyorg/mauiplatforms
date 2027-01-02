---
name: shiny-maui-drawn
description: Write a .NET MAUI control once for every drawn backend (Skia, Impeller, Maui.Graphics) and stock MAUI with the Platform.Maui.Drawn layer - DrawnView (Maui.Graphics ICanvas drawing, pointer, wheel, keys, text input, focus, cursor, screen reader semantics, animation frames), DrawnRenderer for someone else's view type with no handler, DrawnDecorator for extra drawing and backdrop blur around a content view, registration with UseDrawnSkia/UseDrawnImpeller/UseDrawnGraphics/UseDrawnNative, AddDrawnRenderer and AddDrawnDecorator, IDrawnPlatform hooks, and the zero-reflection rules
auto_invoke: true
triggers:
  - drawn control
  - drawn layer
  - write once drawn control
  - custom control skia impeller
  - Platform.Maui.Drawn
  - Platform.Maui.Drawn.Skia
  - Platform.Maui.Drawn.Impeller
  - Platform.Maui.Drawn.Graphics
  - DrawnView
  - DrawnRenderer
  - DrawnDecorator
  - DrawnPointerEventArgs
  - DrawnKeyEventArgs
  - DrawnCursor
  - DrawnSemanticRole
  - DrawnSemanticAction
  - DrawnPlatform
  - IDrawnPlatform
  - IDrawnBackdrop
  - DrawnDiagnostics
  - UseDrawnSkia
  - UseDrawnImpeller
  - UseDrawnGraphics
  - UseDrawnNative
  - AddDrawnRenderer
  - AddDrawnDecorator
  - RequestAnimationFrame
  - "#if DRAWN"
---

# Shiny MAUI Drawn layer (Platform.Maui.Drawn)

You are an expert in `Platform.Maui.Drawn`, the layer for controls written **once** for every drawn backend (Skia,
Impeller, Maui.Graphics) and, for `DrawnView`, stock .NET MAUI too. All drawing goes through Microsoft.Maui.Graphics'
`ICanvas`, which every backend implements. The backends themselves don't depend on it: each has a small adapter.

## When to Use This Skill

- A custom control must draw and take input on the drawn backends (and ideally stock MAUI)
- A third-party view type has no handler on the drawn backends (a native-only control library)
- A content view needs extra drawing (backdrop blur, overlay) on the drawn backends
- Code needs the active drawn backend (`DrawnPlatform`) or its hooks (preview keys, field frames)

## Library Overview

**GitHub**: https://github.com/shinyorg/mauiplatforms (docs/drawn/readme.md)

| Package | TFM | Registration (namespace) |
|---|---|---|
| `Platform.Maui.Drawn` | `net11.0` | contract: `DrawnView`, `DrawnRenderer`, `DrawnDecorator`, input/semantics types, `UseDrawnNative()`, `AddDrawnRenderer<TView>()`, `AddDrawnDecorator<TView>()` (`Microsoft.Maui.Platform.Drawn`) |
| `Platform.Maui.Drawn.Skia` | `net11.0` | `UseDrawnSkia()` (`Microsoft.Maui.Platform.Drawn.Skia`) |
| `Platform.Maui.Drawn.Impeller` | `net11.0` | `UseDrawnImpeller()` (`Microsoft.Maui.Platform.Drawn.Impeller`) |
| `Platform.Maui.Drawn.Graphics` | `net11.0` | `UseDrawnGraphics()` (`Microsoft.Maui.Platform.Drawn.Graphics`) |
| `Platform.Maui.Drawn.Essentials` | `net11.0-macos`, `net11.0-windows` | MAUI Essentials for every drawn backend's macOS and Windows hosts: `UseDrawnEssentials()` (`Microsoft.Maui.Essentials.Drawn`) |
| `Platform.Maui.Drawn.Linux.Essentials` | `net11.0` | MAUI Essentials for every drawn backend's Linux host: `UseDrawnEssentials()` (`Microsoft.Maui.Essentials.Drawn`) |

**Release status:** own family (`drawn-vX.Y.Z` tags, first release 0.1.0-beta.1). Each adapter
depends on its backend's newest released version.

## Setup

```csharp
// After the host registration of the backend the head uses:
builder
    .UseMauiAppSkiaMacOS(_ => new App())
    .UseDrawnSkia();        // Impeller heads: .UseDrawnImpeller(); Maui.Graphics heads: .UseDrawnGraphics()

// Stock .NET MAUI (Android/iOS/Mac Catalyst/Windows with native handlers): DrawnView only
builder.UseMauiApp<App>().UseDrawnNative();
```

Put the control in a `net11.0` library that references only `Platform.Maui.Drawn` (and MAUI); each head references
its adapter.

## Three kinds of drawn code

| You have | Use | Register |
|---|---|---|
| A new control | Subclass `DrawnView`; override `OnDraw(ICanvas, RectF)` and the input you need | The adapter is enough |
| Someone else's view type with no handler on the drawn backends | A `DrawnRenderer`: measure, arrange, draw, input, focus, semantics, optionally MAUI views as content (`SetContent`) | `builder.AddDrawnRenderer<TView>(() => new MyRenderer())` |
| Someone else's content view the backend draws, needing extra drawing | A `DrawnDecorator`: `DrawBackdrop`, `Draw` (over the background, under the content), `DrawOverlay` | `builder.AddDrawnDecorator<TView>(() => new MyDecorator())` (`TView : IContentView`) |

### DrawnView

```csharp
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn;

public class DrawnKnob : DrawnView
{
    public static readonly BindableProperty ValueProperty = BindableProperty.Create(
        nameof(Value), typeof(double), typeof(DrawnKnob), 50.0,
        coerceValue: static (_, value) => Math.Clamp((double)value, 0, 100),
        propertyChanged: static (bindable, _, _) => ((DrawnKnob)bindable).Invalidate());

    public DrawnKnob()
    {
        IsFocusable = true;
        Cursor = DrawnCursor.Hand;
        SemanticRole = DrawnSemanticRole.Slider;
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    protected override Size GetNaturalSize(double widthConstraint, double heightConstraint) => new(120, 120);

    protected override void OnDraw(ICanvas canvas, RectF bounds)
    {
        canvas.StrokeColor = Colors.Gray;
        canvas.StrokeSize = 10;
        canvas.DrawEllipse(bounds.X + 14, bounds.Y + 14, bounds.Width - 28, bounds.Height - 28);
        // ...
    }

    protected override void OnPointerPressed(DrawnPointerEventArgs e)
    {
        // e.Position is in the control's coordinates
        e.Handled = true;
    }

    protected override void OnPointerWheel(DrawnPointerEventArgs e)
    {
        var delta = e.WheelDelta.Y;
        Value += e.WheelPrecise ? delta / 4 : Math.Sign(delta) * 2;
        e.Handled = true;
    }

    protected override void OnKeyDown(DrawnKeyEventArgs e)
    {
        var step = e.Shift ? 10 : 1;
        if (e.Key is "ArrowUp" or "ArrowRight")
        {
            Value += step;
            e.Handled = true;
        }
        else if (e.Key is "ArrowDown" or "ArrowLeft")
        {
            Value -= step;
            e.Handled = true;
        }
    }

    protected override string? SemanticValue => $"{Value:F0}";

    protected override bool OnSemanticAction(DrawnSemanticAction action)
    {
        if (action == DrawnSemanticAction.Increment) { Value += 5; return true; }
        if (action == DrawnSemanticAction.Decrement) { Value -= 5; return true; }
        return false;
    }
}
```

Full example (drag, wheel, keys, Home/End, focus glow animated with `RequestAnimationFrame`, semantics):
`samples/SampleGallery/Pages/Gallery/DrawnControlPage.cs`. API surface: `reference/api.md`.

## What a control gets

- **Every drawn backend:** drawing, measure/arrange, pointer press/move/release/cancel/enter/exit/wheel (device,
  buttons, modifiers, click count), keys, text input, focus, cursor, semantic role/value/checked/actions, animation
  frames, pixel density. The backend's own view mapper still applies background, opacity, transforms, clip, shadow,
  visibility, gesture recognizers and the semantic description.
- **Stock MAUI (`UseDrawnNative()`, `DrawnView` only):** hosted in the platform's GraphicsView: drawing, press, drag,
  release and hover, animation frames from a dispatcher timer. **No keyboard, focus or semantics.** Renderers and
  decorators aren't used there (those views keep their native handlers).

## Code Generation Rules

1. **Zero reflection.** No `Activator`, no `typeof(T).GetProperty`, no assembly scanning. Register with the factory
   overloads (`AddDrawnRenderer<TView>(() => new X())`); lookups are type tests.
2. A view gets the **last** registration whose type matches: register a base type before its subclasses.
3. Draw only through `ICanvas` (`Microsoft.Maui.Graphics`); no SkiaSharp/Impeller/backend types in the control, so it
   runs on all three. Need a blur under the control? Set `ReadsBackdrop` and use `IDrawnBackdrop.Blur(bounds,
   cornerRadius, sigma)` in `DrawBackdrop` (check `backdrop.IsSupported`; Maui.Graphics draws nothing extra).
4. Call `Invalidate()` after state that changes pixels; `InvalidateMeasure()` (renderer) or MAUI's
   `InvalidateMeasure` after size changes. Animate with `RequestAnimationFrame(Action<TimeSpan>)`, re-requesting each
   frame until done; never a timer loop.
5. Set `e.Handled = true` on pointer, wheel and key events the control consumes, so ScrollViews and the window don't
   also act on them.
6. Give interactive controls `IsFocusable = true`, a `SemanticRole`, `SemanticValue`/`SemanticChecked` and
   `OnSemanticAction` support, so screen readers work on every backend.
7. Exceptions in drawing, measuring or input are reported to `DrawnDiagnostics.Unhandled` and don't fail the frame;
   subscribe in Debug to surface them.
8. Wrap gallery/sample code that only exists on drawn heads in `#if DRAWN`; use `DrawnPlatform.CurrentOrNull` in shared
   code to test at run time.

## Backend-wide hooks: `IDrawnPlatform`

`DrawnPlatform.Current` (throws before an adapter is set up) / `DrawnPlatform.CurrentOrNull`:
- `Backend`: `"Skia"`, `"Impeller"`, `"Maui.Graphics"` or `"Native"`; `IsApple`
- `PreviewKey`: every window's keys before the focused control sees them (`DrawnPreviewKeyEventArgs`)
- `SetFieldFrame(target, visible)`: show/hide the backend's frame around an Entry or Editor
- `SetScrollMouseDrag(target, allow)`: let a mouse drag a ScrollView
- `Media`: the host's players and cameras (used by Shiny's Camera/MediaElement drawn packages)

## Reference Files

- `reference/api.md` - DrawnView, DrawnRenderer, DrawnDecorator members and the input/semantics types
