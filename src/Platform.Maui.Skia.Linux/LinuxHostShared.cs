// The names the Linux code shared with the Impeller host (src/Shared/Linux) uses for this backend's types.
global using MediaPlatformI = Microsoft.Maui.Platform.Skia.Media.ISkiaMediaPlatform;
global using MediaPlayerI = Microsoft.Maui.Platform.Skia.Media.ISkiaMediaPlayer;
global using VideoFrameSourceI = Microsoft.Maui.Platform.Skia.Media.ISkiaVideoFrameSource;
global using GpuFrameI = Microsoft.Maui.Platform.Skia.Media.ISkiaGpuFrame;
global using MediaSourceT = Microsoft.Maui.Platform.Skia.Media.SkiaMediaSource;
global using MediaSourceKindT = Microsoft.Maui.Platform.Skia.Media.SkiaMediaSourceKind;
global using MediaEventT = Microsoft.Maui.Platform.Skia.Media.SkiaMediaEvent;
global using MediaEventKindT = Microsoft.Maui.Platform.Skia.Media.SkiaMediaEventKind;
global using MediaFeaturesT = Microsoft.Maui.Platform.Skia.Media.SkiaMediaFeatures;
global using CameraI = Microsoft.Maui.Platform.Skia.Media.ISkiaCamera;
global using CameraSessionI = Microsoft.Maui.Platform.Skia.Media.ISkiaCameraSession;
global using CameraDeviceT = Microsoft.Maui.Platform.Skia.Media.SkiaCameraDevice;
global using CameraRequestT = Microsoft.Maui.Platform.Skia.Media.SkiaCameraRequest;
global using CameraFacingT = Microsoft.Maui.Platform.Skia.Media.SkiaCameraFacing;
global using CameraControlsT = Microsoft.Maui.Platform.Skia.Media.SkiaCameraControls;
global using PhotoT = Microsoft.Maui.Platform.Skia.Media.SkiaPhoto;
global using LumaFrameT = Microsoft.Maui.Platform.Skia.Media.SkiaLumaFrame;
global using RecordingT = Microsoft.Maui.Platform.Skia.Media.SkiaRecording;
global using CameraFramesT = Microsoft.Maui.Platform.Skia.Media.SkiaCameraFrames;
global using FrameImageT = SkiaSharp.SKImage;
global using FrameSizeT = SkiaSharp.SKSizeI;
global using NativeViewI = Microsoft.Maui.Platform.Skia.ISkiaNativeView;
global using NativeSnapshotI = Microsoft.Maui.Platform.Skia.ISkiaNativeSnapshot;
global using WebViewI = Microsoft.Maui.Platform.Skia.ISkiaWebView;
global using HybridWebViewI = Microsoft.Maui.Platform.Skia.ISkiaHybridWebView;
global using DiagnosticsT = Microsoft.Maui.Platform.Skia.SkiaDiagnostics;

using SkiaSharp;

namespace Microsoft.Maui.Platform.LinuxHost;

static class LinuxHostIdentity
{
	/// <summary>Prefix of the GTypes this host registers (unique per backend, as GType names are per process).</summary>
	internal const string TypePrefix = "MauiSkia";
}

partial class LinuxVideoSource
{
	private static partial SKImage? CreateImage(byte[] rgba, int width, int height)
		=> SKImage.FromPixelCopy(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque), rgba, width * 4);
}

partial class LinuxCameraSession
{
	private static partial byte[]? EncodeJpeg(byte[] rgba, int width, int height, int quality)
	{
		using var image = SKImage.FromPixelCopy(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque), rgba, width * 4);
		using var data = image?.Encode(SKEncodedImageFormat.Jpeg, quality);
		return data?.ToArray();
	}
}
