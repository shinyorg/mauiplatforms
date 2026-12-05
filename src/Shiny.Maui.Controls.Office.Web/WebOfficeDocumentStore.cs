using System.Text.Json;
using System.Text.Json.Serialization;
using Shiny.Controls.Office.Shell;
using Shiny.Maui.Controls.Office.Web.Interop;

namespace Shiny.Maui.Controls.Office.Web;

/// <summary>
/// The Office editors' File menu in the browser: the browser's own open and save dialogs where it has
/// them, a file input and downloads where it doesn't.
/// </summary>
/// <remarks>
/// <para>
/// A port of <c>Shiny.Blazor.Controls.Office</c>'s <c>BrowserOfficeDocumentStore</c>, with the same script.
/// On Chromium browsers (the File System Access API) Browse is the system open dialog, Save writes back
/// over the file it was opened from, Save As and Export are the system save dialog, and the recent list
/// reopens files after a reload (the browser asks once per session before touching a file again).
/// </para>
/// <para>
/// On Safari and Firefox Browse is a file input and every save is a download; files opened or saved
/// there stay in the recent list only for the life of the page. Print opens the PDF in a new tab, or
/// downloads it if a popup blocker refuses the tab.
/// </para>
/// <para>
/// <see cref="MauiOfficeDocumentStore"/>, the default on other heads, would keep every file in the
/// browser's in-memory file system, where it is gone on reload and can't be reached from outside.
/// </para>
/// </remarks>
public sealed class WebOfficeDocumentStore : IOfficeDocumentStore
{
	const string Location = "This browser";

	/// <inheritdoc />
	public async Task<OfficeDocumentRef?> PickOpenAsync(OfficeApp app, CancellationToken cancellationToken = default)
	{
		await OfficeFilesJs.EnsureLoadedAsync();
		var format = OfficeAppInfo.For(app).NativeFormat;
		return Parse(await OfficeFilesJs.PickOpen(format.Name, format.MimeType, format.Extension));
	}

	/// <inheritdoc />
	public async Task<Stream> OpenReadAsync(OfficeDocumentRef document, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(document);
		await OfficeFilesJs.EnsureLoadedAsync();

		var bytes = OfficeFilesJs.TakeBuffer(await OfficeFilesJs.Read(document.Id));
		if (AppForName(document.Name) is { } app)
			await OfficeFilesJs.Touch(document.Id, document.Name, app.ToString());

		return new MemoryStream(bytes, writable: false);
	}

	/// <inheritdoc />
	public async Task<OfficeDocumentRef?> SaveAsync(OfficeDocumentRef? target, OfficeSaveRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		await OfficeFilesJs.EnsureLoadedAsync();

		var bytes = await request.ToBytesAsync(cancellationToken);
		var format = request.Format;

		if (request.Action == OfficeFileAction.Print)
		{
			OfficeFilesJs.OpenForPrint(OfficeFilesJs.Stage(bytes), request.FileName, format.MimeType);
			return null;
		}

		var json = await OfficeFilesJs.Save(target?.Id, request.FileName, format.Name, format.MimeType, format.Extension, OfficeFilesJs.Stage(bytes));
		if (Parse(json) is not { } written)
			return null;

		if (format.IsNative)
			await OfficeFilesJs.Touch(written.Id, written.Name, request.App.ToString());

		return written;
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<OfficeRecentFile>> GetRecentAsync(OfficeApp app, CancellationToken cancellationToken = default)
	{
		await OfficeFilesJs.EnsureLoadedAsync();
		var json = await OfficeFilesJs.Recent(app.ToString());
		var entries = JsonSerializer.Deserialize(json, WebOfficeFilesJsonContext.Default.ListWebRecentFile) ?? [];

		return entries
			.Select(x => new OfficeRecentFile(x.Name, Location, x.LastOpened)
			{
				App = app,
				Document = new OfficeDocumentRef(x.Id, x.Name) { Location = Location }
			})
			.ToList();
	}

	static OfficeDocumentRef? Parse(string? json)
	{
		if (string.IsNullOrEmpty(json))
			return null;

		var file = JsonSerializer.Deserialize(json, WebOfficeFilesJsonContext.Default.WebPickedFile);
		return file is null ? null : new OfficeDocumentRef(file.Id, file.Name) { Location = Location };
	}

	static OfficeApp? AppForName(string name)
		=> Enum.GetValues<OfficeApp>()
			.Where(app => name.EndsWith(OfficeAppInfo.For(app).NativeFormat.Extension, StringComparison.OrdinalIgnoreCase))
			.Select(app => (OfficeApp?)app)
			.FirstOrDefault();
}

sealed class WebPickedFile
{
	public string Id { get; set; } = string.Empty;
	public string Name { get; set; } = string.Empty;
}

sealed class WebRecentFile
{
	public string Id { get; set; } = string.Empty;
	public string Name { get; set; } = string.Empty;
	public DateTimeOffset LastOpened { get; set; }
}

// Results cross from JS as JSON strings; a source-generated context keeps the DTOs' members through trimming.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WebPickedFile))]
[JsonSerializable(typeof(List<WebRecentFile>))]
partial class WebOfficeFilesJsonContext : JsonSerializerContext;
