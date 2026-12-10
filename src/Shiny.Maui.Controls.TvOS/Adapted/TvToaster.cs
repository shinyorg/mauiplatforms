using CoreFoundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Platform.TvOS;
using Shiny.Maui.Controls.Toast;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Shiny's <see cref="IToaster"/> on Apple TV: the same toasts and snackbars, placed inside the TV's title-safe area
/// with rounder 10-foot shapes. A snackbar with an action is the one toast the remote can reach: its action button
/// takes the focus while it is up (and gives it back when it closes), and Menu dismisses it.
/// </summary>
public sealed class TvToaster(IToaster inner) : IToaster
{
    /// <summary>Shiny's default toast offset; a toast still on it is moved into the title-safe area.</summary>
    static readonly Thickness ShinyDefaultOffset = new(12);

    public Task<IDisposable> ShowAsync(string text) => inner.ShowAsync(text, c => Fit(c));
    public Task<IDisposable> ShowAsync(string text, Action<ToastConfig> configure) => inner.ShowAsync(text, Fit(configure));
    public Task<IDisposable> InfoAsync(string text, Action<ToastConfig>? configure = null) => inner.InfoAsync(text, Fit(configure));
    public Task<IDisposable> SuccessAsync(string text, Action<ToastConfig>? configure = null) => inner.SuccessAsync(text, Fit(configure));
    public Task<IDisposable> WarningAsync(string text, Action<ToastConfig>? configure = null) => inner.WarningAsync(text, Fit(configure));
    public Task<IDisposable> DangerAsync(string text, Action<ToastConfig>? configure = null) => inner.DangerAsync(text, Fit(configure));
    public Task<IDisposable> CriticalAsync(string text, Action<ToastConfig>? configure = null) => inner.CriticalAsync(text, Fit(configure));

    public Task<ILoadingSnackbar> LoadingSnackbarAsync(string text, Action<SnackbarConfig>? configure = null) =>
        inner.LoadingSnackbarAsync(text, FitSnackbar(configure));

    public async Task<SnackbarResult> SnackbarAsync(string text, string? actionText = null, Action<SnackbarConfig>? configure = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(actionText))
            return await inner.SnackbarAsync(text, actionText, FitSnackbar(configure), cancellationToken);

        // Menu dismisses the snackbar while its action has the focus
        using var menu = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var previous = TvFocus.FocusedView;
        void OnPressed(object? sender, RemoteButtonEventArgs e)
        {
            if (e.Button == RemoteButton.Menu && e.IsDown && !TvFocusTrap.IsAnyActive)
            {
                e.Handled = true;
                menu.Cancel();
            }
        }

        TvRemote.Pressed += OnPressed;
        try
        {
            var shown = inner.SnackbarAsync(text, actionText, FitSnackbar(configure), menu.Token);
            FocusAction(actionText);
            return await shown;
        }
        finally
        {
            TvRemote.Pressed -= OnPressed;
            if (previous?.Window != null)
                DispatchQueue.MainQueue.DispatchAsync(() => TvOSFocusSystem.RequestFocus(previous));
        }
    }

    static void FocusAction(string actionText, int attempt = 0)
    {
        // the snackbar is on the page a moment after the call (and fades in: the focus engine skips invisible views);
        // its action is the button carrying the action text
        DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, TimeSpan.FromMilliseconds(attempt == 0 ? 250 : 120)), () =>
        {
            var button = AdaptedTree.CurrentPageDescendants().OfType<Button>().LastOrDefault(b => b.Text == actionText);
            if (button != null && attempt == 0)
                Restyle(button);
            var focused = button?.Handler?.PlatformView is UIView platform && (platform.Focused || TvOSFocusSystem.RequestFocus(platform));
            if (!focused && attempt < 10)
                FocusAction(actionText, attempt + 1);
        });
    }

    // Shiny's action is a transparent text button, which shows no focus on a TV: the system platter does (white with
    // dark text under the focus)
    static void Restyle(Button button)
    {
        button.Background = null;
        button.BackgroundColor = null;
        button.CornerRadius = 14;
        button.Padding = new Thickness(28, 10);
    }

    static Action<ToastConfig> Fit(Action<ToastConfig>? configure) => c =>
    {
        Fit(c);
        configure?.Invoke(c);
    };

    static Action<SnackbarConfig> FitSnackbar(Action<SnackbarConfig>? configure) => c =>
    {
        Fit(c);
        configure?.Invoke(c);
    };

    static void Fit(ToastConfig config)
    {
        var tv = TvTheme.Current;
        if (config.Offset == ShinyDefaultOffset)
            config.Offset = new Thickness(tv.Gutter, tv.TopGutter);
        config.CornerRadius = config.DisplayMode switch
        {
            ToastDisplayMode.Snackbar => 20,
            ToastDisplayMode.Pill => 40,
            _ => Math.Max(config.CornerRadius, tv.CornerRadius),
        };
        // there is no pointer to hover with
        config.PauseOnHover = false;
        // nor to tap a toast away with: a tappable toast would be a focus stop the remote lands on by accident
        if (config.TapCommand == null)
            config.DismissOnTap = false;
    }
}

/// <summary>Walks the visible page's views (Shiny's overlays live inside its content).</summary>
static class AdaptedTree
{
    /// <summary>
    /// The topmost modal's views, then the window page's: Shiny puts its toasts and dialogs on the window page even
    /// while a modal is up (TvModalOverlays draws them over the modal).
    /// </summary>
    public static IEnumerable<Element> CurrentPageDescendants()
    {
        var page = Application.Current?.Windows.FirstOrDefault()?.Page;
        var modal = page?.Navigation.ModalStack.LastOrDefault();
        var leaves = new[] { modal, page }.OfType<Page>().Select(Leaf).Distinct();
        return leaves.SelectMany(Descendants);
    }

    static Page Leaf(Page page) => page switch
    {
        NavigationPage { CurrentPage: { } current } => Leaf(current),
        TabbedPage { CurrentPage: { } current } => Leaf(current),
        FlyoutPage { Detail: { } detail } => Leaf(detail),
        _ => page,
    };

    public static IEnumerable<Element> Descendants(Element root)
    {
        foreach (var child in ((IVisualTreeElement)root).GetVisualChildren().OfType<Element>())
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }
}
