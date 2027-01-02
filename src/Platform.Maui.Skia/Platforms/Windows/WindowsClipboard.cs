using Microsoft.Maui.Platform.Win32;

namespace Microsoft.Maui.Platform.Skia.Windows;

/// <summary>The system clipboard's text (CF_UNICODETEXT), for text fields' copy and paste.</summary>
sealed class WindowsClipboard(nint owner) : ISkiaClipboard
{
	public Task<string?> GetTextAsync() => Task.FromResult(WindowsClipboardText.Get(owner));

	public Task SetTextAsync(string? text)
	{
		WindowsClipboardText.Set(owner, text);
		return Task.CompletedTask;
	}
}
