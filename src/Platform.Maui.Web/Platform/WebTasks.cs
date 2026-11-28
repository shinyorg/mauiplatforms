namespace Microsoft.Maui.Platform.Web;

internal static class WebTasks
{
	/// <summary>
	/// Observes a task started from a DOM event. Failures are written to the browser console
	/// instead of being lost, since there is no caller to rethrow to.
	/// </summary>
	/// <summary>
	/// Wraps a callback the browser runs (dispatcher queue, timer, animation frame, async continuation) so an
	/// exception is logged with its .NET stack and raised through <see cref="WebMauiApplication.UnhandledException"/>.
	/// It is not rethrown: on WebAssembly an unhandled exception ends the .NET runtime, which leaves the page dead
	/// with no way to recover short of a reload, so the app keeps running instead.
	/// </summary>
	public static Action Logged(string context, Action action) => () =>
	{
		WebSynchronizationContext.Install();
		try
		{
			action();
		}
		catch (Exception ex)
		{
			WebMauiApplication.ReportUnhandledException(context, ex);
		}
	};

	public static async void FireAndForget(this Task task, string context)
	{
		try
		{
			await task;
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-web] {context} failed: {ex}");
		}
	}
}
