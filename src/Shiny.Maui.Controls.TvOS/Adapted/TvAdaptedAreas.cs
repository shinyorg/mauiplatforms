using System.Runtime.CompilerServices;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.TvOS;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// The TV adapters for Shiny's composed controls, one partial per group of controls (each in its own file), run as
/// each view gets its native view.
/// </summary>
static partial class TvAdaptedAreas
{
    public static void Adapt(IView view)
    {
        AdaptInputs(view);
        AdaptPickers(view);
        AdaptPanels(view);
        AdaptData(view);
        AdaptSchedule(view);
        AdaptChrome(view);
        AdaptMedia(view);
        AdaptTabs(view);
    }

    static partial void AdaptInputs(IView view);
    static partial void AdaptPickers(IView view);
    static partial void AdaptPanels(IView view);
    static partial void AdaptData(IView view);
    static partial void AdaptSchedule(IView view);
    static partial void AdaptChrome(IView view);
    static partial void AdaptMedia(IView view);
    static partial void AdaptTabs(IView view);
}

/// <summary>
/// Hands a composed control the remote presses that reach it while the focus is on it or inside it, before the focus
/// engine acts on them: a slider takes Left and Right, so they move its value instead of the focus.
/// </summary>
static class TvRemotePresses
{
    sealed record Taker(Func<RemoteButton, bool> Wants, Func<RemoteButton, bool> Pressed);

    static readonly ConditionalWeakTable<VisualElement, Taker> Handlers = new();

    /// <summary>
    /// <paramref name="wants"/> says, without acting, whether the control takes a button right now; the focus stays in
    /// the control for the arrows it wants. <paramref name="pressed"/> then acts on each wanted button as it goes down
    /// (its release is taken too). The host must be a ContentView or layout (its native view is the backend's container).
    /// </summary>
    public static void Take(VisualElement host, Func<RemoteButton, bool> wants, Action<RemoteButton> pressed)
    {
        var first = !Handlers.TryGetValue(host, out _);
        Handlers.AddOrUpdate(host, new Taker(wants, button =>
        {
            pressed(button);
            return true;
        }));
        if (first)
            host.HandlerChanged += (_, _) => Apply(host);
        Apply(host);
    }

    static void Apply(VisualElement host)
    {
        if (host.Handler?.PlatformView is not TvOSContainerView container || !Handlers.TryGetValue(host, out var taker))
            return;
        container.PressFilter = type => TvRemote.ToButton(type) is { } button && taker.Wants(button) && taker.Pressed(button);
        container.HoldsFocus = type => TvRemote.ToButton(type) is { } button && taker.Wants(button);
    }
}
