using System.Windows.Input;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.TvOS.Handlers;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// The base of the TVUIKit cards (<see cref="PosterCard"/>, <see cref="LockupCard"/>, <see cref="MonogramView"/>,
/// <see cref="CaptionButton"/>): focusable with the system's own focus treatment, and Select raises
/// <see cref="Clicked"/> and runs <see cref="Command"/>. While focused the view is in the "Focused" visual state.
/// </summary>
public abstract class TvLockupView : View
{
    public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(TvLockupView));
    public static readonly BindableProperty CommandParameterProperty = BindableProperty.Create(nameof(CommandParameter), typeof(object), typeof(TvLockupView));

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

    /// <summary>Select was pressed while the card had the focus.</summary>
    public event EventHandler? Clicked;

    /// <summary>Whether the remote's focus is on the card.</summary>
    public bool IsCardFocused { get; private set; }

    /// <summary>Raises <see cref="Clicked"/> and runs <see cref="Command"/>, as Select does.</summary>
    public void SendClicked()
    {
        if (!IsEnabled)
            return;
        Clicked?.Invoke(this, EventArgs.Empty);
        var parameter = CommandParameter;
        if (Command?.CanExecute(parameter) == true)
            Command.Execute(parameter);
    }

    internal void SetCardFocused(bool focused)
    {
        IsCardFocused = focused;
        if (focused && VisualStateManager.GoToState(this, "Focused"))
            return;
        VisualStateManager.GoToState(this, IsEnabled ? "Normal" : "Disabled");
    }
}

/// <summary>The shared plumbing of the TVUIKit card handlers: Select, focus state and enabled state.</summary>
public abstract class TvLockupHandler<TView, TNative>(IPropertyMapper mapper) : TvOSViewHandler<TView, TNative>(mapper)
    where TView : TvLockupView
    where TNative : UIControl, ITvLockupNativeView
{
    // read the way that returns null once disconnected
    protected TView? Lockup => ((IViewHandler)this).VirtualView as TView;

    protected override void ConnectHandler(TNative platformView)
    {
        base.ConnectHandler(platformView);
        platformView.PrimaryAction = () => Lockup?.SendClicked();
        platformView.FocusChanged = focused => Lockup?.SetCardFocused(focused);
        platformView.Enabled = VirtualView.IsEnabled;
    }

    protected override void DisconnectHandler(TNative platformView)
    {
        platformView.PrimaryAction = null;
        platformView.FocusChanged = null;
        base.DisconnectHandler(platformView);
    }

    protected static void MapIsEnabled(TvLockupHandler<TView, TNative> handler, TView view) => handler.PlatformView.Enabled = view.IsEnabled;

    protected static bool IsSet(double value) => !double.IsNaN(value) && value >= 0;
}
