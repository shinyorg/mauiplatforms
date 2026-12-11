using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using UIKit;
using ShinySlider = Shiny.Maui.Controls.Slider;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvAdaptedAreas
{
    static partial void AdaptInputs(IView view)
    {
        switch (view)
        {
            // Left / Right (Up / Down when vertical) step a focused slider; its thumb grows while it has the focus
            case ShinySlider slider:
                TvSliders.Attach(slider);
                break;

            // the same for a range, with Select switching which thumb moves
            case RangeSlider range:
                TvSliders.Attach(range);
                break;

            // Select opens the system digit entry (TVDigitEntryViewController); its cells light up under the focus
            case SecurityPin pin:
                TvSecurityPins.Attach(pin);
                break;

            // the suggestions stay up after the TV keyboard closes: Down reaches them, Select picks, Menu closes
            case AutoCompleteEntry autoComplete:
                TvAutoComplete.Attach(autoComplete);
                break;

            // a chip's remove button is a focus stop: the chip turns white under the focus, Select removes it
            case TagEntry tags:
                TvTextInputs.Attach(tags);
                break;

            // the rules and meter at 10-foot sizes
            case PasswordStrength password:
                TvTextInputs.Attach(password);
                break;

            // a field's tools (a password's Show, a clear button, a stepper) are focus stops that turn white
            case TextEntryTool tool:
                TvTextInputs.Attach(tool);
                break;
        }
    }
}

/// <summary>
/// Shiny's Slider and RangeSlider on the Siri Remote. Both are a track with a pan and a tap, which the remote has no
/// way to aim. While the slider has the focus, Left and Right (Up and Down for a vertical slider) move the value one
/// step (Shiny's <c>Step</c>, the next mark when it snaps to marks, else a twentieth of the range), going through
/// Shiny's own tap path so its events and commands fire. A RangeSlider moves one thumb at a time; Select switches to
/// the other one. The thumb that moves grows and glows, and the sizes default to 10-foot ones.
/// </summary>
static class TvSliders
{
    const double FocusedThumbScale = 1.5;

    static readonly ConditionalWeakTable<VisualElement, object> Attached = new();

    // ── Slider ──────────────────────────────────────────────────────────

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "thumb")]
    static extern ref Border SliderThumb(ShinySlider slider);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "rootLayout")]
    static extern ref AbsoluteLayout SliderTrack(ShinySlider slider);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "TapAtPercent")]
    static extern void TapAtPercent(ShinySlider slider, double percent);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_AllMarks")]
    static extern IEnumerable<SliderMark> AllMarks(ShinySlider slider);

    public static void Attach(ShinySlider slider)
    {
        if (Attached.TryGetValue(slider, out _))
            return;
        Attached.Add(slider, new object());

        Default(slider, ShinySlider.ThumbSizeProperty, 34d);
        Default(slider, ShinySlider.TrackHeightProperty, 8d);
        Default(slider, ShinySlider.TooltipFontSizeProperty, 24d);

        // the thumb shows the focus, not the whole track lifting
        TvFocus.SetEffect(SliderTrack(slider), TvFocusEffect.None);
        var thumb = SliderThumb(slider);
        Watch(slider, focused => Highlight(thumb, focused));

        int Direction(RemoteButton button) => (button, slider.Orientation == SliderOrientation.Vertical) switch
        {
            (RemoteButton.Right, false) or (RemoteButton.Up, true) => 1,
            (RemoteButton.Left, false) or (RemoteButton.Down, true) => -1,
            _ => 0,
        };
        TvRemotePresses.Take(slider, button => Direction(button) != 0 && slider.IsEnabled && slider.Maximum > slider.Minimum, button =>
        {
            var target = NextValue(slider, Direction(button));
            TapAtPercent(slider, (target - slider.Minimum) / (slider.Maximum - slider.Minimum));
        });
    }

    static double NextValue(ShinySlider slider, int direction)
    {
        var value = slider.Value;
        var marks = AllMarks(slider).Where(m => m.IsVisible).Select(m => m.Value).ToList();
        if (slider.SnapToMarks && marks.Count > 0)
        {
            var next = direction > 0
                ? marks.Where(m => m > value + 1e-9).DefaultIfEmpty(slider.Maximum).Min()
                : marks.Where(m => m < value - 1e-9).DefaultIfEmpty(slider.Minimum).Max();
            return Math.Clamp(next, slider.Minimum, slider.Maximum);
        }
        return Math.Clamp(value + direction * StepOf(slider.Step, slider.Minimum, slider.Maximum), slider.Minimum, slider.Maximum);
    }

    // ── RangeSlider ─────────────────────────────────────────────────────

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "lowerThumb")]
    static extern ref Border LowerThumb(RangeSlider range);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "upperThumb")]
    static extern ref Border UpperThumb(RangeSlider range);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "trackLayout")]
    static extern ref AbsoluteLayout RangeTrack(RangeSlider range);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "TapAtPercent")]
    static extern void TapAtPercent(RangeSlider range, double percent, bool isUpper);

    public static void Attach(RangeSlider range)
    {
        if (Attached.TryGetValue(range, out _))
            return;
        Attached.Add(range, new object());

        Default(range, RangeSlider.ThumbSizeProperty, 34d);
        Default(range, RangeSlider.TrackHeightProperty, 8d);
        Default(range, RangeSlider.TooltipFontSizeProperty, 24d);

        TvFocus.SetEffect(RangeTrack(range), TvFocusEffect.None);
        var lower = LowerThumb(range);
        var upper = UpperThumb(range);
        var upperActive = false;
        var focused = false;
        void Show()
        {
            Highlight(lower, focused && !upperActive);
            Highlight(upper, focused && upperActive);
        }
        Watch(range, isFocused =>
        {
            focused = isFocused;
            Show();
        });

        var takes = new[] { RemoteButton.Left, RemoteButton.Right, RemoteButton.Select };
        TvRemotePresses.Take(RangeTrack(range), button => takes.Contains(button) && range.IsEnabled && range.Maximum > range.Minimum, button =>
        {
            if (button == RemoteButton.Select)
            {
                upperActive = !upperActive;
                Show();
                return;
            }
            var direction = button == RemoteButton.Right ? 1 : -1;
            var current = upperActive ? range.UpperValue : range.LowerValue;
            var target = Math.Clamp(current + direction * StepOf(range.Step, range.Minimum, range.Maximum), range.Minimum, range.Maximum);
            TapAtPercent(range, (target - range.Minimum) / (range.Maximum - range.Minimum), upperActive);
        });
    }

    // ── shared ──────────────────────────────────────────────────────────

    static double StepOf(double step, double minimum, double maximum) => step > 0 ? step : (maximum - minimum) / 20;

    static void Default(BindableObject view, BindableProperty property, object value)
    {
        if (!view.IsSet(property))
            view.SetValue(property, value);
    }

    static readonly ConditionalWeakTable<VisualElement, FocusWatcher> Watchers = new();

    static void Watch(VisualElement view, Action<bool> changed) => Watchers.AddOrUpdate(view, new FocusWatcher(view, changed));

    static readonly Shadow Glow = new() { Brush = new SolidColorBrush(Colors.White), Radius = 18, Opacity = 0.7f, Offset = new Point(0, 0) };
    static readonly ConditionalWeakTable<Border, Shadow?> RestingShadows = new();

    static void Highlight(Border thumb, bool on)
    {
        if (!RestingShadows.TryGetValue(thumb, out _))
            RestingShadows.Add(thumb, thumb.Shadow);
        RestingShadows.TryGetValue(thumb, out var resting);
        thumb.Shadow = on ? Glow : resting!;
        var scale = on ? FocusedThumbScale : 1;
        if (UIAccessibility.IsReduceMotionEnabled)
            thumb.Scale = scale;
        else
            _ = thumb.ScaleToAsync(scale, 150, Easing.CubicOut);
    }
}

/// <summary>Defaults and focus looks shared by the input adapters.</summary>
static class TvInputLooks
{
    public static void Default(BindableObject view, BindableProperty property, object value)
    {
        if (!view.IsSet(property))
            view.SetValue(property, value);
    }

    /// <summary>
    /// A "TvFocus" visual state group on <paramref name="part"/> whose Focused state applies <paramref name="setters"/>;
    /// leaving it brings back whatever value (theme or app) the part had.
    /// </summary>
    public static void AddFocusedState(VisualElement part, params Setter[] setters)
    {
        var focused = new VisualState { Name = "Focused" };
        foreach (var setter in setters)
            focused.Setters.Add(setter);
        var group = new VisualStateGroup { Name = "TvFocus" };
        group.States.Add(new VisualState { Name = "Unfocused" });
        group.States.Add(focused);
        VisualStateManager.GetVisualStateGroups(part).Add(group);
    }

    public static void GoTo(IEnumerable<VisualElement> parts, bool focused)
    {
        foreach (var part in parts)
            VisualStateManager.GoToState(part, focused ? "Focused" : "Unfocused");
    }

    static readonly ConditionalWeakTable<VisualElement, FocusWatcher> Watchers = new();

    public static void Watch(VisualElement view, Action<bool> changed) => Watchers.AddOrUpdate(view, new FocusWatcher(view, changed));

    public static void Scale(VisualElement view, double scale)
    {
        if (UIAccessibility.IsReduceMotionEnabled)
            view.Scale = scale;
        else
            _ = view.ScaleToAsync(scale, 150, Easing.CubicOut);
    }
}

/// <summary>
/// Shiny's SecurityPin on Apple TV. Shiny types into a hidden 1x1 Entry behind the cells, which the focus engine can't
/// reach and which would open a full keyboard for four digits. On TV the cells are the focus stop and Select opens the
/// system digit entry screen (<see cref="ITvDigitEntry"/>, TVUIKit's TVDigitEntryViewController), with the digits
/// hidden when the pin hides them. The digits go into Shiny's hidden field, so Value, the cells and Completed update
/// as if they had been typed. Menu leaves the digit entry without a change.
/// </summary>
static class TvSecurityPins
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "cellsLayout")]
    static extern ref HorizontalStackLayout Cells(SecurityPin pin);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "hiddenEntry")]
    static extern ref Entry HiddenEntry(SecurityPin pin);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "cellBorders")]
    static extern ref List<Border> CellBorders(SecurityPin pin);

    static readonly ConditionalWeakTable<SecurityPin, object> Attached = new();

    public static void Attach(SecurityPin pin)
    {
        if (Attached.TryGetValue(pin, out _))
            return;
        Attached.Add(pin, new object());

        TvInputLooks.Default(pin, SecurityPin.CellSizeProperty, 76d);
        TvInputLooks.Default(pin, SecurityPin.CellSpacingProperty, 16d);
        TvInputLooks.Default(pin, SecurityPin.FontSizeProperty, 36d);

        // the hidden field is never a focus target (it would occlude the cells and open a full keyboard)
        var hidden = HiddenEntry(pin);
        hidden.InputTransparent = true;

        var cells = Cells(pin);
        cells.GestureRecognizers.Clear();
        cells.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(async () => await Request(pin)) });
        SemanticProperties.SetDescription(cells, "PIN");

        // the cells grow a little and their outlines turn white while the pin has the focus
        TvFocus.SetEffect(cells, TvFocusEffect.Scale);
        TvFocus.SetScale(cells, 1.08);
        var tv = TvTheme.Current;
        var styled = new HashSet<Border>();
        void StyleCells()
        {
            foreach (var border in CellBorders(pin).Where(styled.Add))
            {
                TvInputLooks.AddFocusedState(border,
                    new Setter { Property = Border.StrokeProperty, Value = new SolidColorBrush(tv.Focused) },
                    new Setter { Property = Border.StrokeThicknessProperty, Value = 3d });
            }
        }
        StyleCells();
        cells.ChildAdded += (_, _) => StyleCells();
        TvInputLooks.Watch(pin, focused =>
        {
            StyleCells();
            TvInputLooks.GoTo(CellBorders(pin), focused);
        });
    }

    static async Task Request(SecurityPin pin)
    {
        if (!pin.IsEnabled)
            return;
        var entry = IPlatformApplication.Current?.Services.GetService(typeof(ITvDigitEntry)) as ITvDigitEntry ?? TvDigitEntry.Default;
        var title = SemanticProperties.GetDescription(pin) is { Length: > 0 } description ? description : "Enter PIN";
        var digits = await entry.RequestAsync(title, null, Math.Max(1, pin.Length), !string.IsNullOrEmpty(pin.HideCharacter));
        if (digits == null)
            return;

        // through Shiny's own hidden field: Value, the cells and Completed follow as if typed
        HiddenEntry(pin).Text = digits;
    }
}

/// <summary>
/// Shiny's AutoCompleteEntry (and AddressEntry, which is one inside) on Apple TV. On a phone the suggestions float
/// under the field while it is typed into and close when it loses the keyboard. On TV the keyboard is a full-screen
/// system screen, so they would close before anyone saw them: here they come back when the keyboard closes (Done or
/// Menu) with text to match, and results that arrive afterwards (an AddressEntry search) open them too. Down moves
/// into the list, each suggestion turns white under the focus, Select picks it (Shiny's own tap: Text, SelectedItem and
/// ItemSelected) and puts the focus back on the field. Menu closes the list and returns to the field, and moving the
/// focus anywhere else closes it. The list is taller by default (420 instead of 200), so a TV row fits several.
/// </summary>
static class TvAutoComplete
{
    // Shiny's field is its only Entry (an internal BorderlessEntry)
    static Entry Field(AutoCompleteEntry control) => AdaptedTree.Descendants(control).OfType<Entry>().First();

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "suggestionStack")]
    static extern ref VerticalStackLayout Suggestions(AutoCompleteEntry control);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "dropDownBorder")]
    static extern ref Border DropDown(AutoCompleteEntry control);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "currentFilteredItems")]
    static extern ref System.Collections.IList? Filtered(AutoCompleteEntry control);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ShowDropDown")]
    static extern void ShowDropDown(AutoCompleteEntry control);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "HideDropDown")]
    static extern void HideDropDown(AutoCompleteEntry control);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_IsDropDownOpen")]
    static extern bool IsOpen(AutoCompleteEntry control);

    // while the list is being put back after the keyboard closed, the focus engine is still settling (the keyboard
    // hands the focus back, the field can land elsewhere): those moves must not close it
    sealed class State
    {
        public DateTime SettlingUntil;

        // Menu closed the list: it stays closed until the field is typed into again
        public bool Dismissed;
    }

    static readonly ConditionalWeakTable<AutoCompleteEntry, State> States = new();

    public static void Attach(AutoCompleteEntry control)
    {
        if (States.TryGetValue(control, out _))
            return;
        var state = new State();
        States.Add(control, state);

        TvInputLooks.Default(control, AutoCompleteEntry.MaxDropDownHeightProperty, 420d);

        // AddressEntry sets its own phone height (250) on the AutoCompleteEntry inside it
        if (control.Parent is AddressEntry owner && !owner.IsSet(AddressEntry.MaxDropDownHeightProperty))
            control.MaxDropDownHeight = 420;

        var field = Field(control);
        var stack = Suggestions(control);
        var dropDown = DropDown(control);

        // the TV keyboard's return key commits the text (Menu throws it away): a search key, where tvOS doesn't make it
        // "next" for a following field
        if (field.ReturnType == ReturnType.Default)
            field.ReturnType = ReturnType.Search;

        field.Focused += (_, _) => state.Dismissed = false;

        // Shiny hides the list 200 ms after the field loses the keyboard; bring it back once that has run, unless the
        // keyboard has moved on to another field ("next")
        field.Unfocused += (_, _) => control.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(350), () =>
        {
            if (TvFocus.FocusedView == null || TvFocus.IsWithin(control))
                Offer(control, state);
        });

        // results that arrive after the keyboard closed (a SearchCommand, an AddressEntry lookup)
        control.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AutoCompleteEntry.ItemsSource) && !field.IsFocused && TvFocus.IsWithin(control))
                control.Dispatcher.Dispatch(() => Offer(control, state));
        };

        // a pick puts the focus back on the field (the row it was on is gone)
        control.ItemSelected += (_, _) => control.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(100), () => TvFocus.Focus(field));

        // each suggestion turns white with dark text under the focus
        stack.ChildAdded += (_, e) => Style(e.Element);
        foreach (var child in stack.Children.OfType<Element>())
            Style(child);

        // The list floats in the page's overlay layer, a separate branch of the view tree, and the focus engine doesn't
        // move between it and the field on its own: Down from the field goes to the first suggestion, Up from the first
        // suggestion back to the field
        VisualElement? FirstRow() => stack.Children.OfType<VisualElement>().FirstOrDefault();
        TvRemotePresses.Take(control, button => button == RemoteButton.Down && IsOpen(control) && !field.IsFocused && FirstRow() != null, _ =>
        {
            if (FirstRow() is { } first)
                TvFocus.Focus(first);
        });

        // Menu inside the list closes it and goes back to the field
        TvRemotePresses.Take(stack, button => IsOpen(control) && (button == RemoteButton.Menu || (button == RemoteButton.Up && FirstRow() is { } first && TvFocus.IsWithin(first))), button =>
        {
            if (button == RemoteButton.Menu)
            {
                state.Dismissed = true;
                HideDropDown(control);
            }
            TvFocus.Focus(field);
        });

        // the list closes when the focus goes anywhere but the field or the list
        var weak = new WeakReference<AutoCompleteEntry>(control);
        var weakField = new WeakReference<Entry>(field);
        var weakDropDown = new WeakReference<Border>(dropDown);
        void OnMoved()
        {
            if (!weak.TryGetTarget(out var target) || !weakField.TryGetTarget(out var input) || !weakDropDown.TryGetTarget(out var list))
            {
                TvFocus.Moved -= OnMoved;
                return;
            }
            var leftIt = IsOpen(target) && !input.IsFocused && !TvFocus.IsWithin(target) && !TvFocus.IsWithin(list);
            if (leftIt && DateTime.UtcNow > state.SettlingUntil)
                HideDropDown(target);

            // back on the field with unpicked text (after the keyboard moved on to the next field and came back, say)
            else if (!IsOpen(target) && !input.IsFocused && !state.Dismissed && target.SelectedItem == null && TvFocus.IsWithin(target))
                Offer(target, state);
        }
        TvFocus.Moved += OnMoved;
    }

    static void Offer(AutoCompleteEntry control, State state)
    {
        var text = control.Text ?? string.Empty;
        var field = Field(control);
        if (field.IsFocused || IsOpen(control) || text.Length < Math.Max(1, control.Threshold) || Filtered(control) is not { Count: > 0 })
            return;

        state.SettlingUntil = DateTime.UtcNow.AddMilliseconds(600);
        ShowDropDown(control);

        // the keyboard closing (or the list joining the page's overlay) can leave the focus elsewhere: put it back
        // on the field, with the list under it
        control.Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(300), () =>
        {
            if (IsOpen(control) && !TvFocus.IsWithin(control))
                TvFocus.Focus(field);
        });
    }

    static void Style(Element element)
    {
        if (element is not View row || row.IsSet(TvFocus.EffectProperty))
            return;
        var tv = TvTheme.Current;
        TvFocus.SetEffect(row, TvFocusEffect.None);
        var labels = new List<VisualElement>();
        foreach (var label in new[] { row }.Concat(AdaptedTree.Descendants(row)).OfType<Label>())
        {
            // phone-size rows (AddressEntry's are 13 pt) read at 10 feet
            if (label.FontSize < 22)
            {
                label.FontSize = 26;
                label.Padding = new Thickness(16, 10);
            }
            TvInputLooks.AddFocusedState(label, new Setter { Property = Label.TextColorProperty, Value = tv.OnFocused });
            labels.Add(label);
        }

        // the row's own view paints the platter (a label's background isn't a visual-state property on this backend)
        var platter = TvTheme.ToUI(tv.Focused);
        TvInputLooks.Watch(row, focused =>
        {
            TvInputLooks.GoTo(labels, focused);
            if (row.Handler?.PlatformView is UIView native)
            {
                native.BackgroundColor = focused ? platter : UIColor.Clear;
                native.Layer.CornerRadius = 10;
                native.ClipsToBounds = true;
            }
        });
    }
}

/// <summary>
/// Shiny's text fields on Apple TV. The fields themselves are native: the focus engine lands on them and Select opens
/// the TV keyboard (the backend raises Focused / Unfocused as it opens and closes, so Shiny's floating labels, focus
/// borders and TagEntry's commit-on-unfocus work). What needs the TV: a TextEntry's tools (a password's Show, a clear
/// button, a stepper) and a TagEntry chip's remove button are small tap targets, so each is a focus stop that turns
/// white (the chip grows), and PasswordStrength's rules and meter are made readable from the sofa.
/// </summary>
static class TvTextInputs
{
    static readonly ConditionalWeakTable<Element, object> Attached = new();

    static bool First(Element element)
    {
        if (Attached.TryGetValue(element, out _))
            return false;
        Attached.Add(element, new object());
        return true;
    }

    public static void Attach(PasswordStrength password)
    {
        if (!First(password))
            return;
        TvInputLooks.Default(password, PasswordStrength.RuleFontSizeProperty, 22d);
        TvInputLooks.Default(password, PasswordStrength.MeterHeightProperty, 8d);
    }

    public static void Attach(TextEntryTool tool)
    {
        if (!First(tool))
            return;
        var tv = TvTheme.Current;
        // centred in the row rather than filling it: a tool as tall as the field's border reaches past the text
        // field inside it, and the focus engine then picks the tool for Up / Down instead of the field
        tool.VerticalOptions = LayoutOptions.Center;
        TvFocus.SetEffect(tool, TvFocusEffect.Scale);
        TvFocus.SetScale(tool, 1.08);
        TvInputLooks.AddFocusedState(tool, new Setter { Property = VisualElement.BackgroundColorProperty, Value = tv.Focused });
        var parts = new List<VisualElement> { tool };
        foreach (var label in AdaptedTree.Descendants(tool).OfType<Label>())
        {
            TvInputLooks.AddFocusedState(label, new Setter { Property = Label.TextColorProperty, Value = tv.OnFocused });
            parts.Add(label);
        }
        TvInputLooks.Watch(tool, focused => TvInputLooks.GoTo(parts, focused));
    }

    public static void Attach(TagEntry tags)
    {
        if (!First(tags))
            return;
        tags.DescendantAdded += (_, e) => StyleRemove(tags, e.Element);
        foreach (var element in AdaptedTree.Descendants(tags))
            StyleRemove(tags, element);
    }

    // a chip's remove button: a ContentView holding the close icon, with the tap that removes the chip
    static void StyleRemove(TagEntry tags, Element element)
    {
        if (element is not ContentView { Content: MotionIconView icon } remove || !First(remove))
            return;
        var chip = Ancestors(remove, tags).OfType<Border>().FirstOrDefault();
        if (chip == null)
            return;

        // a bigger target and glyph at 10 feet
        remove.WidthRequest = 40;
        remove.HeightRequest = 40;
        icon.WidthRequest = 18;
        icon.HeightRequest = 18;
        TvFocus.SetEffect(remove, TvFocusEffect.None);

        var tv = TvTheme.Current;
        TvInputLooks.AddFocusedState(chip, new Setter { Property = VisualElement.BackgroundColorProperty, Value = tv.Focused });
        TvInputLooks.AddFocusedState(icon, new Setter { Property = MotionIconView.ColorProperty, Value = tv.OnFocused });
        var parts = new List<VisualElement> { chip, icon };
        foreach (var label in AdaptedTree.Descendants(chip).OfType<Label>())
        {
            TvInputLooks.AddFocusedState(label, new Setter { Property = Label.TextColorProperty, Value = tv.OnFocused });
            parts.Add(label);
        }
        TvInputLooks.Watch(remove, focused =>
        {
            TvInputLooks.GoTo(parts, focused);
            TvInputLooks.Scale(chip, focused ? 1.1 : 1);
        });
    }

    static IEnumerable<Element> Ancestors(Element element, Element stop)
    {
        for (var parent = element.Parent; parent != null && !ReferenceEquals(parent, stop); parent = parent.Parent)
            yield return parent;
    }
}
