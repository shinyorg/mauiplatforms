# Graphics and animation on tvOS

The tvOS backend (`Platform.Maui.TvOS`) draws `GraphicsView` with CoreGraphics and ticks MAUI animations from a
`CADisplayLink`. `UseTvOSMauiApp` registers all of it, so apps don't have to do anything.

Microsoft.Maui.Graphics ships no tvOS build: NuGet resolves its platform-neutral `net11.0` build, which has no
`PlatformCanvas`. Shiny.Maui.Controls is the same: tvOS gets its plain `net11.0` build. So the backend has its own
canvas, image type and text measuring, and Shiny's drawn controls render through them.

## What's registered

| Service or handler | Type | What it does |
|---|---|---|
| `IGraphicsView` handler | `GraphicsViewHandler` | A `TvOSGraphicsView` (UIView) that draws the drawable in `Draw(CGRect)` |
| `ITicker` | `TvOSTicker` | Drives `Animate`, `FadeTo`, `Animation.Commit`... from a `CADisplayLink` on the main run loop |
| `IStringSizeService` | `TvOSStringSizeService` | Measures text with the same UIFonts the canvas draws with |
| `IImageLoadingService` | `TvOSImageLoadingService` | Loads images as `TvOSImage` (UIImage-backed `IImage`) |

## Public types

- `TvOSCanvas`: an `ICanvas` on a `CGContext`. Call `Begin(context)` then `End()` around the drawing.
- `TvOSGraphicsView`: the UIView behind a GraphicsView. It has `Drawable`, `BackgroundPaint` and `Invalidate()`.
- `GraphicsViewHandler`: maps `Drawable`, `Background`, `FlowDirection` and the `Invalidate` command.
- `TvOSTicker`: the CADisplayLink ticker.
- `TvOSImage`: a UIImage-backed `IImage` (`FromStream`, `FromBytes`, `Resize`, `Downsize`, `Save`).
- `TvOSImageLoadingService`: `IImageLoadingService.FromStream` that returns a `TvOSImage`.
- `TvOSStringSizeService`: an `IStringSizeService`.

## GraphicsView

```csharp
public class Ring : IDrawable
{
    public float Progress { get; set; }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.StrokeSize = 20;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.StrokeColor = Colors.DeepSkyBlue;
        // From 12 o'clock, clockwise
        canvas.DrawArc(10, 10, dirtyRect.Width - 20, dirtyRect.Height - 20, 90, 90 - Progress * 360, true, false);

        canvas.FontColor = Colors.White;
        canvas.FontSize = 48;
        canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
        canvas.DrawString($"{Progress:P0}", 0, 0, dirtyRect.Width, dirtyRect.Height, HorizontalAlignment.Center, VerticalAlignment.Center);
    }
}

var ring = new Ring();
var view = new GraphicsView { Drawable = ring, WidthRequest = 300, HeightRequest = 300 };
new Animation(v => { ring.Progress = (float)v; view.Invalidate(); }).Commit(view, "ring", length: 2000);
```

- **Size.** A GraphicsView has no natural size: it measures as its `WidthRequest`/`HeightRequest` (or zero), and
  layout gives it the rest, as on iOS.
- **Background.** `Background`/`BackgroundColor` is painted by the canvas under the drawable, so gradients work.
- **Redraws.** `Invalidate()` can be called from any thread, any number of times. Calls between two screen refreshes
  collapse into one draw.
- **Scale.** It draws at the screen scale: 1 on a 1080p Apple TV, 2 on 4K.
- **Remote.** The Siri Remote has no pointer, so the touch and hover interactions (`StartInteraction`, `DragInteraction`,
  `StartHoverInteraction`...) never fire. A GraphicsView with a `TapGestureRecognizer` is focusable: it gets the
  standard lift effect, and Select raises the tap.

## Canvas support

| Feature | Support |
|---|---|
| Strokes | Colour, size, dash pattern and offset (in multiples of the stroke size), line cap, line join, miter limit |
| Fills | Colour; `SetFillPaint` with `SolidPaint`, `LinearGradientPaint`, `RadialGradientPaint`, `ImagePaint` (tiled) and `PatternPaint` (tiled) |
| Shapes | Line, rectangle, rounded rectangle (one radius, or per corner through the `PathF` extensions), ellipse, arc (`DrawArc`, `FillArc`) |
| Paths | `PathF` move, line, quad, cubic, arc, close; `FillPath` with `NonZero` or `EvenOdd`. The CGPath is cached on the PathF |
| Arcs | MAUI semantics: degrees, 0 at three o'clock, counterclockwise for growing angles, `clockwise` chooses the direction on screen; 360 or more is the full ellipse |
| Clipping | `ClipPath` (both winding modes), `ClipRectangle`, `SubtractFromClip` |
| Transforms | `Translate`, `Scale`, `Rotate` (with or without a centre), `ConcatenateTransform` |
| State | `SaveState`, `RestoreState`, `ResetState` |
| Compositing | `Alpha`, `Antialias`, every `BlendMode` (CoreGraphics has all of them) |
| Shadows | `SetShadow`: a positive offset casts down and right. As on MAUI's iOS canvas, the offset and blur scale with the canvas transform but don't rotate with it, so a shadow falls the same way on screen |
| Text | `DrawString` on a baseline (left, centre, right), `DrawString` in a rectangle (9 alignments, word wrap, clip or overflow, line spacing), `DrawText` with attributed runs (bold, italic, underline, strikethrough, colour, background, font, size, superscript, subscript, bulleted lists with the run's marker and a hanging indent) |
| Fonts | The default font ("Arial"), "System", "sans-serif" and no name all map to the system font (SF Pro) at the `IFont` weight and style. Other names go through `UIFont.FromName` |
| Images | `DrawImage` of a `TvOSImage`, of Microsoft.Maui.Graphics' byte-backed `PlatformImage`, or of any `IImage` that can `Save` itself. Each is decoded once, turned upright by its EXIF orientation |
| Input | Select on a focused GraphicsView (one with a TapGestureRecognizer) stands in for a touch at its centre: `StartInteraction` on press, `EndInteraction` on release, as well as the tap |
| Measuring | `GetStringSize` and `IStringSizeService` |

The canvas test sheet (`graphics-canvas` in SampleTv) was compared with the same drawable on MAUI's iOS
`PlatformCanvas`. Arcs, dashes, joins, winding, clips, gradients, shadows, blend modes and text alignment match. The
one difference is fonts: iOS ignores the `IFont` weight in that comparison, and tvOS draws it.

### Images

On tvOS, Microsoft.Maui.Graphics' `PlatformImage` is the platform-neutral one. Its only constructor takes the encoded
bytes (`new PlatformImage(bytes)`), and `Resize`/`Downsize` throw `PlatformNotSupportedException`. It draws fine. For
an image you need to resize, load it through `IImageLoadingService`, which gives a `TvOSImage`:

```csharp
var loader = services.GetRequiredService<IImageLoadingService>();
using var stream = await http.GetStreamAsync(url);
var thumbnail = loader.FromStream(stream).Downsize(200);
```

## Animations

`TvOSTicker` replaces MAUI's platform-neutral ticker, which runs on a `System.Threading.Timer` and fires on the thread
pool. The ticker is a `CADisplayLink` on the main run loop, in the common modes, so it keeps ticking while the focus
engine scrolls. Every animation callback runs on the main thread, once per display refresh (60 Hz in the simulator).

`SystemEnabled` is always true, as in MAUI's iOS ticker. Reduce Motion asks apps to tone down big motion, not to stop
animating. Apps that honour it check `UIAccessibility.IsReduceMotionEnabled` themselves, and Shiny's controls do.

```csharp
await box.FadeToAsync(0.2, 400);
await box.ScaleToAsync(1.2, 300, Easing.CubicInOut);
new Animation(v => card.TranslationX = v, 0, 200).Commit(card, "slide", length: 600, easing: Easing.SinInOut);
```

## Shiny's drawn controls

These are verified in SampleTv's `shiny-drawn` demo, with Shiny.Maui.Controls 3.1.1:

| Control | Renders | Notes |
|---|---|---|
| `AnimatedBackground` (Aurora, Starfield, Waves) | ✅ | Ticks from Shiny's dispatcher-timer clock; drawn through the canvas |
| `Gauge` | ✅ | Ranges, value arc, ticks, labels, needle, readout. Its default size is 220 × 220: set Width/HeightRequest for 10-foot use |
| `BorderBeam`, `ShineBorder` | ✅ | Around a focusable card: the card takes the tvOS focus lift inside the animated border |
| `Confetti` (`IConfettiService`) | ✅ | Use `FireFromAsync(element, ...)` in a modal page: `FireAsync` targets the window's root page |
| `SkeletonView` | ✅ | The shimmer is a gradient Border moved by a MAUI `Animation`, so it runs on the ticker |
| `ProgressLine` | ✅ | Docks itself to the page's top edge. Composed of Borders, so it doesn't use the canvas |

- **Confetti in modals.** `IConfettiService.FireAsync` finds "the current page" from `Application.Windows[0].Page`,
  which ignores the modal stack. In the SampleTv gallery (demos are pushed modally) that is the page underneath, so
  the demo fires from one of its own elements.
- **Taps and drags.** Controls driven by touch input inside a GraphicsView (`SignaturePad`, `ScratchCard`, the
  `ColorPicker` spectrum, `ImageEditor` gestures) draw, but can't be used with the Siri Remote.
## Platform limits

These follow from tvOS or from Microsoft.Maui.Graphics itself, not from this canvas:

- **`PlatformImage.Resize` / `Downsize`.** Microsoft.Maui.Graphics ships no tvOS build. Its platform-neutral
  `PlatformImage` throws `PlatformNotSupportedException` for these, and it's MAUI's own type. Load images through
  `IImageLoadingService` (above) to get a `TvOSImage`, which resizes.
- **Hover.** There's no pointer on Apple TV, so `StartHoverInteraction` and the other hover events have nothing to
  come from. Select stands in for touches; see Input above.
- **Right-to-left.** `FlowDirection` doesn't mirror a drawable, which is MAUI's behaviour on every platform.
- **`GetStringSize`** ignores the alignment arguments, as on iOS.

`backend-canvas` in SampleTv checks the text, shadows, orientation and Select interactions, driven with the remote by
`tools/tv-remote.sh backend-canvas "select;shot:after"`.
