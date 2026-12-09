// Adapted from dotnet/maui-labs (platforms/Linux.Gtk4/src/Linux.Gtk4.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using System.Diagnostics;
using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Essentials.MauiGraphics.Linux.AppModel;

public class LinuxBrowser : IBrowser
{
	public async Task<bool> OpenAsync(Uri uri, BrowserLaunchOptions options)
	{
		ArgumentNullException.ThrowIfNull(uri);
		try
		{
			var psi = new ProcessStartInfo("xdg-open")
			{
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			psi.ArgumentList.Add(uri.AbsoluteUri);

			using var process = Process.Start(psi);
			return await Task.FromResult(process is not null);
		}
		catch
		{
			return false;
		}
	}
}
