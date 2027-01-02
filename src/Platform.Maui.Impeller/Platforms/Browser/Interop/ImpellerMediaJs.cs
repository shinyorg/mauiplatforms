using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.Maui.Platform.Impeller.Web.Media;

namespace Microsoft.Maui.Platform.Impeller.Web.Interop;

/// <summary>[JSImport] bindings for wwwroot/maui-impeller-media.js, imported on first use (see <see cref="EnsureLoadedAsync"/>).</summary>
[SupportedOSPlatform("browser")]
internal static partial class ImpellerMediaJs
{
	public const string Module = "maui-impeller-media";

	static Task? s_loading;

	public static bool IsLoaded { get; private set; }

	/// <summary>Imports the module (once) and connects its callbacks.</summary>
	public static Task EnsureLoadedAsync() => s_loading ??= LoadAsync();

	static async Task LoadAsync()
	{
		var baseUri = JSHost.GlobalThis.GetPropertyAsJSObject("document")?.GetPropertyAsString("baseURI") ?? "/";
		await JSHost.ImportAsync(Module, new Uri(new Uri(baseUri), ImpellerWebJs.ContentPath + "maui-impeller-media.js" + WebModuleVersion.Query).ToString());
		await Init(JSHost.DotnetInstance);
		IsLoaded = true;
	}

	[JSImport("init", Module)]
	private static partial Task Init(JSObject dotnetApi);

	[JSImport("createPlayer", Module)]
	public static partial int CreatePlayer();

	[JSImport("disposePlayer", Module)]
	public static partial void DisposePlayer(int id);

	[JSImport("setSource", Module)]
	public static partial void SetSource(int id, string? url);

	[JSImport("setBytesSource", Module)]
	public static partial void SetBytesSource(int id, [JSMarshalAs<JSType.MemoryView>] Span<byte> bytes, string? mime);

	[JSImport("play", Module)]
	public static partial void Play(int id);

	[JSImport("pause", Module)]
	public static partial void Pause(int id);

	[JSImport("stop", Module)]
	public static partial void Stop(int id);

	[JSImport("seek", Module)]
	public static partial void Seek(int id, double seconds);

	[JSImport("currentTime", Module)]
	public static partial double CurrentTime(int id);

	[JSImport("videoWidth", Module)]
	public static partial int VideoWidth(int id);

	[JSImport("videoHeight", Module)]
	public static partial int VideoHeight(int id);

	[JSImport("setVolume", Module)]
	public static partial void SetVolume(int id, double volume);

	[JSImport("setMuted", Module)]
	public static partial void SetMuted(int id, bool muted);

	[JSImport("setRate", Module)]
	public static partial void SetRate(int id, double rate);

	[JSImport("setLoop", Module)]
	public static partial void SetLoop(int id, bool loop);

	[JSImport("frameToDawn", Module)]
	public static partial int FrameToDawn(int id);

	[JSImport("frameToGl", Module)]
	public static partial int FrameToGl(int id);

	[JSImport("frameWidth", Module)]
	public static partial int FrameWidth(int id);

	[JSImport("frameHeight", Module)]
	public static partial int FrameHeight(int id);

	[JSImport("frameToPixels", Module)]
	public static partial bool FrameToPixels(int id, [JSMarshalAs<JSType.MemoryView>] Span<byte> pixels, int width, int height);

	[JSImport("placeVideo", Module)]
	public static partial void PlaceVideo(int id, double x, double y, double width, double height, bool visible, double clipX, double clipY, double clipWidth, double clipHeight, string fit, bool mirror);

	[JSImport("supportsPictureInPicture", Module)]
	public static partial bool SupportsPictureInPicture();

	[JSImport("enterPictureInPicture", Module)]
	public static partial Task<bool> EnterPictureInPicture(int id);

	[JSImport("exitPictureInPicture", Module)]
	public static partial Task ExitPictureInPicture(int id);

	[JSImport("setKeepScreenOn", Module)]
	public static partial void SetKeepScreenOn(int id, bool on);

	[JSImport("supportsMediaSession", Module)]
	public static partial bool SupportsMediaSession();

	[JSImport("setMediaSession", Module)]
	public static partial void SetMediaSession(int id, bool enabled, string? title, string? artist, string? album, string? artwork);

	[JSImport("cameraPermission", Module)]
	public static partial Task<bool> CameraPermission(bool audio);

	[JSImport("cameraList", Module)]
	public static partial Task<string> CameraList();

	[JSImport("cameraOpen", Module)]
	public static partial Task<string> CameraOpen(string? deviceId, string? facingMode);

	[JSImport("cameraLuma", Module)]
	public static partial bool CameraLuma(int id, [JSMarshalAs<JSType.MemoryView>] Span<byte> luminance, int width, int height);

	[JSImport("cameraZoom", Module)]
	public static partial Task CameraZoom(int id, double zoom);

	[JSImport("cameraTorch", Module)]
	public static partial Task CameraTorch(int id, bool on);

	[JSImport("cameraCapture", Module)]
	public static partial Task<string> CameraCapture(int id, double quality);

	[JSImport("recordStart", Module)]
	public static partial Task RecordStart(int id, bool audio);

	[JSImport("recordStop", Module)]
	public static partial Task<string> RecordStop(int id);

	[JSImport("takeBuffer", Module)]
	public static partial void TakeBuffer(int id, [JSMarshalAs<JSType.MemoryView>] Span<byte> bytes);

	/// <summary>A buffer the module kept (a photo, a recording), copied out.</summary>
	public static byte[] TakeBuffer(int id, int length)
	{
		var bytes = new byte[length];
		TakeBuffer(id, bytes);
		return bytes;
	}
}

/// <summary>Callbacks from wwwroot/maui-impeller-media.js.</summary>
[SupportedOSPlatform("browser")]
public static partial class ImpellerMediaExports
{
	/// <summary>One callback for every player event: kinds 0..14 are ImpellerMediaEventKind, 100 a new frame, 101 readability.</summary>
	[JSExport]
	public static void OnMediaEvent(int id, int kind, double value, string? text)
	{
		try
		{
			WebMediaPlayer.Dispatch(id, kind, value, text);
		}
		catch (Exception ex)
		{
			ImpellerDiagnostics.ReportUnhandled("media event", ex);
		}
	}
}
