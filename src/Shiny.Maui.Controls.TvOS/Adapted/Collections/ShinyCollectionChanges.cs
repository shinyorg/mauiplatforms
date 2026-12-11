using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls;
using Shiny.Maui.Controls.Collections;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Changes to an observable ItemsSource on Shiny's collection controls, made safe on tvOS. Shiny 3.1.1's
/// <c>CollectionControlBase.OnCollectionChanged</c> starts with <c>MainThread.IsMainThread</c>, and Essentials' MainThread
/// has no tvOS implementation (the plain net build throws NotImplementedInReferenceAssemblyException), so the first
/// Add to an ObservableCollection crashed the app. The handlers take Shiny's subscription over: Shiny's is disposed and
/// replaced with one that marshals to the control's dispatcher, refreshes Shiny's item automation ids as Shiny does,
/// and hands the change to the handler. Shiny's private members are reached with <see cref="UnsafeAccessorAttribute"/>
/// (bound at compile time; no System.Reflection, trim- and AOT-safe).
/// </summary>
static class ShinyCollectionChanges
{
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "collectionSubscription")]
    static extern ref IDisposable? ShinySubscription(CollectionControlBase control);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "RenameItemViews")]
    static extern void RenameItemViews(CollectionControlBase control);

    /// <summary>
    /// Follows <paramref name="control"/>'s current ItemsSource in place of Shiny; dispose the result when the handler
    /// disconnects or the source changes. Null when the source doesn't notify.
    /// </summary>
    public static IDisposable? Track(CollectionControlBase control, Action<NotifyCollectionChangedEventArgs> changed)
    {
        ref var shiny = ref ShinySubscription(control);
        shiny?.Dispose();
        shiny = null;

        if (control.ItemsSource is not INotifyCollectionChanged source)
            return null;

        void Run(NotifyCollectionChangedEventArgs e)
        {
            RenameItemViews(control);
            changed(e);
        }

        void OnChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (control.Dispatcher.IsDispatchRequired)
                control.Dispatcher.Dispatch(() => Run(e));
            else
                Run(e);
        }

        source.CollectionChanged += OnChanged;
        return new Subscription(() => source.CollectionChanged -= OnChanged);
    }

    /// <summary>
    /// For a control with no native view yet (a carousel inside another control that isn't shown): Shiny's
    /// subscription is swapped for one that only refreshes the item automation ids, so a change made meanwhile doesn't
    /// throw. It sits in Shiny's own field, so the handler takes it over (and disposes it) when the control is shown,
    /// and reloads the items then.
    /// </summary>
    public static void Defuse(CollectionControlBase control)
    {
        if (control.Handler != null)
            return;
        ref var shiny = ref ShinySubscription(control);
        var safe = Track(control, _ => { });
        shiny = safe;
    }

    sealed class Subscription(Action dispose) : IDisposable
    {
        Action? onDispose = dispose;

        public void Dispose()
        {
            onDispose?.Invoke();
            onDispose = null;
        }
    }
}
