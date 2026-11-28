using Microsoft.Maui.Platform.Web.Interop;

namespace Microsoft.Maui.Platform.Web;

/// <summary>
/// The browser's UI thread synchronization context, as the native platforms have one: async continuations and
/// <c>async void</c> failures are queued on the dispatcher. Without it, an exception from an <c>async void</c>
/// event handler is rethrown on the thread pool, and on WebAssembly that ends the .NET runtime for the whole page.
/// Here it is logged with its .NET stack and raised through <see cref="WebMauiApplication.UnhandledException"/>.
/// </summary>
internal sealed class WebSynchronizationContext : SynchronizationContext
{
	static readonly WebSynchronizationContext Instance = new();

	/// <summary>
	/// Makes this the current context. Called where the browser calls into .NET (DOM events, dispatched actions,
	/// timers): an async method restores the caller's context when it yields, so one set inside async startup code
	/// doesn't last.
	/// </summary>
	public static void Install()
	{
		if (Current != Instance)
			SetSynchronizationContext(Instance);
	}

	public override void Post(SendOrPostCallback d, object? state)
		=> Dom.Enqueue(WebTasks.Logged("Async continuation", () => d(state)));

	// There is one thread: run inline.
	public override void Send(SendOrPostCallback d, object? state) => d(state);

	public override SynchronizationContext CreateCopy() => this;
}
