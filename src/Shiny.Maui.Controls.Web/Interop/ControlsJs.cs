using System.Runtime.InteropServices.JavaScript;
using Microsoft.Maui.Platform.Web;

namespace Shiny.Maui.Controls.Web.Interop;

/// <summary>[JSImport] bindings for wwwroot/shiny-controls-web.js.</summary>
internal static partial class ControlsJs
{
	public const string Module = "shiny-controls-web";

	static Task? loading;

	/// <summary>Imports the module once. Static web assets serve it; nothing goes in index.html.</summary>
	public static Task EnsureLoadedAsync()
		=> loading ??= WebAssets.ImportModuleAsync(Module, MauiWebAssets.ShinyControlsWebJs);

	[JSImport("listenKeys", Module)]
	public static partial void ListenKeys(
		[JSMarshalAs<JSType.Function<JSType.String, JSType.String, JSType.Number, JSType.Boolean>>] Func<string, string, int, bool> callback);

	[JSImport("stopKeys", Module)]
	public static partial void StopKeys();

	[JSImport("listenDrop", Module)]
	public static partial void ListenDrop(
		[JSMarshalAs<JSType.Function<JSType.String, JSType.Number, JSType.Number>>] Action<string, double, double> callback,
		[JSMarshalAs<JSType.Function<JSType.Boolean>>] Func<bool> accept);

	[JSImport("takeDroppedFiles", Module)]
	public static partial string TakeDroppedFiles();

	[JSImport("stopDrop", Module)]
	public static partial void StopDrop();

	[JSImport("readFile", Module)]
	public static partial Task<int> ReadFile(int id);

	[JSImport("copyFile", Module)]
	public static partial void CopyFile(int id, [JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> view);

	/// <summary>Reads a dropped file's bytes into managed memory.</summary>
	public static async Task<byte[]> ReadFileBytes(int id)
	{
		var bytes = new byte[await ReadFile(id)];
		CopyFile(id, new ArraySegment<byte>(bytes));
		return bytes;
	}
}
