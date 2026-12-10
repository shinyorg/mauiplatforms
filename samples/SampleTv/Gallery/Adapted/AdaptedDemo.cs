using Shiny.Maui.Controls.TvOS;

namespace Sample.Gallery.Adapted;

/// <summary>Shared pieces of the adapted-controls demos.</summary>
static class AdaptedDemo
{
    /// <summary>What SAMPLETV_FOCUS asked a demo to show (headless snapshots pick a state with it).</summary>
    public static string Mode => Environment.GetEnvironmentVariable("SAMPLETV_FOCUS") ?? string.Empty;

    public static View Header(string eyebrow, string title, string body) => new VerticalStackLayout
    {
        Spacing = 8,
        Children =
        {
            Theme.Eyebrow(eyebrow, Theme.Violet),
            Theme.Title(title),
            Theme.Body(body),
        },
    };

    public static Label Section(string text) => new()
    {
        Text = text,
        FontSize = 30,
        FontAttributes = FontAttributes.Bold,
        TextColor = Theme.TextPrimary,
        Margin = new Thickness(0, 8, 0, 0),
    };

    public static Button Action(string text, Func<Task> run)
    {
        var button = Theme.SecondaryButton(text);
        button.Clicked += async (_, _) => await run();
        return button;
    }

    /// <summary>Runs <paramref name="run"/> once the page is on screen.</summary>
    public static void OnShown(Page page, int delayMs, Func<Task> run)
    {
        var done = false;
        page.Loaded += async (_, _) =>
        {
            if (done)
                return;
            done = true;
            await Task.Delay(delayMs);
            try
            {
                await run();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Adapted] {ex}");
            }
        };
    }

    /// <summary>Puts the remote's focus on <paramref name="view"/> once the page has settled.</summary>
    public static void FocusOnShown(Page page, VisualElement view, int delayMs = 600) =>
        OnShown(page, delayMs, () =>
        {
            TvFocus.Focus(view);
            return Task.CompletedTask;
        });

    public static T Service<T>() where T : class =>
        IPlatformApplication.Current!.Services.GetRequiredService<T>();
}
