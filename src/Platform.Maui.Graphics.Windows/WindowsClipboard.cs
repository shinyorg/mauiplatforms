using Microsoft.Maui.Platform.MauiGraphics.Windows.Interop;

namespace Microsoft.Maui.Platform.MauiGraphics.Windows;

/// <summary>The system clipboard's text (CF_UNICODETEXT), for text fields' copy and paste.</summary>
sealed class WindowsClipboard(nint owner) : IMgClipboard
{
	public Task<string?> GetTextAsync() => Task.FromResult(WindowsClipboardText.Get(owner));

	public Task SetTextAsync(string? text)
	{
		WindowsClipboardText.Set(owner, text);
		return Task.CompletedTask;
	}
}

/// <summary>
/// CF_UNICODETEXT through the Win32 clipboard. Another process can hold the clipboard open for a moment, so opening
/// retries briefly. The owner window must be a real one: with none, EmptyClipboard makes SetClipboardData fail.
/// </summary>
public static unsafe class WindowsClipboardText
{
	/// <summary>The clipboard's text, or null when it holds none (or can't be opened).</summary>
	public static string? Get(nint owner = 0)
	{
		if (!Open(owner == 0 ? WindowsPlatform.MessageWindow : owner))
			return null;
		try
		{
			if (User32.IsClipboardFormatAvailable(WinApi.CF_UNICODETEXT) == 0)
				return null;
			var handle = User32.GetClipboardData(WinApi.CF_UNICODETEXT);
			if (handle == 0)
				return null;
			var chars = (char*)Kernel32.GlobalLock(handle);
			if (chars is null)
				return null;
			try
			{
				// Up to the terminator, never past the allocation.
				var max = (int)Math.Min(int.MaxValue, (long)(Kernel32.GlobalSize(handle) / sizeof(char)));
				var length = new ReadOnlySpan<char>(chars, max).IndexOf('\0');
				return new string(chars, 0, length < 0 ? max : length);
			}
			finally
			{
				Kernel32.GlobalUnlock(handle);
			}
		}
		finally
		{
			User32.CloseClipboard();
		}
	}

	/// <summary>Whether the clipboard holds text.</summary>
	public static bool HasText => User32.IsClipboardFormatAvailable(WinApi.CF_UNICODETEXT) != 0;

	/// <summary>Replaces the clipboard's contents with <paramref name="text"/> (or empties it for null).</summary>
	public static bool Set(nint owner, string? text)
	{
		if (!Open(owner == 0 ? WindowsPlatform.MessageWindow : owner))
			return false;
		try
		{
			User32.EmptyClipboard();
			if (text is null)
				return true;
			var bytes = (nuint)((text.Length + 1) * sizeof(char));
			var handle = Kernel32.GlobalAlloc(WinApi.GMEM_MOVEABLE, bytes);
			if (handle == 0)
				return false;
			var chars = (char*)Kernel32.GlobalLock(handle);
			if (chars is null)
			{
				Kernel32.GlobalFree(handle);
				return false;
			}
			text.AsSpan().CopyTo(new Span<char>(chars, text.Length));
			chars[text.Length] = '\0';
			Kernel32.GlobalUnlock(handle);
			// The clipboard owns the memory once SetClipboardData succeeds.
			if (User32.SetClipboardData(WinApi.CF_UNICODETEXT, handle) != 0)
				return true;
			Kernel32.GlobalFree(handle);
			return false;
		}
		finally
		{
			User32.CloseClipboard();
		}
	}

	static bool Open(nint owner)
	{
		for (var attempt = 0; attempt < 10; attempt++)
		{
			if (User32.OpenClipboard(owner) != 0)
				return true;
			Thread.Sleep(10);
		}
		return false;
	}
}
