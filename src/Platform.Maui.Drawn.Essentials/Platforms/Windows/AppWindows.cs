using System.Runtime.InteropServices;

namespace Microsoft.Maui.Essentials.Drawn.Windows;

/// <summary>
/// The app's UI thread and windows, without knowing the backend: every drawn Windows host runs its windows on the thread
/// that builds the app and installs its <see cref="SynchronizationContext"/> there first, so
/// <see cref="DrawnEssentialsHostBuilderExtensions.UseDrawnEssentials"/> (called from CreateMauiApp) captures both.
/// </summary>
static unsafe class AppWindows
{
	static SynchronizationContext? s_context;
	static int s_managedThreadId;
	static uint s_threadId;

	[ThreadStatic]
	static nint t_found;

	/// <summary>Remembers the calling thread, the one building the app, as the UI thread.</summary>
	public static void CaptureUiThread()
	{
		s_context = SynchronizationContext.Current;
		s_managedThreadId = Environment.CurrentManagedThreadId;
		s_threadId = EssentialsInterop.GetCurrentThreadId();
	}

	public static bool IsUiThread => Environment.CurrentManagedThreadId == s_managedThreadId;

	/// <summary>Runs <paramref name="action"/> on the UI thread, after the work already queued there.</summary>
	public static void Post(Action action)
	{
		if (s_context is { } context)
			context.Post(static state => ((Action)state!)(), action);
		else
			ThreadPool.QueueUserWorkItem(static state => state(), action, preferLocal: false);
	}

	/// <summary>
	/// The app's window in the foreground, else its first visible one; 0 before one has opened. Works from any thread:
	/// the windows are the UI thread's top-level ones.
	/// </summary>
	public static nint Handle
	{
		get
		{
			if (s_threadId == 0)
				return 0;
			var foreground = EssentialsInterop.GetForegroundWindow();
			if (foreground != 0 && EssentialsInterop.GetWindowThreadProcessId(foreground, null) == s_threadId)
				return foreground;
			t_found = 0;
			EssentialsInterop.EnumThreadWindows(s_threadId, &FindFirstWindow, 0);
			return t_found;
		}
	}

	/// <summary>The window to own a dialog (0: none).</summary>
	public static nint OwnerHandle => Handle;

	// A visible window no other window owns: an app window rather than a tooltip, popup or message-only window.
	[UnmanagedCallersOnly]
	static int FindFirstWindow(nint hwnd, nint param)
	{
		if (EssentialsInterop.IsWindowVisible(hwnd) == 0 || EssentialsInterop.GetWindow(hwnd, EssentialsInterop.GW_OWNER) != 0)
			return 1;
		t_found = hwnd;
		return 0;
	}

	/// <summary>Runs <paramref name="work"/> on the UI thread, after the message being handled now.</summary>
	public static Task<T> PostAsync<T>(Func<T> work)
	{
		var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
		Post(() =>
		{
			try
			{
				completion.TrySetResult(work());
			}
			catch (Exception ex)
			{
				completion.TrySetException(ex);
			}
		});
		return completion.Task;
	}

	/// <summary>Runs <paramref name="work"/> on the UI thread: at once when called there.</summary>
	public static Task<T> OnUiThreadAsync<T>(Func<T> work)
	{
		if (!IsUiThread)
			return PostAsync(work);
		try
		{
			return Task.FromResult(work());
		}
		catch (Exception ex)
		{
			return Task.FromException<T>(ex);
		}
	}
}
