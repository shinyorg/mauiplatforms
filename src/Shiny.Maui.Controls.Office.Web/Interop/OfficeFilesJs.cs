using System.Runtime.InteropServices.JavaScript;
using Microsoft.Maui.Platform.Web;

namespace Shiny.Maui.Controls.Office.Web.Interop;

/// <summary>[JSImport] bindings for wwwroot/shiny-office-files.js.</summary>
internal static partial class OfficeFilesJs
{
	public const string Module = "shiny-office-files";

	/// <summary>Imports the module once. Static web assets serve it; nothing goes in index.html.</summary>
	public static Task EnsureLoadedAsync()
		=> WebAssets.ImportModuleAsync(Module, MauiWebAssets.ShinyOfficeFilesJs);

	/// <summary>Hands bytes to the module and returns their id, for <see cref="Save"/> and <see cref="OpenForPrint"/>.</summary>
	public static int Stage(byte[] bytes) => StageView(new ArraySegment<byte>(bytes));

	/// <summary>Copies a buffer parked by the module into managed memory.</summary>
	public static byte[] TakeBuffer(int id)
	{
		var bytes = new byte[BufferLength(id)];
		CopyBuffer(id, new ArraySegment<byte>(bytes));
		return bytes;
	}

	[JSImport("stage", Module)]
	private static partial int StageView([JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> view);

	[JSImport("bufferLength", Module)]
	private static partial int BufferLength(int id);

	[JSImport("copyBuffer", Module)]
	private static partial void CopyBuffer(int id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> view);

	[JSImport("pickOpen", Module)]
	public static partial Task<string?> PickOpen(string description, string mime, string extension);

	[JSImport("read", Module)]
	public static partial Task<int> Read(string id);

	[JSImport("save", Module)]
	public static partial Task<string?> Save(string? id, string name, string description, string mime, string extension, int bytesId);

	[JSImport("openForPrint", Module)]
	public static partial bool OpenForPrint(int bytesId, string name, string mime);

	[JSImport("touch", Module)]
	public static partial Task Touch(string id, string name, string app);

	[JSImport("recent", Module)]
	public static partial Task<string> Recent(string app);
}
