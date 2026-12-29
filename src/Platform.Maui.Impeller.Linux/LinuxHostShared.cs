// The names the Linux code shared with the Skia host (src/Shared/Linux) uses for this backend's types.
global using MediaPlatformI = Microsoft.Maui.Platform.Impeller.Media.IImpellerMediaPlatform;
global using MediaPlayerI = Microsoft.Maui.Platform.Impeller.Media.IImpellerMediaPlayer;
global using VideoFrameSourceI = Microsoft.Maui.Platform.Impeller.Media.IImpellerVideoFrameSource;
global using GpuFrameI = Microsoft.Maui.Platform.Impeller.Media.IImpellerGpuFrame;
global using MediaSourceT = Microsoft.Maui.Platform.Impeller.Media.ImpellerMediaSource;
global using MediaSourceKindT = Microsoft.Maui.Platform.Impeller.Media.ImpellerMediaSourceKind;
global using MediaEventT = Microsoft.Maui.Platform.Impeller.Media.ImpellerMediaEvent;
global using MediaEventKindT = Microsoft.Maui.Platform.Impeller.Media.ImpellerMediaEventKind;
global using MediaFeaturesT = Microsoft.Maui.Platform.Impeller.Media.ImpellerMediaFeatures;
global using CameraI = Microsoft.Maui.Platform.Impeller.Media.IImpellerCamera;
global using CameraSessionI = Microsoft.Maui.Platform.Impeller.Media.IImpellerCameraSession;
global using CameraDeviceT = Microsoft.Maui.Platform.Impeller.Media.ImpellerCameraDevice;
global using CameraRequestT = Microsoft.Maui.Platform.Impeller.Media.ImpellerCameraRequest;
global using CameraFacingT = Microsoft.Maui.Platform.Impeller.Media.ImpellerCameraFacing;
global using CameraControlsT = Microsoft.Maui.Platform.Impeller.Media.ImpellerCameraControls;
global using PhotoT = Microsoft.Maui.Platform.Impeller.Media.ImpellerPhoto;
global using LumaFrameT = Microsoft.Maui.Platform.Impeller.Media.ImpellerLumaFrame;
global using RecordingT = Microsoft.Maui.Platform.Impeller.Media.ImpellerRecording;
global using CameraFramesT = Microsoft.Maui.Platform.Impeller.Media.ImpellerCameraFrames;
global using FrameImageT = Microsoft.Maui.Platform.Impeller.RenderImage;
global using FrameSizeT = Microsoft.Maui.Platform.Impeller.RenderSizeI;
global using NativeViewI = Microsoft.Maui.Platform.Impeller.IImpellerNativeView;
global using NativeSnapshotI = Microsoft.Maui.Platform.Impeller.IImpellerNativeSnapshot;
global using WebViewI = Microsoft.Maui.Platform.Impeller.IImpellerWebView;
global using HybridWebViewI = Microsoft.Maui.Platform.Impeller.IImpellerHybridWebView;
global using DiagnosticsT = Microsoft.Maui.Platform.Impeller.ImpellerDiagnostics;


namespace Microsoft.Maui.Platform.LinuxHost;

static class LinuxHostIdentity
{
	/// <summary>Prefix of the GTypes this host registers (unique per backend, as GType names are per process).</summary>
	internal const string TypePrefix = "MauiImpeller";
}

partial class LinuxVideoSource
{
	private static partial Microsoft.Maui.Platform.Impeller.RenderImage? CreateImage(byte[] rgba, int width, int height)
		=> Microsoft.Maui.Platform.Impeller.RenderImage.FromPixels(width, height, rgba);
}

partial class LinuxCameraSession
{
	private static partial byte[]? EncodeJpeg(byte[] rgba, int width, int height, int quality)
		=> new Microsoft.Maui.Platform.Impeller.Linux.LinuxImageCodec().Encode(new Microsoft.Maui.Platform.Impeller.RenderBitmap(width, height, rgba), Microsoft.Maui.Platform.Impeller.RenderImageFormat.Jpeg, quality);
}
