using System.Windows.Input;
using CoreFoundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.TvOS;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Keeps the remote's focus inside one view while it is up: a dialog, an overlay, a sheet. Everything drawn beside it
/// (the page behind, the tab bar) stops taking focus until the trap is released, the focus moves into the view when
/// the trap starts and goes back where it was when it ends, and the Menu button runs <see cref="MenuCommandProperty"/>
/// (close the dialog) instead of leaving the screen.
/// </summary>
/// <remarks>
/// Set <see cref="IsActiveProperty"/> from XAML or code, or call <see cref="Activate"/> for a trap you own. Traps
/// nest: the newest one takes Menu.
/// </remarks>
public static class TvFocusTrap
{
    /// <summary>While true (and the view is on screen) the focus can't leave the view.</summary>
    public static readonly BindableProperty IsActiveProperty = BindableProperty.CreateAttached(
        "IsActive", typeof(bool), typeof(TvFocusTrap), false, propertyChanged: OnIsActiveChanged);

    /// <summary>Run when Menu is pressed while the trap is the newest one. Null lets Menu through.</summary>
    public static readonly BindableProperty MenuCommandProperty = BindableProperty.CreateAttached(
        "MenuCommand", typeof(ICommand), typeof(TvFocusTrap), null);

    public static bool GetIsActive(BindableObject view) => (bool)view.GetValue(IsActiveProperty);
    public static void SetIsActive(BindableObject view, bool value) => view.SetValue(IsActiveProperty, value);
    public static ICommand? GetMenuCommand(BindableObject view) => (ICommand?)view.GetValue(MenuCommandProperty);
    public static void SetMenuCommand(BindableObject view, ICommand? value) => view.SetValue(MenuCommandProperty, value);

    static readonly BindableProperty HandleProperty = BindableProperty.CreateAttached(
        "Handle", typeof(IDisposable), typeof(TvFocusTrap), null);

    static readonly List<Trap> Active = [];
    static bool hooked;

    static void OnIsActiveChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not VisualElement element)
            return;

        if (newValue is true)
        {
            element.HandlerChanged += OnHandlerChanged;
            Start(element);
        }
        else
        {
            element.HandlerChanged -= OnHandlerChanged;
            Stop(element);
        }
    }

    // a trap set before the view had its native view starts once it does
    static void OnHandlerChanged(object? sender, EventArgs e)
    {
        if (sender is not VisualElement element)
            return;
        Stop(element);
        if (GetIsActive(element))
            Start(element);
    }

    static void Start(VisualElement element)
    {
        if (element.GetValue(HandleProperty) != null || element.Handler == null)
            return;
        var handle = Activate(element, () =>
        {
            var command = GetMenuCommand(element);
            if (command?.CanExecute(null) != true)
                return false;
            command.Execute(null);
            return true;
        });
        element.SetValue(HandleProperty, handle);
    }

    static void Stop(VisualElement element)
    {
        if (element.GetValue(HandleProperty) is IDisposable handle)
        {
            element.ClearValue(HandleProperty);
            handle.Dispose();
        }
    }

    /// <summary>
    /// Traps the focus in <paramref name="view"/> until the returned handle is disposed. <paramref name="onMenu"/> runs
    /// when Menu is pressed while this is the newest trap; return true to take the press.
    /// </summary>
    public static IDisposable Activate(VisualElement view, Func<bool>? onMenu = null)
    {
        Hook();
        var trap = new Trap(view, onMenu);
        Active.Add(trap);
        trap.Engage();
        return trap;
    }

    /// <summary>Whether a trap is up anywhere in the app.</summary>
    public static bool IsAnyActive => Active.Count > 0;

    static void Hook()
    {
        if (hooked)
            return;
        hooked = true;
        TvRemote.Pressed += OnRemotePressed;
    }

    static void OnRemotePressed(object? sender, RemoteButtonEventArgs e)
    {
        if (e.Button != RemoteButton.Menu || !e.IsDown || Active.Count == 0)
            return;
        var top = Active[^1];
        if (top.OnMenu?.Invoke() == true)
            e.Handled = true;
    }

    /// <summary>An invisible view that can hold the focus.</summary>
    sealed class FocusSink : UIView
    {
        public FocusSink()
        {
            BackgroundColor = UIColor.Clear;
            AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight;
            IsAccessibilityElement = false;
        }

        public override bool CanBecomeFocused => true;
    }

    sealed class Trap(VisualElement view, Func<bool>? onMenu) : IDisposable
    {
        readonly List<WeakReference<UIView>> disabled = [];
        WeakReference<UIView>? previousFocus;
        bool disposed;

        public Func<bool>? OnMenu { get; } = onMenu;

        public void Engage()
        {
            if (view.Handler?.PlatformView is not UIView platform)
                return;

            var focused = TvFocus.FocusedView;
            if (focused != null && !focused.IsDescendantOfView(platform))
                previousFocus = new WeakReference<UIView>(focused);

            // every view beside the trapped one, at every level up to the window, stops taking focus
            for (var child = platform; child.Superview != null && child.Superview is not UIWindow; child = child.Superview)
            {
                var current = child;
                foreach (var sibling in current.Superview!.Subviews.Where(s => s != current && s.UserInteractionEnabled))
                {
                    sibling.UserInteractionEnabled = false;
                    disabled.Add(new WeakReference<UIView>(sibling));
                }
            }

            // nothing to focus inside (a loading overlay): an invisible stand-in holds the focus, so the page behind
            // loses it and the remote does nothing until the trap ends
            if (!HasFocusable(platform))
            {
                sink = new FocusSink { Frame = platform.Bounds };
                platform.InsertSubview(sink, 0);
            }

            // after the trapped view's first layout, and again while it fades in: the focus engine skips invisible views
            FocusInside(0);
        }

        FocusSink? sink;

        static bool HasFocusable(UIView view) =>
            view.Subviews.Any(child => !child.Hidden && (child.CanBecomeFocused || HasFocusable(child)));

        void FocusInside(int attempt)
        {
            var delay = attempt == 0 ? 0 : 120;
            DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, TimeSpan.FromMilliseconds(delay)), () =>
            {
                if (disposed || view.Handler?.PlatformView is not UIView target)
                    return;
                var focused = TvFocus.FocusedView;
                if (focused != null && focused.IsDescendantOfView(target))
                    return;
                TvOSFocusSystem.RequestFocus(target);
                if (attempt < 8)
                    FocusInside(attempt + 1);
            });
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            Active.Remove(this);
            sink?.RemoveFromSuperview();
            sink = null;

            foreach (var weak in disabled)
            {
                if (weak.TryGetTarget(out var sibling))
                    sibling.UserInteractionEnabled = true;
            }
            disabled.Clear();

            if (previousFocus != null && previousFocus.TryGetTarget(out var previous) && previous.Window != null)
                DispatchQueue.MainQueue.DispatchAsync(() => TvOSFocusSystem.RequestFocus(previous));
        }
    }
}
