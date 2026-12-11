using Shiny.Maui.Controls;
using Shiny.Maui.Controls.Dialogs;
using Shiny.Maui.Controls.FloatingPanel;
using Shiny.Maui.Controls.Toast;
using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's toast, snackbar, dialog and loading overlay on Apple TV: the same services as on a phone, with the TV
/// dialog card (focus trapped, Menu cancels), title-safe toasts, and an overlay that keeps the focus.
/// SAMPLETV_FOCUS picks what opens on load: dialog (default), sheet, prompt, snackbar, overlay or toasts.
/// </summary>
public class AdaptedFeedbackPage : ContentPage
{
    readonly IToaster toaster = AdaptedDemo.Service<IToaster>();
    readonly IDialogService dialogs = AdaptedDemo.Service<IDialogService>();
    readonly IConfettiService confetti = AdaptedDemo.Service<IConfettiService>();
    readonly IProgressLineService progress = AdaptedDemo.Service<IProgressLineService>();
    readonly LoadingOverlay overlay;
    readonly Label result;

    public AdaptedFeedbackPage()
    {
        Background = Theme.PageBackground;

        result = new Label { FontSize = 26, TextColor = Theme.Cyan, Text = "Results show here." };

        var first = AdaptedDemo.Action("Toast", () => toaster.ShowAsync("Added to Up Next"));
        TvFocus.SetIsPreferred(first, true);

        var buttons = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) },
            ColumnSpacing = 32,
            RowSpacing = 32,
        };
        View[] actions =
        [
            first,
            AdaptedDemo.Action("Success toast", () => toaster.SuccessAsync("Downloaded in 4K HDR")),
            AdaptedDemo.Action("Warning toast", () => toaster.WarningAsync("Your subscription renews tomorrow")),
            AdaptedDemo.Action("Snackbar with action", ShowSnackbar),
            AdaptedDemo.Action("Loading snackbar", ShowLoadingSnackbar),
            AdaptedDemo.Action("Loading overlay", ShowOverlay),
            AdaptedDemo.Action("Alert", () => dialogs.Alert("Playback Error", "This title isn't available in your region yet.", "OK")),
            AdaptedDemo.Action("Confirm", ShowConfirm),
            AdaptedDemo.Action("Prompt", ShowPrompt),
            AdaptedDemo.Action("Action sheet", ShowSheet),
            AdaptedDemo.Action("Confetti", ShowConfetti),
            AdaptedDemo.Action("Progress line", ShowProgressLine),
            TapConfetti(),
        ];
        for (var i = 0; i < actions.Length; i++)
        {
            if (i % 4 == 0)
                buttons.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            buttons.Add(actions[i], i % 4, i / 4);
        }

        overlay = new LoadingOverlay
        {
            Message = "Preparing your stream…",
            CloseOnBackdropTap = true,
        };

        var content = new VerticalStackLayout
        {
            Spacing = 32,
            Padding = new Thickness(Theme.Gutter, 60, Theme.Gutter, 60),
            Children =
            {
                AdaptedDemo.Header("Adapted · Feedback", "Toasts, dialogs and overlays",
                    "Shiny's IToaster and IDialogService on Apple TV. Dialogs trap the focus and Menu cancels them; a snackbar's action takes the focus while it's up."),
                buttons,
                result,
            },
        };

        Content = new OverlayHost { BackdropMaxOpacity = 0.75, Children = { content, overlay } };

        AdaptedDemo.OnShown(this, 700, ShowForMode);
    }

    Task ShowForMode() => AdaptedDemo.Mode switch
    {
        "sheet" => ShowSheet(),
        "prompt" => ShowPrompt(),
        "snackbar" => ShowSnackbar(),
        "overlay" => ShowOverlay(),
        "toasts" => ShowToasts(),
        "loading" => ShowLoadingSnackbar(),
        "none" => Task.CompletedTask,
        "confetti" => ShowConfetti(),
        "progress" => ShowProgressLine(),
        _ => ShowDialogWithToast(),
    };

    async Task ShowDialogWithToast()
    {
        _ = toaster.SuccessAsync("Added to Up Next", c => c.Duration = TimeSpan.FromSeconds(30));
        await ShowConfirm();
    }

    async Task ShowToasts()
    {
        void Stay(ToastConfig c)
        {
            c.Duration = TimeSpan.FromSeconds(30);
            c.QueueMode = ToastQueueMode.Stack;
        }
        await toaster.InfoAsync("New episodes every Friday", c => { Stay(c); c.Position = ToastPosition.Top; });
        await toaster.SuccessAsync("Downloaded in 4K HDR", Stay);
        await toaster.WarningAsync("Your subscription renews tomorrow", Stay);
    }

    async Task ShowConfirm()
    {
        var ok = await dialogs.Confirm("Resume Orbital?", "Pick up where you left off: season 1, episode 4, 32 minutes in.", "Resume", "Start Over");
        result.Text = ok ? "Resumed." : "Starting over.";
    }

    async Task ShowPrompt()
    {
        var answer = await dialogs.Prompt("Name this profile", "Everyone in the house gets their own Up Next.", "Profile name", "Save", "Cancel", "Living Room");
        result.Text = answer.Ok ? $"Saved \"{answer.Value}\"." : "Cancelled.";
    }

    async Task ShowSheet()
    {
        var choice = await dialogs.ActionSheet("Orbital", ["Play from Beginning", "Add to Up Next", "Download", "Remove from Library"], "Cancel", "Remove from Library");
        result.Text = choice == null ? "Cancelled." : $"Chose {choice}.";
    }

    async Task ShowSnackbar()
    {
        var closed = await toaster.SnackbarAsync("Episode 4 removed from Up Next", "Undo", c => c.Duration = TimeSpan.FromSeconds(30));
        result.Text = $"Snackbar closed: {closed}.";
    }

    async Task ShowLoadingSnackbar()
    {
        using var loading = await toaster.LoadingSnackbarAsync("Syncing your watchlist…");
        for (var i = 1; i <= 10; i++)
        {
            await Task.Delay(AdaptedDemo.Mode == "loading" ? 2000 : 300);
            loading.Progress = i / 10d;
        }
    }

    // IConfettiService: no anchor, so Shiny picks the page itself (over a modal too, with UseShinyTvControls)
    async Task ShowConfetti()
    {
        result.Text = "Confetti!";
        await confetti.FireAsync(ConfettiPreset.Fireworks);
    }

    // Confetti.Trigger="Tap" on a button: Select is its tap
    View TapConfetti()
    {
        var button = Theme.SecondaryButton("Confetti on Select");
        Confetti.SetTrigger(button, ConfettiTrigger.Tap);
        Confetti.SetPreset(button, ConfettiPreset.Burst);
        button.Clicked += (_, _) => result.Text = "Confetti from the button.";
        return button;
    }

    async Task ShowProgressLine()
    {
        using var run = progress.Start(c =>
        {
            c.Position = ProgressLinePosition.Top;
            c.LineHeight = 8;
        });
        for (var i = 1; i <= 10; i++)
        {
            await Task.Delay(AdaptedDemo.Mode == "progress" ? 1500 : 300);
            run.SetProgress(i / 10d);
        }
        result.Text = "Progress line done.";
    }

    async Task ShowOverlay()
    {
        overlay.IsShown = true;
        await Task.Delay(AdaptedDemo.Mode == "overlay" ? 30000 : 2500);
        overlay.IsShown = false;
    }
}
