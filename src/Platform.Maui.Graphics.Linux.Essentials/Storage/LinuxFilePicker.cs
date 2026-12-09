// Adapted from dotnet/maui-labs (platforms/Linux.Gtk4/src/Linux.Gtk4.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.MauiGraphics.Linux.Storage;

public class LinuxFilePicker : IFilePicker
{
	public async Task<FileResult?> PickAsync(PickOptions? options)
	{
		var results = await PickInternalAsync(false, options);
		return results?.FirstOrDefault();
	}

#if NET11_0_OR_GREATER
	public async Task<IEnumerable<FileResult>?> PickMultipleAsync(PickOptions? options)
	{
		return await PickInternalAsync(true, options) ?? Enumerable.Empty<FileResult>();
	}
#else
	public async Task<IEnumerable<FileResult?>> PickMultipleAsync(PickOptions? options)
	{
		return await PickInternalAsync(true, options) ?? Enumerable.Empty<FileResult?>();
	}
#endif

	private async Task<List<FileResult>?> PickInternalAsync(bool multiple, PickOptions? options)
	{
		var dialog = Gtk.FileDialog.New();
		dialog.SetTitle(options?.PickerTitle ?? "Select file");
		dialog.SetModal(true);

		if (options?.FileTypes is not null)
		{
			var filterList = Gio.ListStore.New(Gtk.FileFilter.GetGType());
			var filter = Gtk.FileFilter.New();
			foreach (var ft in options.FileTypes.Value.Select(t => t.Trim()).Where(t => !string.IsNullOrWhiteSpace(t)))
			{
				var normalized = ft;
				if (!normalized.StartsWith(".", StringComparison.Ordinal))
					normalized = $".{normalized}";
				filter.AddPattern($"*{normalized}");
				filter.AddSuffix(normalized.TrimStart('.'));
			}
			filterList.Append(filter);
			dialog.SetFilters(filterList);
		}

		var window = GetActiveWindow();
		if (window is null)
			return null;

		try
		{
			if (!multiple)
			{
				var file = await dialog.OpenAsync(window);
				var path = file?.GetPath();
				return path is not null ? new List<FileResult> { new FileResult(path) } : null;
			}

			var files = await dialog.OpenMultipleAsync(window);
			if (files is null) return new List<FileResult>();
			var results = new List<FileResult>();
			for (uint i = 0; i < files.GetNItems(); i++)
			{
				if (files.GetObject(i) is Gio.File file && file.GetPath() is { } path)
					results.Add(new FileResult(path));
			}
			return results;
		}
		catch (OperationCanceledException)
		{
			return null;
		}
		catch (GLib.GException ex) when (ex.Message.Contains("dismissed", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
	}

	private static Gtk.Window? GetActiveWindow()
	{
		if (Gtk.Application.GetDefault() is Gtk.Application app && app.GetActiveWindow() is Gtk.Window activeWindow)
			return activeWindow;

		var toplevels = Gtk.Window.GetToplevels();
		for (uint i = 0; i < toplevels.GetNItems(); i++)
		{
			if (toplevels.GetObject(i) is Gtk.Window window)
				return window;
		}

		return null;
	}
}
