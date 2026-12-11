# Focus and the remote

Helpers for the tvOS focus engine and the Siri Remote, used by every other control in the package.

## TvFocus

Attached properties for any view that can take focus: a Button, or a view with a `TapGestureRecognizer`. Inside a
CollectionView they style the cell that takes focus.

| Property | What it does |
|----------|--------------|
| `TvFocus.Effect` | `Lift` (grow and deepen the shadow; the default), `Scale`, `Glow`, `LiftGlow`, or `None` (use your own `Focused` visual state). |
| `TvFocus.Scale` | How much a focused view grows (default `TvTheme.Current.FocusScale`, 1.06). |
| `TvFocus.GlowColor` | The glow colour (default `TvTheme.Current.Accent`). A Border shows the glow as a ring in this colour, because its shape mask clips shadows. |
| `TvFocus.IsPreferred` | Puts the focus on this view when it's first shown. |

```csharp
TvFocus.SetEffect(card, TvFocusEffect.Glow);
TvFocus.SetGlowColor(card, Colors.HotPink);
TvFocus.SetIsPreferred(playButton, true);
```

Helpers:
- `TvFocus.Focus(view)`, `TvFocus.FocusItem(collectionView, index)` and `TvFocus.ItemView(collectionView, index)`
  move the focus.
- `TvFocus.FocusedView` and `TvFocus.IsWithin(view)` tell you where it is.
- `TvFocus.Moved` is raised after every focus move in the app.

## FocusGuide

An invisible region that sends the focus to its `Target`. The focus engine only moves to a view it can see in the
direction pressed. Put a FocusGuide in a gap, such as beside a short row of buttons or between a sidebar and its
content, and a move into it lands on `Target`. Aim it at a CollectionView, a ShelfStack or the guide to land on the
item that was last focused there.

```csharp
row.Add(new FocusGuide { Target = playButton }, column: 2);
```

Keep a FocusGuide off focusable views, and keep interactive containers (layouts) from lying over it: the focus engine
treats a view on top as covering whatever is underneath, so buttons under a guide stop taking the focus and a guide
under a layout is never found. Add it last when it shares a Grid cell with text.

## RemoteCatcher

An invisible layer that, while `IsActive`, takes the focus and every remote press and swipe, and keeps the focus so
nothing behind it moves. Use it for modes like scrubbing, moving a row, or a game.

```csharp
catcher.IsActive = true;
catcher.TakeFocus();
catcher.Pressed += (_, e) => { e.Handled = true; if (e.Button == RemoteButton.Menu && e.IsDown) catcher.IsActive = false; };
catcher.Dragged += (_, drag) => Scrub(drag.X);   // X/Y are shares of the catcher's size; VelocityX/Y too
```

## TvRemote

`TvRemote.Pressed` receives the presses no focused view handled: Play/Pause on a focused button, and Menu at the
root. Set `Handled` to take one. Taking Menu at the root keeps the app from going to the Home screen, so give people
another way out.

```csharp
TvRemote.Pressed += (_, e) =>
{
    if (e.Button == RemoteButton.PlayPause && e.IsDown) { player.Toggle(); e.Handled = true; }
};
```
