using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// Shows DisplayAlert, DisplayActionSheet and DisplayPromptAsync as HTML &lt;dialog&gt; elements, through MAUI's
/// public backend convention (as the drawn backends do): keyed delegates in the app's services that MAUI's
/// AlertManager calls instead of a platform dialog. No reflection, nothing internal: it can't fail at startup.
/// </summary>
public static class WebAlertManager
{
	/// <summary>The service keys MAUI's AlertManager looks the dialog delegates up by.</summary>
	public const string AlertKey = "Microsoft.Maui.Controls.DisplayAlert";
	public const string ActionSheetKey = "Microsoft.Maui.Controls.DisplayActionSheet";
	public const string PromptKey = "Microsoft.Maui.Controls.DisplayPrompt";

	public static void Register(IServiceCollection services)
	{
		services.AddKeyedSingleton<Func<Page, AlertArguments, Task<bool>>>(AlertKey, static (_, _) => static (_, alert) => ShowAlert(alert));
		services.AddKeyedSingleton<Func<Page, ActionSheetArguments, Task<string>>>(ActionSheetKey, static (_, _) => static (_, sheet) => ShowActionSheet(sheet));
		services.AddKeyedSingleton<Func<Page, PromptArguments, Task<string>>>(PromptKey, static (_, _) => static (_, prompt) => ShowPrompt(prompt));
	}

	static Task<bool> ShowAlert(AlertArguments args)
		=> Dom.ShowAlert(args.Title, args.Message, args.Accept, args.Cancel);

	static async Task<string> ShowActionSheet(ActionSheetArguments args)
	{
		var buttons = args.Buttons?.Where(b => b is not null).ToArray() ?? [];
		return (await Dom.ShowActionSheet(args.Title, args.Cancel, args.Destruction, buttons))!;
	}

	static async Task<string> ShowPrompt(PromptArguments args)
	{
		var inputMode = args.Keyboard == Keyboard.Numeric ? "decimal"
			: args.Keyboard == Keyboard.Telephone ? "tel"
			: args.Keyboard == Keyboard.Email ? "email"
			: args.Keyboard == Keyboard.Url ? "url"
			: null;
		return (await Dom.ShowPrompt(args.Title, args.Message, args.Accept, args.Cancel,
			args.Placeholder, args.InitialValue, args.MaxLength, inputMode))!;
	}
}
