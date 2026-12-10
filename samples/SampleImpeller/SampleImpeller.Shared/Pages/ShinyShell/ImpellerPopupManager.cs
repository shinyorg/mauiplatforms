using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Platform.Impeller;
using UXDivers.Popups;
using UXDivers.Popups.Maui;
using UXDivers.Popups.Services;

namespace SampleImpeller.Pages.ShinyShellDemo;

/// <summary>
/// Shows UXDivers popups on the Impeller backend. UXDivers.Popups.Maui has no build for it: its neutral library throws
/// PlatformNotSupportedException from the one platform piece, <see cref="INativePopupManager"/>. This replacement puts
/// the <see cref="PopupPage"/> (a full-window ContentView that draws its own backdrop and card) in the window's
/// overlay layer. Everything else (the popup stack, animations, the Shiny dialogs built on it) runs unchanged, and it
/// installs through UXDivers' public API only: no private members, no reflection.
/// </summary>
public sealed class ImpellerPopupManager : INativePopupManager
{
	/// <summary>Swaps the Impeller popup manager in. Call after <c>UseUXDiversPopups()</c>.</summary>
	public static void Install()
		=> PopupServiceCore.Instance.Initialize(new ImpellerPopupManager(), new Dispatcher(), new BindingContextStrategy());

	sealed record Shown(PopupPage Popup, ImpellerViewOverlay Overlay);

	public Task<object> ShowNativeViewAsync(IPopupPage popupPage)
	{
		if (popupPage is not PopupPage popup)
			throw new ArgumentException("The popup does not inherit from PopupPage", nameof(popupPage));

		var window = Application.Current?.Windows.FirstOrDefault()
			?? throw new InvalidOperationException("There is no window to show the popup in");
		var context = window.Handler?.MauiContext
			?? throw new InvalidOperationException("The window has no handler yet");
		var root = window.Handler.PlatformView as ImpellerRoot
			?? throw new InvalidOperationException("The window isn't drawn by the Impeller backend");

		popup.Parent = window;
		var overlay = ImpellerViewOverlay.Show(root, popup, context, isModal: !popup.BackgroundInputTransparent);
		overlay.CardView = popup.ActualContent;
		overlay.BackdropTapped += (_, _) => _ = OnBackgroundTapped(popup);
		return Task.FromResult<object>(new Shown(popup, overlay));
	}

	public Task CloseNativeViewAsync(object nativePopup)
	{
		if (nativePopup is Shown shown)
		{
			shown.Overlay.Close();
			shown.Popup.Handler?.DisconnectHandler();
			shown.Popup.Parent = null;
		}
		return Task.CompletedTask;
	}

	/// <summary>
	/// What UXDivers does on a backdrop tap, through its public API: run the command, then close when
	/// CloseWhenBackgroundIsClicked. (PopupBackgroundClicked can only be raised from inside UXDivers.)
	/// </summary>
	static async Task OnBackgroundTapped(PopupPage popup)
	{
		try
		{
			if (popup.BackgroundClickedCommand?.CanExecute(popup.BackgroundClickedCommandParameter) == true)
				popup.BackgroundClickedCommand.Execute(popup.BackgroundClickedCommandParameter);
			if (popup.CloseWhenBackgroundIsClicked)
				await IPopupService.Current.PopAsync(popup);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine(ex);
		}
	}

	/// <summary>Runs popup work on the UI thread, through MAUI's dispatcher.</summary>
	sealed class Dispatcher : IUIThreadDispatcher
	{
		static IDispatcher Ui => Application.Current?.Dispatcher
			?? Microsoft.Maui.Dispatching.Dispatcher.GetForCurrentThread()
			?? throw new InvalidOperationException("No UI dispatcher.");

		public bool Dispatch(Action action) => Ui.Dispatch(action);

		public bool Dispatch(Func<Task> action) => Ui.Dispatch(() => _ = action());

		public Task DispatchAsync(Func<Task> action) => Ui.DispatchAsync(action);

		public Task<T> DispatchAsync<T>(Func<T> action) => Ui.DispatchAsync(action);

		public Task<T> DispatchAsync<T>(Func<Task<T>> action) => Ui.DispatchAsync(action);
	}

	/// <summary>Assigns a popup's view model as its BindingContext and hands it navigation parameters.</summary>
	sealed class BindingContextStrategy : IViewModelAssignmentStrategy
	{
		public bool SupportsViewModelAssignment => true;

		public bool HasViewModel(IPopupPage popupPage) => popupPage is BindableObject { BindingContext: not null };

		public bool TryAssignViewModel(IPopupPage popupPage, object viewModel)
		{
			if (popupPage is not BindableObject bindable)
				return false;
			bindable.BindingContext = viewModel;
			return true;
		}

		public Task SetParameters(IPopupPage popupPage, IReadOnlyDictionary<string, object?> parameters)
		{
			if (popupPage is BindableObject { BindingContext: IQueryAttributable target })
				target.ApplyQueryAttributes(parameters.ToDictionary(p => p.Key, p => p.Value!));
			return Task.CompletedTask;
		}
	}
}
