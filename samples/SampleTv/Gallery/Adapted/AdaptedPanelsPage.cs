using Shiny.Maui.Controls;
using Shiny.Maui.Controls.FloatingPanel;
using FloatingPanelView = Shiny.Maui.Controls.FloatingPanel.FloatingPanel;
using Shiny.Maui.Controls.Flyout;

namespace Sample.Gallery.Adapted;

/// <summary>
/// Shiny's panels on Apple TV: a side flyout, a floating panel (bottom sheet) and a walkthrough tour. Each opens from
/// a button, keeps the focus while it is up and closes with Menu.
/// </summary>
public class AdaptedPanelsPage : ShinyContentPage
{
    public AdaptedPanelsPage()
    {
        Background = Theme.PageBackground;
        var status = Theme.Caption("Open a panel");

        // ── floating panel ────────────────────────────────────────────────
        var sheet = new FloatingPanelView
        {
            Position = FloatingPanelPosition.Bottom,
            HasBackdrop = true,
            CloseOnBackdropTap = true,
            PanelCornerRadius = 32,
            PanelBackgroundColor = Theme.SurfaceRaised,
            Detents = new System.Collections.ObjectModel.ObservableCollection<DetentValue> { new(0.45) },
            PanelContent = new VerticalStackLayout
            {
                Padding = new Thickness(Theme.Gutter, 30),
                Spacing = 20,
                Children =
                {
                    Theme.Title("Orbital"),
                    Theme.Body("Season 1 · 8 episodes · 4K HDR"),
                    new HorizontalStackLayout
                    {
                        Spacing = 24,
                        Children =
                        {
                            AdaptedDemo.Action("Play", () => { status.Text = "Sheet: play"; return Task.CompletedTask; }),
                            AdaptedDemo.Action("Add to Up Next", () => { status.Text = "Sheet: up next"; return Task.CompletedTask; }),
                        },
                    },
                },
            },
        };
        Panels.Add(sheet);

        // ── flyout ────────────────────────────────────────────────────────
        var menuItems = new VerticalStackLayout { Spacing = 16, Padding = new Thickness(48, 60) };
        var flyoutPanel = new FlyoutPanel
        {
            Side = FlyoutSide.Start,
            State = FlyoutPanelState.Hidden,
            CollapsedState = FlyoutPanelState.Hidden,
            Presentation = FlyoutPresentation.Overlay,
            ExpandedWidth = 460,
            PanelBackgroundColor = Theme.Surface,
            HasScrim = true,
            CloseOnScrimTap = true,
            PanelContent = menuItems,
        };
        foreach (var name in new[] { "Home", "Movies", "TV Shows", "Settings" })
        {
            var item = Theme.SecondaryButton(name);
            item.Clicked += (_, _) =>
            {
                status.Text = $"Flyout: {name}";
                flyoutPanel.State = FlyoutPanelState.Hidden;
            };
            menuItems.Children.Add(item);
        }

        // ── walkthrough ───────────────────────────────────────────────────
        var openSheet = AdaptedDemo.Action("Open sheet", () => { sheet.IsOpen = true; return Task.CompletedTask; });
        var openFlyout = AdaptedDemo.Action("Open flyout", () => { flyoutPanel.State = FlyoutPanelState.Expanded; return Task.CompletedTask; });
        var startTour = Theme.PrimaryButton("Start tour");

        var tour = new Walkthrough
        {
            UseOverlay = true,
            Steps =
            {
                new WalkthroughStep { Title = "Welcome to Shiny TV", Text = "A quick look at what's here." },
                new WalkthroughStep { Target = openSheet, Title = "Details", Text = "Opens a sheet over the page.", Placement = TooltipPlacement.Bottom },
                new WalkthroughStep { Target = openFlyout, Title = "Menu", Text = "The side menu slides in from the left.", Placement = TooltipPlacement.Bottom },
            },
        };
        tour.Ended += (_, e) => status.Text = $"Tour ended: {e.Reason}";
        startTour.Clicked += (_, _) => tour.Start();

        var page = new VerticalStackLayout
        {
            Padding = new Thickness(Theme.Gutter, 60),
            Spacing = 28,
            Children =
            {
                AdaptedDemo.Header("SHINY ON APPLE TV", "Panels & tours", "Select opens a panel; Menu closes it and puts the focus back."),
                new HorizontalStackLayout { Spacing = 30, Children = { startTour, openSheet, openFlyout } },
                status,
            },
        };

        PageContent = new FlyoutView
        {
            Start = flyoutPanel,
            Content = new Grid { Children = { page, tour } },
        };

        AdaptedDemo.FocusOnShown(this, startTour);
        switch (AdaptedDemo.Mode)
        {
            case "sheet":
                AdaptedDemo.OnShown(this, 900, () => { sheet.IsOpen = true; return Task.CompletedTask; });
                break;
            case "flyout":
                AdaptedDemo.OnShown(this, 900, () => { flyoutPanel.State = FlyoutPanelState.Expanded; return Task.CompletedTask; });
                break;
            case "tour":
                AdaptedDemo.OnShown(this, 900, () => { tour.Start(); return Task.CompletedTask; });
                break;
        }
    }
}
