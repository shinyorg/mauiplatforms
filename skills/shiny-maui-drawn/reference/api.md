# Platform.Maui.Drawn API (namespace `Microsoft.Maui.Platform.Drawn`)

## DrawnView : View, IGraphicsView

| Member | Kind |
|---|---|
| `OnDraw(ICanvas canvas, RectF bounds)` | protected abstract |
| `GetNaturalSize(double widthConstraint, double heightConstraint)` | protected virtual, returns `Size` |
| `OnPointerPressed/Moved/Released/Canceled/Entered/Exited/Wheel(DrawnPointerEventArgs)` | protected virtual |
| `OnKeyDown/OnKeyUp(DrawnKeyEventArgs)` | protected virtual (focused control only) |
| `OnTextInput(string text)` | protected virtual (with `AcceptsTextInput => true`) |
| `OnFocusChanged(bool focused)` | protected virtual |
| `OnSemanticAction(DrawnSemanticAction)` | protected virtual, return true when handled |
| `SemanticValue` (`string?`), `SemanticChecked` (`bool?`), `AcceptsTextInput` (`bool`) | protected virtual properties |
| `OnHostAttached()`, `OnHostDetached()` | protected virtual |
| `HandlesInput`, `IsFocusable`, `Cursor` (`DrawnCursor`), `SemanticRole` (`DrawnSemanticRole`) | protected properties, set in the constructor |
| `Host` (`IDrawnHost?`) | protected |
| `Invalidate()` | public: repaint |
| `RequestAnimationFrame(Action<TimeSpan>)` | protected: one callback on the next frame |

## DrawnRenderer : DrawnDecorator

For a view type you don't own (registered with `AddDrawnRenderer<TView>(() => new MyRenderer())`, `TView : IView`).

| Member | |
|---|---|
| `Content` (`IView?`), `SetContent(IView? content, bool isLogicalChild = true)` | MAUI views drawn inside (the backend draws them) |
| `Measure(double, double)` → `Size`, `Arrange(Rect)` | public virtual |
| `InvalidateMeasure()` | public |
| `HandlesInput`, `IsFocusable`, `Cursor`, `SemanticRole` | public properties |
| `AcceptsTextInput`, `TextInputCaretBounds` (`Rect?`) | public virtual |
| `OnPointer*`, `OnKeyDown/Up`, `OnTextInput`, `OnFocusChanged` | public virtual |
| `SemanticText`, `SemanticValue`, `SemanticChecked`, `OnSemanticAction` | public virtual |

## DrawnDecorator

For extra drawing around a content view (`AddDrawnDecorator<TView>(() => new MyDecorator())`, `TView : IContentView`).

| Member | |
|---|---|
| `VirtualView` (`IView`), `Host` (`IDrawnHost`), `IsAttached` | |
| `OnAttached()`, `OnDetached()` | protected virtual |
| `OnPropertyChanged(string propertyName)` | public virtual; default `Invalidate()`; runs after the backend's own mapping |
| `ReadsBackdrop` (bool), `DrawBackdrop(IDrawnBackdrop backdrop, RectF bounds)` | backdrop effects; `IDrawnBackdrop.IsSupported`, `Blur(RectF bounds, float cornerRadius, float sigma)` |
| `Draw(ICanvas, RectF)` | over the background, under the content |
| `DrawOverlay(ICanvas, RectF)` | over the content |
| `PaintOverflow` (double) | how far drawing spills outside the bounds |
| `Invalidate()` | |

## IDrawnHost

`Backend`, `Invalidate()`, `InvalidateMeasure()`, `RequestAnimationFrame(Action<TimeSpan>)`, `DisplayScale`,
`IsFocused`, `Focus()`, `Size`, `FullScreenWindow` (`IDrawnFullScreenWindow?`).

## Input types

- `DrawnPointerEventArgs`: `PointerId`, `Position` (control coordinates), `Device` (`DrawnPointerDevice`: Mouse,
  Touch, Pen), `Buttons` (`DrawnPointerButtons` flags: Primary, Secondary, Middle), `Modifiers`, `ClickCount`,
  `WheelDelta` (`Point`), `WheelPrecise` (trackpad), `Handled`.
- `DrawnKeyEventArgs`: `Key` (DOM-style names: `"ArrowUp"`, `"Home"`, `"Enter"`, `"a"`), `Code`, `Modifiers`
  (`DrawnKeyModifiers` flags: Shift, Control, Alt, Meta), `IsRepeat`, `Handled`, `Shift`, `Command` (Meta on Apple,
  Control elsewhere).
- `DrawnPreviewKeyEventArgs` (from `IDrawnPlatform.PreviewKey`): `Key`, `IsKeyUp`, `Window`, `IsTextInputFocused`,
  `Handled`.
- `DrawnCursor`: Default, Arrow, Hand, IBeam, Move, ResizeHorizontal, ResizeVertical, NotAllowed.

## Semantics

- `DrawnSemanticRole`: None, Text, Button, TextField, CheckBox, Switch, Slider, ProgressBar, Image, Header, Link, List,
  ListItem, Tab, RadioButton, Group, Grid, Cell, Stepper, ComboBox.
- `DrawnSemanticAction`: Activate, Increment, Decrement.
- The view's `SemanticProperties.Description` still comes from the backend's mapper.

## Registration and diagnostics

- `UseDrawnSkia()`, `UseDrawnImpeller()`, `UseDrawnGraphics()` (adapters), `UseDrawnNative()` (stock MAUI).
- `AddDrawnRenderer<TView>(Func<DrawnRenderer>)`, `AddDrawnDecorator<TView>(Func<DrawnDecorator>)`: in any order
  relative to the adapter; subclasses without their own registration use their base type's.
- `DrawnDiagnostics.Unhandled`: `EventHandler<(string Where, Exception Exception)>`.
- `DrawnPlatform.Current`, `DrawnPlatform.CurrentOrNull`, `DrawnPlatform.IsApple`.
