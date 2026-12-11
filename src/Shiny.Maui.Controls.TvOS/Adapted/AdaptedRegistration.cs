using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Shiny.Maui.Controls.Cells;
using SwitchCell = Shiny.Maui.Controls.Cells.SwitchCell;
using TableView = Shiny.Maui.Controls.TableView;
using Shiny.Maui.Controls.Dialogs;
using Shiny.Maui.Controls.Themes;
using Shiny.Maui.Controls.Toast;
using CarouselGalleryView = Shiny.Maui.Controls.CarouselGallery.CarouselGallery;
using StaggeredGridView = Shiny.Maui.Controls.StaggeredGrid.StaggeredGrid;
using VirtualizedGridView = Shiny.Maui.Controls.VirtualizedGrid.VirtualizedGrid;

namespace Shiny.Maui.Controls.TvOS;

static partial class TvControlsRegistration
{
    static partial void AddAdaptedHandlers(IMauiHandlersCollection handlers)
    {
        // Shiny's native UIKit handlers are compiled out of the net11.0 build tvOS gets; these are their tvOS ports
        handlers.AddHandler<FrostedGlassView, TvFrostedGlassViewHandler>();
        handlers.AddHandler<CarouselGalleryView, TvCarouselGalleryHandler>();
        handlers.AddHandler<StaggeredGridView, TvStaggeredGridHandler>();
        handlers.AddHandler<VirtualizedGridView, TvVirtualizedGridHandler>();

        // Shiny's toaster, dialogs, confetti and progress line draw over a modal page too
        Microsoft.Maui.Platform.TvOS.Handlers.WindowHandler.Mapper.AppendToMapping(nameof(IWindow.Content), (_, window) =>
        {
            if (window is Window w)
                TvModalOverlays.Attach(w);
        });

        // Shiny's composed controls, adjusted as each one gets its native view
        ViewHandler.ViewMapper.AppendToMapping("ShinyTvAdapted", (handler, view) =>
        {
            switch (view)
            {
                // Shiny's page layers (toasts, dialogs, confetti, the progress line, tooltips...) stop hiding the page
                // from the focus engine while nothing in them takes input
                case Layout { InputTransparent: true, CascadeInputTransparent: false, ZIndex: >= TvOverlayLayers.MinimumZ } layer:
                    TvOverlayLayers.Attach(layer);
                    break;

                // overlays keep the focus while they are shown
                case Overlay overlay:
                    TvOverlayFocus.Attach(overlay);
                    break;

                // a tappable avatar is a profile picker: it grows and glows white under the focus, as tvOS's do
                case Avatar avatar when !avatar.IsSet(TvFocus.EffectProperty):
                    TvFocus.SetEffect(avatar, TvFocusEffect.LiftGlow);
                    TvFocus.SetGlowColor(avatar, Microsoft.Maui.Graphics.Colors.White);
                    TvFocus.SetScale(avatar, 1.12);
                    break;

                // a chip is a small outlined pill: lift alone barely shows, so it glows too
                case ChipGroup chips:
                    TvAdaptedStates.GlowChips(chips);
                    break;

                // a settings row lights up white with dark text, as tvOS's Settings rows do
                case CellBase cell when VisualStateManager.GetVisualStateGroups(cell).Count == 0:
                    TvAdaptedStates.AddFocusedState(cell);
                    if (cell is TextPickerCell picker)
                        TvAdaptedStates.PickWithDialog(picker);
                    break;

                // a settings table at 10-foot sizes (Shiny's cells default to phone type)
                case TableView table:
                    TvAdaptedStates.Size(table);
                    break;

                // the row is what takes the focus and toggles: its switch is only the indicator, not a second stop
                case Switch toggle when toggle.Parent is not null && IsInSwitchCell(toggle):
                    toggle.InputTransparent = true;
                    break;

                // a tab grows and its title turns white under the focus
                case ShinyTabBar bar:
                    TvAdaptedStates.HighlightTabs(bar);
                    break;

                // a timeline row (Shiny raises NodeTapped from it) is a focus stop: it gets a soft platter, not a lift
                // the timeline's own scroller would clip
                case TimelineView timeline:
                    TvAdaptedStates.HighlightRows(timeline);
                    break;

                // an expander's header lights up while it has the focus
                case Expander expander:
                    TvAdaptedStates.WatchHeader(expander);
                    break;

                // a Shiny button (alone or a ButtonGroup segment) turns white with dark text under the focus, like
                // tvOS's own buttons and segmented controls
                case ShinyButton button when VisualStateManager.GetVisualStateGroups(button).Count == 0:
                    TvAdaptedStates.AddFocusedState(button);
                    break;
            }

            // the rest of Shiny's controls, one adapter per group (TvAdaptedAreas)
            TvAdaptedAreas.Adapt(view);
        });
    }

    static bool IsInSwitchCell(Element element)
    {
        for (var parent = element.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is SwitchCell)
                return true;
        }
        return false;
    }

    static partial void AddAdaptedServices(IServiceCollection services, TvControlsOptions options)
    {
        // MAUI's MediaPicker is a stub on tvOS: Shiny's MediaPickerButton (and the app) pick from the photo library
        TvMediaPicker.Install();

        // Shiny's tokens at 10-foot sizes, unless the app picked its own theme
        if (ShinyThemeManager.CurrentTheme is null or BasicTheme)
            ShinyThemeManager.SetTheme(new TvShinyTheme(options.Theme));

        // dialogs: the tvOS alert card (focus trapped, Menu cancels) unless the app has its own template
        var dialogOptions = services.LastOrDefault(d => d.ServiceType == typeof(DialogOptions))?.ImplementationInstance as DialogOptions;
        if (dialogOptions != null)
        {
            dialogOptions.ContentTemplate ??= TvDialogCard.Template;
            var appDefaults = dialogOptions.ConfigureDefaults;
            dialogOptions.ConfigureDefaults = config =>
            {
                // nothing to tap: Menu dismisses instead, and the backdrop must not take the focus
                config.DismissOnBackdrop = false;
                config.UseFeedback = false;
                config.MaxWidth = 900;
                config.BackdropOpacity = 0.6;
                appDefaults?.Invoke(config);
            };
        }

        // toasts: title-safe placement, and a snackbar's action is reachable with the remote
        var toaster = services.LastOrDefault(d => d.ServiceType == typeof(IToaster));
        if (toaster?.ImplementationType == typeof(Toaster))
        {
            services.Remove(toaster);
            services.AddSingleton<IToaster>(_ => new TvToaster(new Toaster()));
        }
    }
}

/// <summary>
/// Shiny's <see cref="Overlay"/> and <see cref="LoadingOverlay"/> on Apple TV: while one is shown the page behind it
/// can't take the focus (it would otherwise wander off under the scrim), and Menu closes it when the overlay closes
/// on a backdrop tap.
/// </summary>
static class TvOverlayFocus
{
    static readonly ConditionalWeakTable<Overlay, IDisposable?[]> Traps = new();

    public static void Attach(Overlay overlay)
    {
        if (Traps.TryGetValue(overlay, out _))
            return;
        var slot = new IDisposable?[1];
        Traps.Add(overlay, slot);
        overlay.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Overlay.IsShown))
                Update(overlay, slot);
        };
        overlay.HandlerChanged += (_, _) => Update(overlay, slot);
        Update(overlay, slot);
    }

    static void Update(Overlay overlay, IDisposable?[] slot)
    {
        var shown = overlay.IsShown && overlay.Handler != null;
        if (shown && slot[0] == null)
        {
            slot[0] = TvFocusTrap.Activate(overlay, () =>
            {
                if (!overlay.CloseOnBackdropTap)
                    return false;
                overlay.IsShown = false;
                return true;
            });
        }
        else if (!shown && slot[0] != null)
        {
            slot[0]!.Dispose();
            slot[0] = null;
        }
    }
}

/// <summary>The focus looks the adapted Shiny controls get on Apple TV.</summary>
static class TvAdaptedStates
{
    static readonly ConditionalWeakTable<ChipGroup, object> GlowingGroups = new();

    // Shiny's chip views are internal: each tappable view the group adds is a chip
    public static void GlowChips(ChipGroup group)
    {
        if (GlowingGroups.TryGetValue(group, out _))
            return;
        GlowingGroups.Add(group, new object());
        group.DescendantAdded += (_, e) => Glow(e.Element);
        foreach (var element in AdaptedTree.Descendants(group))
            Glow(element);
    }

    static void Glow(Element element)
    {
        if (element is not View chip || chip.IsSet(TvFocus.EffectProperty) || !chip.GestureRecognizers.OfType<TapGestureRecognizer>().Any())
            return;

        // the group clips a glow, so the focused chip turns white with dark text instead (tvOS's own look), through
        // visual states on the chip's parts so Shiny's selection colours come back untouched
        TvFocus.SetEffect(chip, TvFocusEffect.Scale);
        TvFocus.SetScale(chip, 1.1);
        var tv = TvTheme.Current;
        var parts = AdaptedTree.Descendants(chip).OfType<VisualElement>().Where(e => e is Border or Label).ToList();
        foreach (var part in parts)
        {
            var focused = new VisualState { Name = "Focused" };
            if (part is Border)
            {
                focused.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = tv.Focused });
                focused.Setters.Add(new Setter { Property = Border.StrokeProperty, Value = new SolidColorBrush(tv.Focused) });
            }
            else
            {
                focused.Setters.Add(new Setter { Property = Label.TextColorProperty, Value = tv.OnFocused });
            }
            var group = new VisualStateGroup { Name = "TvFocus" };
            group.States.Add(new VisualState { Name = "Unfocused" });
            group.States.Add(focused);
            VisualStateManager.GetVisualStateGroups(part).Add(group);
        }

        var watcher = new FocusWatcher(chip, isFocused =>
        {
            foreach (var part in parts)
                VisualStateManager.GoToState(part, isFocused ? "Focused" : "Unfocused");
        });
        Watchers.Add(chip, watcher);
    }

    static readonly ConditionalWeakTable<View, FocusWatcher> Watchers = new();
    static readonly ConditionalWeakTable<ShinyTabBar, object> TabBars = new();

    // Shiny builds each tab as a tappable cell; the cells come and go with the items
    public static void HighlightTabs(ShinyTabBar bar)
    {
        if (TabBars.TryGetValue(bar, out _))
            return;
        TabBars.Add(bar, new object());
        bar.DescendantAdded += (_, e) => HighlightTab(e.Element);
        foreach (var element in AdaptedTree.Descendants(bar))
            HighlightTab(element);
    }

    static void HighlightTab(Element element)
    {
        if (element is not View tab || tab.IsSet(TvFocus.EffectProperty) || !tab.GestureRecognizers.OfType<TapGestureRecognizer>().Any())
            return;

        TvFocus.SetEffect(tab, TvFocusEffect.Scale);
        TvFocus.SetScale(tab, 1.15);
        var labels = AdaptedTree.Descendants(tab).OfType<Label>().ToList();
        foreach (var label in labels)
        {
            var focused = new VisualState { Name = "Focused" };
            focused.Setters.Add(new Setter { Property = Label.TextColorProperty, Value = TvTheme.Current.TextPrimary });
            var group = new VisualStateGroup { Name = "TvFocus" };
            group.States.Add(new VisualState { Name = "Unfocused" });
            group.States.Add(focused);
            VisualStateManager.GetVisualStateGroups(label).Add(group);
        }
        Watchers.Add(tab, new FocusWatcher(tab, isFocused =>
        {
            foreach (var label in labels)
                VisualStateManager.GoToState(label, isFocused ? "Focused" : "Unfocused");
        }));
    }

    static readonly ConditionalWeakTable<TimelineView, object> Timelines = new();

    // Shiny builds a row per item, each with the tap that raises NodeTapped; rows come and go with the items
    public static void HighlightRows(TimelineView timeline)
    {
        if (Timelines.TryGetValue(timeline, out _))
            return;
        Timelines.Add(timeline, new object());
        timeline.DescendantAdded += (_, e) => HighlightRow(e.Element);
        foreach (var element in AdaptedTree.Descendants(timeline))
            HighlightRow(element);
    }

    static void HighlightRow(Element element)
    {
        if (element is not Layout row || row.IsSet(TvFocus.EffectProperty) || !row.GestureRecognizers.OfType<TapGestureRecognizer>().Any())
            return;
        TvFocus.SetEffect(row, TvFocusEffect.None);
        var platter = TvTheme.Current.TextPrimary.WithAlpha(0.12f);
        Watchers.Add(row, new FocusWatcher(row, isFocused => row.BackgroundColor = isFocused ? platter : null));
    }

    public static void AddFocusedState(CellBase cell)
    {
        var tv = TvTheme.Current;
        var focused = new VisualState { Name = "Focused" };
        focused.Setters.Add(new Setter { Property = CellBase.CellBackgroundColorProperty, Value = tv.Focused });
        focused.Setters.Add(new Setter { Property = CellBase.TitleColorProperty, Value = tv.OnFocused });
        focused.Setters.Add(new Setter { Property = CellBase.DescriptionColorProperty, Value = tv.OnFocused.WithAlpha(0.7f) });
        focused.Setters.Add(new Setter { Property = CellBase.HintTextColorProperty, Value = tv.OnFocused.WithAlpha(0.7f) });
        if (cell is LabelCell)
            focused.Setters.Add(new Setter { Property = LabelCell.ValueTextColorProperty, Value = tv.OnFocused.WithAlpha(0.7f) });
        if (cell is TextPickerCell)
            focused.Setters.Add(new Setter { Property = TextPickerCell.ValueTextColorProperty, Value = tv.OnFocused.WithAlpha(0.7f) });
        if (cell is ButtonCell)
            focused.Setters.Add(new Setter { Property = ButtonCell.ButtonTextColorProperty, Value = tv.OnFocused });

        var group = new VisualStateGroup { Name = "CommonStates" };
        group.States.Add(new VisualState { Name = "Normal" });
        group.States.Add(focused);
        group.States.Add(new VisualState { Name = "Disabled" });
        VisualStateManager.GetVisualStateGroups(cell).Add(group);

        // a row grows a little; a full lift would push into the rows around it
        if (!cell.IsSet(TvFocus.EffectProperty))
        {
            TvFocus.SetEffect(cell, TvFocusEffect.Scale);
            TvFocus.SetScale(cell, 1.03);
        }
    }

    public static void Size(TableView table)
    {
        var tv = TvTheme.Current;
        void Default(BindableProperty property, object value)
        {
            if (!table.IsSet(property))
                table.SetValue(property, value);
        }
        Default(TableView.CellTitleFontSizeProperty, tv.BodySize);
        Default(TableView.CellDescriptionFontSizeProperty, tv.CaptionSize);
        Default(TableView.CellHintTextFontSizeProperty, tv.CaptionSize);
        Default(TableView.CellValueTextFontSizeProperty, 27d);
        Default(TableView.CellPaddingProperty, new Thickness(28, 18));
        Default(TableView.CellBorderRadiusProperty, 14d);
        Default(TableView.HeaderFontSizeProperty, tv.CaptionSize);
    }

    static readonly ConditionalWeakTable<TextPickerCell, object> Pickers = new();

    // Shiny opens a hidden Picker, which a TV can't show: Select offers the items in the TV dialog instead
    public static void PickWithDialog(TextPickerCell cell)
    {
        if (Pickers.TryGetValue(cell, out _))
            return;
        Pickers.Add(cell, new object());
        cell.GestureRecognizers.Add(new TapGestureRecognizer
        {
            Command = new Command(async () =>
            {
                if (cell.ItemsSource is not System.Collections.IList items || items.Count == 0)
                    return;
                var labels = items.Cast<object?>().Select(i => DisplayText(i, cell.DisplayMember)).ToList();
                var dialogs = IPlatformApplication.Current?.Services.GetService(typeof(Shiny.Maui.Controls.Dialogs.IDialogService)) as Shiny.Maui.Controls.Dialogs.IDialogService;
                if (dialogs == null)
                    return;
                var choice = await dialogs.ActionSheet(cell.PickerTitle ?? cell.Title, labels, "Cancel");
                var index = choice == null ? -1 : labels.IndexOf(choice);
                if (index >= 0)
                    cell.SelectedIndex = index;

                // the table redraws the row for its new value, so the focus the dialog hands back has nowhere to land:
                // put it back on the row
                await Task.Delay(250);
                TvFocus.Focus(cell);
            }),
        });
    }

    /// <summary>
    /// An item's text as Shiny's picker shows it: <see cref="TextPickerCell.DisplayMember"/> read through MAUI's binding
    /// system (a binding on a throwaway object, the item as its context), else the item's ToString().
    /// </summary>
    public static string DisplayText(object? item, string? displayMember)
    {
        if (item == null)
            return string.Empty;
        if (string.IsNullOrEmpty(displayMember))
            return item.ToString() ?? string.Empty;

        var probe = new DisplayProbe { BindingContext = item };
        probe.SetBinding(DisplayProbe.ValueProperty, new Binding(displayMember, BindingMode.OneTime));
        var value = probe.GetValue(DisplayProbe.ValueProperty);
        probe.RemoveBinding(DisplayProbe.ValueProperty);
        return value?.ToString() ?? item.ToString() ?? string.Empty;
    }

    sealed class DisplayProbe : BindableObject
    {
        public static readonly BindableProperty ValueProperty =
            BindableProperty.Create("Value", typeof(object), typeof(DisplayProbe));
    }

    static readonly ConditionalWeakTable<Expander, FocusWatcher> Headers = new();

    public static void WatchHeader(Expander expander)
    {
        if (Headers.TryGetValue(expander, out _))
            return;
        // the header is the expander's tappable part
        var header = AdaptedTree.Descendants(expander).OfType<View>().FirstOrDefault(v => v.GestureRecognizers.OfType<TapGestureRecognizer>().Any());
        if (header == null)
            return;

        var tv = TvTheme.Current;
        var focused = new VisualState { Name = "Focused" };
        focused.Setters.Add(new Setter { Property = Expander.HeaderBackgroundColorProperty, Value = tv.Focused });
        focused.Setters.Add(new Setter { Property = Expander.HeaderTextColorProperty, Value = tv.OnFocused });
        focused.Setters.Add(new Setter { Property = Expander.HeaderDetailColorProperty, Value = tv.OnFocused.WithAlpha(0.7f) });
        var group = new VisualStateGroup { Name = "TvFocus" };
        group.States.Add(new VisualState { Name = "Unfocused" });
        group.States.Add(focused);
        VisualStateManager.GetVisualStateGroups(expander).Add(group);
        if (!header.IsSet(TvFocus.EffectProperty))
        {
            TvFocus.SetEffect(header, TvFocusEffect.None);
        }

        Headers.Add(expander, new FocusWatcher(header, isFocused =>
            VisualStateManager.GoToState(expander, isFocused ? "Focused" : "Unfocused")));
    }

    public static void AddFocusedState(ShinyButton button)
    {
        var tv = TvTheme.Current;
        var focused = new VisualState { Name = "Focused" };
        focused.Setters.Add(new Setter { Property = ShinyButton.ButtonBackgroundColorProperty, Value = tv.Focused });
        focused.Setters.Add(new Setter { Property = ShinyButton.TextColorProperty, Value = tv.OnFocused });
        focused.Setters.Add(new Setter { Property = ShinyButton.BorderColorProperty, Value = tv.Focused });

        var group = new VisualStateGroup { Name = "CommonStates" };
        group.States.Add(new VisualState { Name = "Normal" });
        group.States.Add(focused);
        group.States.Add(new VisualState { Name = "Disabled" });
        VisualStateManager.GetVisualStateGroups(button).Add(group);
    }
}
