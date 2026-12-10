using Foundation;
using TVUIKit;
using UIKit;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// The system's digit entry screen (TVUIKit's <c>TVDigitEntryViewController</c>), for PINs, parental locks and
/// verification codes. Get it from DI (registered by <c>UseShinyTvControls</c>) or use <see cref="TvDigitEntry.Default"/>.
/// </summary>
public interface ITvDigitEntry
{
    /// <summary>
    /// Shows the digit entry over the current page and returns the digits entered, or null when the user leaves it
    /// with Menu (or nothing can present it).
    /// </summary>
    /// <param name="title">The heading, e.g. "Enter PIN".</param>
    /// <param name="prompt">The line under it, e.g. "Enter the 4-digit code for this profile".</param>
    /// <param name="numberOfDigits">How many digits to collect (the screen completes when the last is entered).</param>
    /// <param name="isSecure">Hide the digits as dots.</param>
    Task<string?> RequestAsync(string? title, string? prompt = null, int numberOfDigits = 4, bool isSecure = true, CancellationToken cancellationToken = default);
}

public class TvDigitEntry : ITvDigitEntry
{
    public static TvDigitEntry Default { get; } = new();

    public Task<string?> RequestAsync(string? title, string? prompt = null, int numberOfDigits = 4, bool isSecure = true, CancellationToken cancellationToken = default)
    {
        if (numberOfDigits < 1)
            throw new ArgumentOutOfRangeException(nameof(numberOfDigits), "At least one digit");

        var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Show()
        {
            var presenter = TopViewController();
            if (presenter == null)
            {
                result.TrySetResult(null);
                return;
            }

            var entry = new DigitEntryController(result)
            {
                TitleText = title,
                PromptText = prompt,
                NumberOfDigits = (nuint)numberOfDigits,
                SecureDigitEntry = isSecure,
            };
            entry.EntryCompletionHandler = digits =>
            {
                entry.Completed = true;
                var text = digits?.ToString();
                entry.DismissViewController(true, () => result.TrySetResult(text));
            };
            if (cancellationToken.CanBeCanceled)
            {
                var registration = cancellationToken.Register(() => NSRunLoop.Main.BeginInvokeOnMainThread(() =>
                {
                    entry.Completed = true;
                    entry.DismissViewController(true, null);
                    result.TrySetResult(null);
                }));
                _ = result.Task.ContinueWith(_ => registration.Dispose(), TaskScheduler.Default);
            }
            presenter.PresentViewController(entry, true, null);
        }

        if (NSThread.IsMain)
            Show();
        else
            NSRunLoop.Main.BeginInvokeOnMainThread(Show);
        return result.Task;
    }

    static UIViewController? TopViewController()
    {
        var scene = UIApplication.SharedApplication.ConnectedScenes.ToArray().OfType<UIWindowScene>().FirstOrDefault();
        var window = scene?.Windows.FirstOrDefault(w => w.IsKeyWindow) ?? scene?.Windows.FirstOrDefault();
        var controller = window?.RootViewController;
        while (controller?.PresentedViewController is { IsBeingDismissed: false } presented)
            controller = presented;
        return controller;
    }

    // Menu dismisses the screen without calling the completion handler: that's a cancel
    sealed class DigitEntryController(TaskCompletionSource<string?> result) : TVDigitEntryViewController
    {
        public bool Completed { get; set; }

        public override void ViewDidDisappear(bool animated)
        {
            base.ViewDidDisappear(animated);
            if (!Completed && PresentedViewController == null)
                result.TrySetResult(null);
        }
    }
}
