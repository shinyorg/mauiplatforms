using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>How a page comes on screen or leaves it.</summary>
internal enum WebPageTransitionKind
{
	/// <summary>A page pushed on a NavigationPage or Shell section slides in from the trailing edge.</summary>
	Push,

	/// <summary>A popped page slides out to the trailing edge, revealing the page below it.</summary>
	Pop,

	/// <summary>A full-window modal slides up from the bottom.</summary>
	ModalPush,

	/// <summary>A full-window modal slides down out of the window.</summary>
	ModalPop,

	/// <summary>A dialog modal's backdrop fades in while its panel rises into place.</summary>
	DialogPush,

	/// <summary>A dialog modal fades out.</summary>
	DialogPop,
}

/// <summary>
/// One animated page change: the incoming and outgoing pages' elements animate together (maui-web.js
/// <c>pageTransition</c>), then <c>finished</c> runs (detaching the outgoing page, reporting the navigation as done).
/// </summary>
/// <remarks>
/// A host runs one transition at a time. A navigation that arrives while one is running calls <see cref="Finish"/>
/// first, which ends the animations at once and runs <c>finished</c> right away, so the pages are in their final
/// places before the next change starts and no page is left behind in the DOM. Unanimated changes, and every change
/// while the user prefers reduced motion, finish immediately.
/// </remarks>
internal sealed class WebPageTransition
{
	readonly WebPageTransitionKind _kind;
	readonly WebElement? _incoming;
	readonly WebElement? _outgoing;
	readonly Action? _finished;
	readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
	bool _ended;

	WebPageTransition(WebPageTransitionKind kind, WebElement? incoming, WebElement? outgoing, Action? finished)
	{
		_kind = kind;
		_incoming = incoming;
		_outgoing = outgoing;
		_finished = finished;
	}

	/// <summary>Completes once the transition has finished, however it ended.</summary>
	public Task Completion => _completion.Task;

	/// <summary>Whether the transition is still animating.</summary>
	public bool IsRunning => !_ended;

	/// <summary>
	/// Animates <paramref name="incoming"/> in and <paramref name="outgoing"/> out (both already in the DOM), then runs
	/// <paramref name="finished"/>. When not animated, <paramref name="finished"/> runs before this returns, and the
	/// result is null.
	/// </summary>
	public static WebPageTransition? Start(WebPageTransitionKind kind, WebElement? incoming, WebElement? outgoing, bool animated, Action? finished)
	{
		if (!animated || (incoming is null && outgoing is null) || !OperatingSystem.IsBrowser() || Dom.PrefersReducedMotion())
		{
			finished?.Invoke();
			return null;
		}

		var transition = new WebPageTransition(kind, incoming, outgoing, finished);
		transition.Run();
		return transition;
	}

	async void Run()
	{
		try
		{
			await Dom.PageTransition(KindName(_kind), _incoming?.Js, _outgoing?.Js);
		}
		catch (Exception ex)
		{
			Dom.Log($"Page transition failed: {ex.Message}");
		}

		WebSynchronizationContext.Install();
		try
		{
			Finish();
		}
		catch (Exception ex)
		{
			WebMauiApplication.ReportUnhandledException("Page transition", ex);
		}
	}

	/// <summary>
	/// Ends the transition now if it is still running: the animations stop with the pages in their final places, and
	/// the finishing work runs. Does nothing once it has ended.
	/// </summary>
	public void Finish()
	{
		if (_ended)
			return;
		_ended = true;
		// The DOM is put right before the finishing work runs: that work may start the next navigation, which can
		// animate the same elements again.
		Dom.EndPageTransition(_incoming?.Js, _outgoing?.Js);
		try
		{
			_finished?.Invoke();
		}
		finally
		{
			_completion.TrySetResult();
		}
	}

	static string KindName(WebPageTransitionKind kind) => kind switch
	{
		WebPageTransitionKind.Push => "push",
		WebPageTransitionKind.Pop => "pop",
		WebPageTransitionKind.ModalPush => "modal-push",
		WebPageTransitionKind.ModalPop => "modal-pop",
		WebPageTransitionKind.DialogPush => "dialog-push",
		_ => "dialog-pop",
	};
}
