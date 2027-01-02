using Microsoft.Maui.Platform.Win32;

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
