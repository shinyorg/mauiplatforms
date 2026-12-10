using System.Collections.ObjectModel;
using System.Windows.Input;
using Microsoft.Maui.Controls;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>Runs <see cref="Command"/> when a game controller button is pressed while its page (or view) is on screen.</summary>
public class TvGamepadShortcut : BindableObject
{
    public static readonly BindableProperty ButtonProperty = BindableProperty.Create(nameof(Button), typeof(TvGamepadButton), typeof(TvGamepadShortcut), TvGamepadButton.Y);
    public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(TvGamepadShortcut));
    public static readonly BindableProperty CommandParameterProperty = BindableProperty.Create(nameof(CommandParameter), typeof(object), typeof(TvGamepadShortcut));
    public static readonly BindableProperty OnReleaseProperty = BindableProperty.Create(nameof(OnRelease), typeof(bool), typeof(TvGamepadShortcut), false);

    public TvGamepadButton Button
    {
        get => (TvGamepadButton)GetValue(ButtonProperty);
        set => SetValue(ButtonProperty, value);
    }

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public object? CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    /// <summary>Fire when the button comes back up instead of when it goes down.</summary>
    public bool OnRelease
    {
        get => (bool)GetValue(OnReleaseProperty);
        set => SetValue(OnReleaseProperty, value);
    }
}

/// <summary>
/// Maps game controller buttons to commands on a page or view: L1 / R1 for the previous / next tab or shelf page, Y
/// for search, and so on. The mapping is live only while the element is on screen (a page between Appearing and
/// Disappearing, a view while it is loaded), and lets go of the gamepad service when it goes away.
/// <code>
/// TvGamepad.Map(page, TvGamepadButton.RightShoulder, viewModel.NextTabCommand);
/// TvGamepad.Map(page, TvGamepadButton.Y, viewModel.SearchCommand);
/// </code>
/// </summary>
public static class TvGamepad
{
    public static readonly BindableProperty ShortcutsProperty = BindableProperty.CreateAttached(
        "Shortcuts",
        typeof(TvGamepadShortcutCollection),
        typeof(TvGamepad),
        null,
        defaultValueCreator: bindable => new TvGamepadShortcutCollection((VisualElement)bindable));

    /// <summary>The element's shortcuts (created on first use); add <see cref="TvGamepadShortcut"/>s to it.</summary>
    public static TvGamepadShortcutCollection GetShortcuts(BindableObject element) =>
        (TvGamepadShortcutCollection)element.GetValue(ShortcutsProperty);

    /// <summary>Adds a shortcut to <paramref name="element"/> and returns it.</summary>
    public static TvGamepadShortcut Map(VisualElement element, TvGamepadButton button, ICommand command, object? parameter = null)
    {
        var shortcut = new TvGamepadShortcut { Button = button, Command = command, CommandParameter = parameter };
        GetShortcuts(element).Add(shortcut);
        return shortcut;
    }

    /// <summary>Adds a shortcut that runs <paramref name="action"/>.</summary>
    public static TvGamepadShortcut Map(VisualElement element, TvGamepadButton button, Action action) =>
        Map(element, button, new Command(action));
}

/// <summary>An element's gamepad shortcuts: listens to <see cref="ITvGamepad"/> only while the element is on screen.</summary>
public sealed class TvGamepadShortcutCollection : ObservableCollection<TvGamepadShortcut>
{
    readonly WeakReference<VisualElement> owner;
    ITvGamepad? listening;

    internal TvGamepadShortcutCollection(VisualElement element)
    {
        owner = new WeakReference<VisualElement>(element);
        if (element is Page page)
        {
            page.Appearing += (_, _) => Start();
            page.Disappearing += (_, _) => Stop();
        }
        else
        {
            element.Loaded += (_, _) => Start();
            element.Unloaded += (_, _) => Stop();
        }

        // added after the element is already on screen
        if (element.IsLoaded)
            Start();
    }

    void Start()
    {
        if (listening != null)
            return;
        listening = TvGamepadService.Current;
        listening.ButtonChanged += OnButtonChanged;
    }

    void Stop()
    {
        if (listening == null)
            return;
        listening.ButtonChanged -= OnButtonChanged;
        listening = null;
    }

    void OnButtonChanged(object? sender, TvGamepadButtonEventArgs e)
    {
        if (!owner.TryGetTarget(out var element))
        {
            Stop();
            return;
        }
        if (!element.IsVisible)
            return;

        var matches = this.Where(s => s.Button == e.Button && s.OnRelease != e.IsPressed).ToList();
        foreach (var shortcut in matches.Where(s => s.Command?.CanExecute(s.CommandParameter) == true))
            shortcut.Command!.Execute(shortcut.CommandParameter);
    }
}
