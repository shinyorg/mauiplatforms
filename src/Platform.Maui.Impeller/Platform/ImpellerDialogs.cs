using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Text;

namespace Microsoft.Maui.Platform.Impeller;

/// <summary>
/// DisplayAlert, DisplayActionSheet and DisplayPromptAsync drawn as dialogs in the window's overlay layer, through
/// MAUI's public backend convention: keyed delegates MAUI's AlertManager calls instead of a platform dialog.
/// </summary>
public static class ImpellerAlertManager
{
	public const string AlertKey = "Microsoft.Maui.Controls.DisplayAlert";
	public const string ActionSheetKey = "Microsoft.Maui.Controls.DisplayActionSheet";
	public const string PromptKey = "Microsoft.Maui.Controls.DisplayPrompt";

	public static void Register(IServiceCollection services)
	{
		services.AddKeyedSingleton<Func<Page, AlertArguments, Task<bool>>>(AlertKey, static (_, _) => ShowAlert);
		services.AddKeyedSingleton<Func<Page, ActionSheetArguments, Task<string>>>(ActionSheetKey, static (_, _) => ShowActionSheet);
		services.AddKeyedSingleton<Func<Page, PromptArguments, Task<string>>>(PromptKey, static (_, _) => ShowPrompt);
	}

	static ImpellerRoot? RootOf(Page page)
		=> page.Window?.Handler?.PlatformView as ImpellerRoot
			?? ImpellerMauiApplication.Current.ActiveWindow?.Handler?.PlatformView as ImpellerRoot;

	static Task<bool> ShowAlert(Page page, AlertArguments alert)
	{
		if (RootOf(page) is not { } root)
			return Task.FromResult(false);
		var completion = new TaskCompletionSource<bool>();
		var buttons = new List<(string, bool)>();
		if (!string.IsNullOrEmpty(alert.Cancel))
			buttons.Add((alert.Cancel, false));
		if (!string.IsNullOrEmpty(alert.Accept))
			buttons.Add((alert.Accept, true));
		ImpellerDialog.Show(root, alert.Title, alert.Message, buttons, null, result => completion.TrySetResult(result is true));
		return completion.Task;
	}

	static Task<string> ShowActionSheet(Page page, ActionSheetArguments sheet)
	{
		if (RootOf(page) is not { } root)
			return Task.FromResult<string>(null!);
		var completion = new TaskCompletionSource<string>();
		var actions = new List<(string, string)>();
		if (!string.IsNullOrEmpty(sheet.Destruction))
			actions.Add((sheet.Destruction, sheet.Destruction));
		actions.AddRange((sheet.Buttons ?? []).Where(b => b is not null).Select(b => (b!, b!)));
		var cancel = new List<(string, bool)>();
		if (!string.IsNullOrEmpty(sheet.Cancel))
			cancel.Add((sheet.Cancel, false));
		ImpellerDialog.Show(root, sheet.Title, null, cancel, actions, result => completion.TrySetResult(result as string ?? sheet.Cancel!));
		return completion.Task;
	}

	static Task<string> ShowPrompt(Page page, PromptArguments prompt)
	{
		if (RootOf(page) is not { } root)
			return Task.FromResult<string>(null!);
		var completion = new TaskCompletionSource<string>();
		ImpellerDialog.ShowPrompt(root, prompt, text => completion.TrySetResult(text!));
		return completion.Task;
	}
}

/// <summary>A modal dialog in the overlay layer: title, message, an optional list of actions or a text field, and buttons.</summary>
public sealed class ImpellerDialog : ImpellerOverlay
{
	const double MaxWidth = 400;
	const double PaddingSize = 24;
	readonly ImpellerLabelView? _title;
	readonly ImpellerLabelView? _message;
	readonly List<ImpellerButtonView> _actions = new();
	readonly List<ImpellerButtonView> _buttons = new();
	readonly ImpellerTextBoxView? _field;
	readonly Action<object?> _complete;
	readonly object? _cancelResult;
	Rect _card;
	bool _done;
	readonly string? _semanticTitle;

	protected internal override string? SemanticText => _semanticTitle;

	ImpellerDialog(string? title, string? message, IReadOnlyList<(string Text, object? Result)> buttons, IReadOnlyList<(string Text, object? Result)>? actions, ImpellerTextBoxView? field, Action<object?> complete)
	{
		_complete = complete;
		// A modal dialog named by its title (or message), confining assistive technology while it is up.
		Semantics.Role = ImpellerSemanticRole.Dialog;
		_semanticTitle = !string.IsNullOrEmpty(title) ? title : message;
		var theme = ImpellerTheme.Current;
		if (!string.IsNullOrEmpty(title))
		{
			_title = new ImpellerLabelView();
			_title.SetText(title, new TextStyle { FontSize = 20, FontWeight = 600, Color = theme.OnSurface });
			Add(_title);
		}
		if (!string.IsNullOrEmpty(message))
		{
			_message = new ImpellerLabelView();
			_message.SetText(message, new TextStyle { FontSize = 14, Color = theme.OnSurfaceMuted });
			Add(_message);
		}
		foreach (var (text, result) in actions ?? [])
			_actions.Add(AddButton(text, result, list: true));
		if (field is not null)
		{
			_field = field;
			Add(field);
		}
		foreach (var (text, result) in buttons)
			_buttons.Add(AddButton(text, result, list: false));
		_cancelResult = buttons.FirstOrDefault(b => b.Result is false or null).Result;
	}

	ImpellerButtonView AddButton(string text, object? result, bool list)
	{
		var button = new ImpellerButtonView
		{
			Text = text,
			// Text buttons: no fill, the accent color for the label.
			Background = new SolidPaint(Colors.Transparent),
			TextColor = list ? null : FromSK(ImpellerTheme.Current.Primary),
			Padding = list ? new Thickness(PaddingSize, 10) : new Thickness(12, 8),
		};
		button.Clicked += (_, _) => Close(result);
		Add(button);
		return button;
	}

	static Color FromSK(RenderColor c) => Color.FromRgba(c.Red, c.Green, c.Blue, c.Alpha);

	public static void Show(ImpellerRoot root, string? title, string? message, IReadOnlyList<(string Text, bool Result)> buttons, IReadOnlyList<(string Text, string Result)>? actions, Action<object?> complete)
	{
		var dialog = new ImpellerDialog(title, message,
			buttons.Select(b => (b.Text, (object?)b.Result)).ToList(),
			actions?.Select(a => (a.Text, (object?)a.Result)).ToList(),
			null, complete);
		root.ShowOverlay(dialog);
		root.Focus(dialog._buttons.LastOrDefault() ?? dialog._actions.FirstOrDefault());
	}

	public static void ShowPrompt(ImpellerRoot root, PromptArguments prompt, Action<string?> complete)
	{
		var field = new ImpellerTextBoxView
		{
			Text = prompt.InitialValue ?? "",
			Placeholder = prompt.Placeholder ?? "",
			MaxLength = prompt.MaxLength,
			Keyboard = prompt.Keyboard,
		};
		var buttons = new List<(string, object?)>();
		if (!string.IsNullOrEmpty(prompt.Cancel))
			buttons.Add((prompt.Cancel, null));
		if (!string.IsNullOrEmpty(prompt.Accept))
			buttons.Add((prompt.Accept, true));
		ImpellerDialog? dialog = null;
		dialog = new ImpellerDialog(prompt.Title, prompt.Message, buttons, null, field, result => complete(result is true ? field.Text : null));
		field.Completed += (_, _) => dialog.Close(true);
		root.ShowOverlay(dialog);
		root.Focus(field);
		field.CursorPosition = field.Text.Length;
	}

	void Close(object? result)
	{
		if (_done)
			return;
		_done = true;
		Root?.HideOverlay(this);
		_complete(result);
	}

	public override bool DismissOnEscape()
	{
		Close(_cancelResult);
		return true;
	}

	public override void Layout(Size windowSize)
	{
		Frame = new Rect(0, 0, windowSize.Width, windowSize.Height);
		// The scrim covers the whole window; the card is centered in the part clear of the status bar and home indicator.
		var safe = SafeBounds(windowSize);
		var width = Math.Min(MaxWidth, safe.Width - 32);
		var inner = width - 2 * PaddingSize;
		var y = PaddingSize;

		void Place(ImpellerView view, double x, double w, double gap)
		{
			var size = view.Measure(w, double.PositiveInfinity);
			view.Frame = new Rect(x, y, w, size.Height);
			y += size.Height + gap;
		}

		if (_title is not null)
			Place(_title, PaddingSize, inner, 12);
		if (_message is not null)
			Place(_message, PaddingSize, inner, 16);
		if (_actions.Count > 0)
		{
			y -= 8;
			foreach (var action in _actions)
				Place(action, 0, width, 0);
			y += 8;
		}
		if (_field is not null)
			Place(_field, PaddingSize, inner, 16);

		// Buttons sit at the bottom right, in a row.
		var buttonHeight = _buttons.Count == 0 ? 0 : _buttons.Max(b => b.Measure(inner, double.PositiveInfinity).Height);
		var x = width - PaddingSize + 12;
		foreach (var button in Enumerable.Reverse(_buttons))
		{
			var size = button.Measure(inner, double.PositiveInfinity);
			x -= size.Width;
			button.Frame = new Rect(x, y, size.Width, buttonHeight);
			x -= 8;
		}
		var height = y + buttonHeight + (buttonHeight > 0 ? 16 : PaddingSize - 16);

		_card = new Rect(safe.X + (safe.Width - width) / 2, safe.Y + Math.Max(16, (safe.Height - height) / 2), width, height);
		// The children are laid out relative to the card.
		foreach (var child in Children)
			child.Frame = child.Frame.Offset(_card.X, _card.Y);
	}

	protected override bool HitTestSelf(Point point) => true;

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		var theme = ImpellerTheme.Current;
		var scrim = new RenderPaint { Color = theme.Scrim };
		canvas.DrawRect(Bounds.ToRenderRect(), scrim);
		var shadow = new RenderPaint { IsAntialias = true, Color = RenderColors.Transparent, ImageFilter = RenderImageFilter.CreateDropShadowOnly(0, 8, 16, 16, new RenderColor(0, 0, 0, 0x50)) };
		var card = ImpellerPaints.RoundRect(_card, 24);
		canvas.DrawRoundRect(card, shadow);
		var fill = new RenderPaint { IsAntialias = true, Color = theme.Surface };
		canvas.DrawRoundRect(card, fill);
	}
}
