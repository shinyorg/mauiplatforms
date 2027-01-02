// Compiled into each drawn backend's Windows host (Platform.Maui.Skia, .Impeller and .Graphics, in their
// net11.0-windows builds) and into Platform.Maui.Drawn.Essentials' net11.0-windows build, as an internal type.
using System.Runtime.InteropServices;

namespace Microsoft.Maui.Platform.Win32;

/// <summary>
/// CF_UNICODETEXT through the Win32 clipboard. Another process can hold the clipboard open for a moment, so opening
/// retries briefly. Setting needs a real owner window: with none, EmptyClipboard makes SetClipboardData fail.
/// </summary>
static unsafe partial class WindowsClipboardText
{
	const uint CF_UNICODETEXT = 13;
	const uint GMEM_MOVEABLE = 0x0002;

	/// <summary>The clipboard's text, or null when it holds none (or can't be opened).</summary>
	public static string? Get(nint owner)
	{
		if (!Open(owner))
			return null;
		try
		{
			if (IsClipboardFormatAvailable(CF_UNICODETEXT) == 0)
				return null;
			var handle = GetClipboardData(CF_UNICODETEXT);
			if (handle == 0)
				return null;
			var chars = (char*)GlobalLock(handle);
			if (chars is null)
				return null;
			try
			{
				// Up to the terminator, never past the allocation.
				var max = (int)Math.Min(int.MaxValue, (long)(GlobalSize(handle) / sizeof(char)));
				var length = new ReadOnlySpan<char>(chars, max).IndexOf('\0');
				return new string(chars, 0, length < 0 ? max : length);
			}
			finally
			{
				GlobalUnlock(handle);
			}
		}
		finally
		{
			CloseClipboard();
		}
	}

	/// <summary>Whether the clipboard holds text.</summary>
	public static bool HasText => IsClipboardFormatAvailable(CF_UNICODETEXT) != 0;

	/// <summary>Replaces the clipboard's contents with <paramref name="text"/> (or empties it for null).</summary>
	public static bool Set(nint owner, string? text)
	{
		if (!Open(owner))
			return false;
		try
		{
			EmptyClipboard();
			if (text is null)
				return true;
			var bytes = (nuint)((text.Length + 1) * sizeof(char));
			var handle = GlobalAlloc(GMEM_MOVEABLE, bytes);
			if (handle == 0)
				return false;
			var chars = (char*)GlobalLock(handle);
			if (chars is null)
			{
				GlobalFree(handle);
				return false;
			}
			text.AsSpan().CopyTo(new Span<char>(chars, text.Length));
			chars[text.Length] = '\0';
			GlobalUnlock(handle);
			// The clipboard owns the memory once SetClipboardData succeeds.
			if (SetClipboardData(CF_UNICODETEXT, handle) != 0)
				return true;
			GlobalFree(handle);
			return false;
		}
		finally
		{
			CloseClipboard();
		}
	}

	static bool Open(nint owner)
	{
		for (var attempt = 0; attempt < 10; attempt++)
		{
			if (OpenClipboard(owner) != 0)
				return true;
			Thread.Sleep(10);
		}
		return false;
	}

	[LibraryImport("user32.dll")]
	private static partial int OpenClipboard(nint owner);

	[LibraryImport("user32.dll")]
	private static partial int CloseClipboard();

	[LibraryImport("user32.dll")]
	private static partial int EmptyClipboard();

	[LibraryImport("user32.dll")]
	private static partial nint GetClipboardData(uint format);

	[LibraryImport("user32.dll")]
	private static partial nint SetClipboardData(uint format, nint data);

	[LibraryImport("user32.dll")]
	private static partial int IsClipboardFormatAvailable(uint format);

	[LibraryImport("kernel32.dll")]
	private static partial nint GlobalAlloc(uint flags, nuint bytes);

	[LibraryImport("kernel32.dll")]
	private static partial nint GlobalFree(nint memory);

	[LibraryImport("kernel32.dll")]
	private static partial void* GlobalLock(nint memory);

	[LibraryImport("kernel32.dll")]
	private static partial int GlobalUnlock(nint memory);

	[LibraryImport("kernel32.dll")]
	private static partial nuint GlobalSize(nint memory);
}
