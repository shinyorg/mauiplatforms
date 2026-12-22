namespace Sample.Gallery.Pages;

/// <summary>Modal pages: one, nested ones, and a NavigationPage presented modally. Menu closes the top modal.</summary>
public class ModalDemoPage : ContentPage
{
    readonly Label _status = Theme.Body("");

    public ModalDemoPage()
    {
        Background = Theme.PageBackground;
        var open = Theme.PrimaryButton("Open a modal");
        open.AutomationId = "open-modal";
        open.Clicked += async (_, _) => await Navigation.PushModalAsync(new ModalSheet(1));
        var openNav = Theme.SecondaryButton("Open a modal NavigationPage");
        openNav.Clicked += async (_, _) => await Navigation.PushModalAsync(new NavigationPage(new ModalNavRoot()) { BackgroundColor = Theme.Background });

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.6),
            Spacing = 28,
            Children =
            {
                Theme.Eyebrow("Platform.Maui.TvOS", Theme.Cyan),
                Theme.Title("Modal pages"),
                Theme.Body("A modal covers the window and keeps the focus inside it. Menu closes the top modal and the focus returns to the button that opened it."),
                new HorizontalStackLayout { Spacing = 30, Children = { open, openNav } },
                _status,
            },
        };

        Appearing += (_, _) => UpdateStatus();
    }

    void UpdateStatus()
    {
        var depth = Navigation.ModalStack.Count;
        _status.Text = $"Modals open: {depth}";
        Console.WriteLine($"[pages] modal depth {depth}");
    }
}

/// <summary>A modal that can open another on top of itself or close itself.</summary>
public class ModalSheet : ContentPage
{
    public ModalSheet(int level)
    {
        BackgroundColor = level % 2 == 1 ? Theme.Surface : Theme.SurfaceRaised;
        var deeper = Theme.PrimaryButton("Open another modal");
        deeper.Clicked += async (_, _) => await Navigation.PushModalAsync(new ModalSheet(level + 1));
        var close = Theme.SecondaryButton("Close (PopModalAsync)");
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();

        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.6),
            Spacing = 28,
            Children =
            {
                Theme.Eyebrow($"Modal {level}", Theme.Violet),
                Theme.Title(level == 1 ? "A modal page" : $"Modal on top of modal {level - 1}"),
                Theme.Body("Press Menu, or Close, to go back to what was underneath."),
                new HorizontalStackLayout { Spacing = 30, Children = { deeper, close } },
            },
        };
        Appearing += (_, _) => Console.WriteLine($"[pages] modal {level} appearing");
        Disappearing += (_, _) => Console.WriteLine($"[pages] modal {level} disappearing");
    }
}

/// <summary>The root of a NavigationPage shown modally: Menu goes back a page first, then closes the modal.</summary>
public class ModalNavRoot : ContentPage
{
    public ModalNavRoot(int depth = 0)
    {
        Background = Theme.PageBackground;
        var push = Theme.PrimaryButton("Push a page");
        push.Clicked += async (_, _) => await Navigation.PushAsync(new ModalNavRoot(depth + 1));
        Content = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, Theme.Gutter * 0.6),
            Spacing = 28,
            Children =
            {
                Theme.Eyebrow("Modal NavigationPage", Theme.Amber),
                Theme.Title(depth == 0 ? "The modal's first page" : $"Pushed page {depth}"),
                Theme.Body("Menu goes back a page; on the first page it closes the modal."),
                new HorizontalStackLayout { Children = { push } },
            },
        };
    }
}
