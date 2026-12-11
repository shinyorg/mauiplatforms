using CoreFoundation;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Shiny.Maui.Controls.Dialogs;

namespace Shiny.Maui.Controls.TvOS;

/// <summary>
/// Shiny's <see cref="IDialogService"/> card in the tvOS alert style: a frosted panel in the middle of the screen with
/// 10-foot type and full-width system buttons stacked under the message (white when focused). The focus is trapped in
/// the dialog while it is up, lands on the default button, and Menu cancels (or, for an alert, acknowledges).
/// </summary>
/// <remarks>
/// <c>UseShinyTvControls()</c> sets it as <see cref="DialogOptions.ContentTemplate"/> unless the app set its own
/// template; it binds to Shiny's <see cref="DialogContext"/> like any custom template.
/// </remarks>
public class TvDialogCard : ContentView
{
    /// <summary>The template <c>UseShinyTvControls()</c> hands Shiny's dialogs.</summary>
    public static DataTemplate Template { get; } = new(() => new TvDialogCard());

    readonly VerticalStackLayout stack;
    IDisposable? trap;
    Element? host;

    public TvDialogCard()
    {
        var tv = TvTheme.Current;
        stack = new VerticalStackLayout { Spacing = 20 };

        WidthRequest = 820;
        HorizontalOptions = LayoutOptions.Center;
        VerticalOptions = LayoutOptions.Center;
        Content = new FrostedGlassView
        {
            CornerRadius = 36,
            TintColor = tv.SurfaceRaised,
            TintOpacity = 0.55,
            GlassContent = new ContentView { Padding = new Thickness(64, 56, 64, 48), Content = stack },
        };

        // the card is in its dialog (card -> grid -> dialog) only once the dialog is on the page
        Loaded += (_, _) => WatchHost();
    }

    // Shiny docks an action sheet full-width at the bottom (under the thumb on a phone); tvOS centres its action
    // sheets like its alerts, so the card stays centred whatever Shiny asks for
    protected override void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(VerticalOptions) && VerticalOptions.Alignment != LayoutAlignment.Center)
            VerticalOptions = LayoutOptions.Center;
        else if (propertyName == nameof(HorizontalOptions) && HorizontalOptions.Alignment != LayoutAlignment.Center)
            HorizontalOptions = LayoutOptions.Center;
    }

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();
        Build(BindingContext as DialogContext);
    }

    void Build(DialogContext? context)
    {
        stack.Children.Clear();
        if (context == null)
            return;

        var tv = TvTheme.Current;
        if (!string.IsNullOrEmpty(context.Title))
        {
            stack.Add(new Label
            {
                Text = context.Title,
                FontSize = tv.SubtitleSize,
                FontAttributes = FontAttributes.Bold,
                TextColor = tv.TextPrimary,
                HorizontalTextAlignment = TextAlignment.Center,
            });
        }
        if (!string.IsNullOrEmpty(context.Message))
        {
            stack.Add(new Label
            {
                Text = context.Message,
                FontSize = tv.BodySize,
                TextColor = tv.TextSecondary,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12),
            });
        }

        if (context.IsPrompt)
        {
            var entry = new Entry
            {
                Placeholder = context.Placeholder,
                FontSize = tv.BodySize,
                ReturnType = ReturnType.Done,
                Margin = new Thickness(0, 0, 0, 12),
            };
            entry.SetBinding(Entry.TextProperty, static (DialogContext c) => c.PromptValue, BindingMode.TwoWay);
            stack.Add(entry);
        }

        var buttons = new VerticalStackLayout { Spacing = 16, HorizontalOptions = LayoutOptions.Center, WidthRequest = 560 };
        if (context.IsActionSheet)
        {
            foreach (var option in context.Actions)
            {
                var destructive = string.Equals(option, context.DestructiveAction, StringComparison.Ordinal);
                buttons.Add(ActionButton(option, context.SelectCommand, option, destructive ? tv.Live : null));
            }
        }
        else
        {
            buttons.Add(ActionButton(context.OkText, context.ConfirmCommand, null, null));
        }
        if (context.HasCancel)
            buttons.Add(ActionButton(context.CancelText!, context.CancelCommand, null, null));
        stack.Add(buttons);

        SemanticProperties.SetDescription(this, string.IsNullOrEmpty(context.Title) ? context.Message : context.Title);
    }

    static Button ActionButton(string text, System.Windows.Input.ICommand command, object? parameter, Color? textColor)
    {
        // no background: the system platter that turns white with dark text under the focus
        var button = new Button
        {
            Text = text,
            FontSize = TvTheme.Current.BodySize,
            FontAttributes = FontAttributes.Bold,
            CornerRadius = 16,
            Padding = new Thickness(32, 18),
            Command = command,
            CommandParameter = parameter,
            HorizontalOptions = LayoutOptions.Fill,
        };
        if (textColor != null)
            button.TextColor = textColor;
        return button;
    }

    // Shiny's DialogView hosts this card (card -> grid -> dialog); the trap covers the whole dialog, and ends when the
    // dialog leaves the page
    void WatchHost()
    {
        var dialog = Parent?.Parent as VisualElement;
        if (dialog == host)
            return;

        if (host != null)
            host.ParentChanged -= OnHostParentChanged;
        host = dialog;
        if (host != null)
            host.ParentChanged += OnHostParentChanged;
        UpdateTrap();
    }

    void OnHostParentChanged(object? sender, EventArgs e) => UpdateTrap();

    void UpdateTrap()
    {
        var dialog = host as VisualElement;
        if (dialog?.Parent == null)
        {
            trap?.Dispose();
            trap = null;
            return;
        }
        if (trap != null)
            return;

        // the dialog is added to the page before its native view exists
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            if (trap != null || dialog.Parent == null || dialog.Handler == null)
                return;
            trap = TvFocusTrap.Activate(dialog, OnMenu);
        });
    }

    bool OnMenu()
    {
        if (BindingContext is not DialogContext context)
            return false;
        var command = context.HasCancel || context.IsActionSheet ? context.CancelCommand : context.ConfirmCommand;
        command.Execute(null);
        return true;
    }
}
