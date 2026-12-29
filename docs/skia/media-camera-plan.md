# MediaElement and CameraView on the Skia backend: plan

Status: **M0 (S1, S3 partly, S5), M1, M2 and most of M3 are done on the web; M4 and most of M5 are done on macOS,
and MediaElement, VideoText and CameraView run on iOS through the same shared AVFoundation code; on Android,
MediaElement and VideoText play through `MediaPlayer` and CameraView runs on Camera2, both into a GL external texture;
on Linux, MediaElement, VideoText and CameraView run on GStreamer (an RGBA `appsink`, CPU frames; see
[linux.md](linux.md)); M6's frame analysis (barcodes) runs on every host** (see [Progress](#progress-2026-12-07),
[Apple hosts](#apple-hosts-macos-and-ios-2026-12-07), [Android host](#android-host-2026-12-07-mediaelement-and-videotext),
[Android camera](#android-camera-and-frame-analysis-2026-12-07) and [Frame analysis](#frame-analysis-and-barcodes-every-host-2026-12-07)
for what was built, spike results, deviations and what remains). Scope: the Shiny `MediaElement` / `MediaSurface` / `VideoText` (package
`Shiny.Maui.Controls.MediaElement` 3.1.1) and `CameraView` (`Shiny.Maui.Controls.Camera` 3.1.1, with the
`Shiny.Maui.Controls.Analysis[.Barcode]` add-ons) on `Platform.Maui.Skia`: web, macOS, iOS, Android and Linux
through the same seams; Windows later.

## Progress (2026-12-07)

### What works (verified in Chrome 2026-12-07, `samples/SampleSkia/SampleSkia.Web`)

| Item | How it was verified |
|---|---|
| **S1 go: `<video>` → Graphite on WebGPU.** `copyExternalImageToTexture` into a per-player `rgba8unorm` texture (`COPY_DST\|TEXTURE_BINDING\|RENDER_ATTACHMENT\|COPY_SRC`), `module.WebGPU.importJsTexture`, `SKGraphiteBackendTexture.CreateDawn` + `SKImage.FromTexture(recorder, …, Rgba8888, Premul)` inside `WebGpuRenderer.Render` | Console logs `[maui-skia] video: Dawn texture`; the MediaElement page shows the flower clip with the drawn transport bar over it, playing, scrolling (clipped by the ScrollView) and in the fullscreen modal |
| WebGL2 importer (`texImage2D(video)` into a texture registered in Emscripten's `GL.textures`, `GRBackendTexture(GRGlTextureInfo(TEXTURE_2D, id, RGBA8))`, `GRSurfaceOrigin.TopLeft`, `ResetContext()` before wrapping) | `?maui-skia-backend=webgl`: logs `video: Gl texture`; VideoText page correct |
| CPU importer (OffscreenCanvas `drawImage` at the node's device-pixel size, clamped to the video size, `getImageData` → `SKImage.FromPixelCopy`) | `?maui-skia-backend=raster`: logs `video: CPU pixels`; VideoText page correct |
| Frame pacing: `requestVideoFrameCallback` → `OnMediaEvent(id, 100)` → `FrameAvailable` → `Invalidate()`; copies happen only when a frame was presented (`dirty`) | 89 presented / 102 drawn frames in 3 s for the 30 fps clip; paused video causes no redraws |
| **S3 (part): CORS fallback.** Cross-origin sources open with `crossOrigin="anonymous"`; a load error reopens without it, flags the source unreadable and `SkiaVideoView` shows the `<video>` itself over the canvas (placed, clipped to scrolling ancestors, hidden when covered) | Sintel (`media.w3.org`, no CORS headers) logs `video falls back to an overlay`, plays in the overlay, follows scrolling; the drawn transport bar is underneath it as documented |
| S3 (part): a parked 1×1 `opacity:0` `<video>` keeps decoding and firing `requestVideoFrameCallback` in Chrome | All of the above; Safari not tested |
| **S5: redraw cost.** Managed time per `requestAnimationFrame` (Debug, interpreted, DPR 2, 1792 px wide window): MediaElement page playing 2.4 ms avg / 5.5 ms max; VideoText page with three playing videos plus a marquee 2.5 ms avg / 5.7 ms max at 120 fps (WebGPU). Raster renderer, same VideoText page: 45 ms/frame (22 fps) | JS instrumentation of `requestAnimationFrame` in the page. **No dirty-region work needed for M2 on GPU renderers**; the CPU renderer is slow as expected (cap still to do) |
| MediaElement: Uri/Resource/File sources, play/pause/stop/seek, volume/mute/rate/loop, aspect, state + events, buffered progress, video size, transport bar, fullscreen modal re-targeting the same player, Media Session + wake lock (ported, not exercised), PiP (ported, **not tested**) | MediaElement gallery page; player elements are disposed when the page goes (0 `<video>` left after navigating away) |
| VideoText: overlay (DstOut) and mask (DstIn) modes drawn with the backend's fonts, auto-fit and line pitch from `VideoTextLayout`, marquee, muted autoplay with the audible-autoplay retry | VideoText gallery page on all three renderers |
| **CameraView (M3, web):** start/stop (`IsActive`, generation counter), `Facing`/`CameraId` restart, device list, preview as a texture through the same pump, mirroring of front/unknown-facing cameras (preview only), `ScaleMode`, `ShowPreview`, zoom/torch where the track exposes them, colour effects + the built-in colour filters as one `SKColorFilter.CreateColorMatrix` (Shiny's matrices are 0..1-offset row-major, the same as Skia's), JPEG stills with the matrix baked in and `ICaptureEffect`s applied, `MediaRecorder` recordings written to the wasm FS | Camera permission was **not** granted in the browser used for testing (it prompts; not clicked through). Verified instead with `getUserMedia`/`enumerateDevices` replaced from DevTools by a `canvas.captureStream()` test pattern: preview mirrored and cropped, Sepia applied live, photo shows Sepia and is unmirrored, a 3 s recording round-trips into a MediaElement. A real camera remains to be checked |
| Trimmed Release publish (`-c Release`, the command in the task) | No IL errors; only the existing UXDivers IL2104 warnings. The trimmed app plays the MediaElement page (the `UnsafeAccessor`s survive trimming) |
| macOS / iOS heads | See [Apple hosts](#apple-hosts-macos-and-ios-2026-12-07) |

### What was added or changed

- Core (`src/Platform.Maui.Skia`, additive): `Media/SkiaGpuFrame.cs` (`SkiaExternalTextureKind`,
  `SkiaExternalTexture`, `ISkiaGpuFrame`, `SkiaGpuFrame.Current/Enter`), `Media/ISkiaVideoFrameSource.cs`,
  `Media/SkiaVideoView.cs` (+ `ISkiaVideoOverlay`, `SkiaVideoAspect`), `Media/ISkiaMediaPlatform.cs` (player and
  camera seams and DTOs). One bug fix outside `Media/`: `GraphicsViewHandler` read `PlatformView` in its pointer
  release handler, which throws when the press disconnected the handler (MediaElement's exit-fullscreen glyph button);
  it now uses the event's sender.
- Web host: `WebGpuRenderer`/`WebGlRenderer` implement `ISkiaGpuFrame`; `Media/WebMediaPlayer.cs` (`WebMediaPlatform`,
  `WebMediaPlayer`, `WebVideoSource`, `WebVideoOverlay`), `Media/WebCamera.cs`, `Interop/SkiaMediaJs.cs`,
  `wwwroot/maui-skia-media.js` (lazy, imported on first player/camera), four accessor exports in `maui-skia-web.js`,
  `ISkiaMediaPlatform` registered in `UseMauiAppSkiaWeb`, and `?maui-skia-backend=webgpu|webgl|raster` to force a
  renderer for testing.
- `src/Shiny.Maui.Controls.MediaElement.Skia` (new): `SkiaMediaPlayerBackend`, `SkiaMediaSurfaceHandler`,
  `SkiaVideoTextHandler`/`SkiaVideoTextNode`, `UseShinyMediaElementSkia()`.
- `src/Shiny.Maui.Controls.Camera.Skia` (new): `SkiaCameraViewHandler`, `UseShinyCameraSkia()`.
- Sample: `Pages/Shiny/MediaElementPage.cs`, `Pages/Shiny/CameraPage.cs`, `Pages/Shiny/Media/VideoTextPage.*` (ported
  from SampleWeb, text adjusted only), gallery entries, package/project references, registration in `MauiProgram`.
- macOS host props: the three packages added to `SkiaPortablePackage`.

### Deviations from the plan above (and why)

1. **Overlay placement is duplicated in `SkiaVideoView`**, not extracted from `SkiaNativeViewHost`: another agent is
   working in the core, so core changes stay additive. Extract a shared helper later.
2. `ISkiaVideoFrameSource` gained `ReadableChanged` (so the node switches to/from the overlay without polling), and
   `ISkiaVideoOverlay` lets the overlay follow `Aspect`/mirroring. `AcquireFrame`'s image **belongs to the source**
   (valid for the frame being drawn): that lets the CPU path reuse an unchanged frame.
3. Dawn textures are imported **once per `GPUTexture`** (released when the video size changes or the player goes), not
   imported and released every frame: Graphite takes its own reference when it wraps the texture, and queue order
   puts each frame's copy before the draws that sample it. `ISkiaGpuFrame.OnCompleted` exists and runs after submit,
   but nothing needs it on the web.
4. `SkiaVideoView` has `ColorFilter` and `DrawOver`, not yet the AGSL `Effect` shader.
5. The camera seam is smaller than §3's sketch: no focus, no flash, no `TryGetAnalysisFrame`, a bool permission and a
   `jpegQuality` argument instead of request records. They come back with the analysis runner / macOS.
6. `UseShinyCameraSkia()` doesn't call `UseShinyCamera()`: it registers `IMediaService` by type (two generic
   `TryAddSingleton` calls), which the no-reflection rule doesn't allow, so the modal capture flow is not available yet.
7. The media module imports `getHost/getModule/getGpuDevice/getGl` from `maui-skia-web.js` (same URL, so the same
   module instance) instead of being handed the handles.

### Open problems

- Real camera hardware not exercised (permission prompt not granted during testing); PiP, Media Session and wake lock
  not exercised; Safari and Firefox not tested.
- VideoText: bold falls back to the nearest registered weight (OpenSans Semibold) when the font has no bold face; the
  DOM backend's browser bold looks heavier.
- WebM recordings from `MediaRecorder` report no duration in `<video>` (the transport bar shows 0:00), as on the DOM
  backend.
- The CPU renderer redraws the whole window per video frame (45 ms at DPR 2): add the planned 15 fps cap.
- The overlay fallback doesn't account for framed (secondary) browser windows' offsets.
- No snapshot/golden test project yet (`FakeVideoFrameSource` tests from §5.1).

### Next steps

1. Camera: AGSL/draw effects, `IMediaService` with factories, a real-camera pass on hardware (frame analysis is done:
   [Frame analysis](#frame-analysis-and-barcodes-every-host-2026-12-07)).
2. CPU renderer frame cap; PiP/Media Session checks; Safari/Firefox pass.
3. Apple hosts: see the [Apple hosts](#apple-hosts-macos-and-ios-2026-12-07) section's own next steps.
4. Scene tests on `Snapshot()` with a fake frame source.

### Android host (2026-12-07): MediaElement and VideoText

Verified on the API 37 arm64 emulator (`samples/SampleSkia/SampleSkia.Android`): the MediaElement page plays the
flower clip inside the scene with the drawn transport bar over it (play, pause, 2× speed, loop wrapping 0:05 → 0:00,
the poster frame while paused, the fullscreen modal re-targeting the same player); the VideoText page plays its three
players through the letters (overlay, marquee, no-overlay); `SKIA_TOUR` opens every gallery page.

| Piece | How it works |
|---|---|
| Engine | `Platform.Maui.Skia.Android/Media/AndroidMediaPlayer.cs`: `AndroidMediaPlatform` (registered with `TryAddSingleton` in `UseMauiAppSkiaAndroid`) and `AndroidMediaPlayer` over the platform `MediaPlayer`: no extra packages (Media3/ExoPlayer would add HLS/DASH, but it would make every app carry it). `prepareAsync`, state events (Opened, Duration, Size, Playing/Paused, Buffering from `MEDIA_INFO_BUFFERING_START/END`, Progress from `onBufferingUpdate`, Ended, Error), seek (`SEEK_CLOSEST`), volume/mute, rate (`PlaybackParams`, applied as playback starts because setting a speed starts a paused player), loop, keep-screen-on (the current activity's `FLAG_KEEP_SCREEN_ON` while playing). Sources: http(s) URLs, files, app-package assets (`AssetManager.openFd`, or a cache copy when the asset is compressed), bytes (a cache file). Features: Volume, PlaybackRate, BufferProgress. |
| Frames | The decoder renders into a `SurfaceTexture` on a `GL_TEXTURE_EXTERNAL_OES` texture made on the window's EGL context the first time a node draws the source. `onFrameAvailable` (main looper) raises `FrameAvailable`; the frame is latched with `updateTexImage` only when drawn, then `GRContext.ResetContext()` and `SKImage.FromTexture` with `GRGlTextureInfo(GL_TEXTURE_EXTERNAL_OES, name, RGBA8)`. The SurfaceTexture's transform matrix decides the origin (bottom-left for the usual Y flip). A paused, freshly opened player seeks in place so the first frame shows. |
| Host | `SkiaSurfaceView` implements `ISkiaGpuFrame` (TextureKind `Gl`, wraps `Gl` and the new `GlExternal`) and enters `SkiaGpuFrame` around `RenderFrame`. A context generation (bumped when the activity's GL is released) makes sources rebuild their SurfaceTexture on the new context; textures of released sources are deleted at the next draw, while their context is current. |
| Core | One additive enum value: `SkiaExternalTextureKind.GlExternal`. |
| Packages | `Shiny.Maui.Controls.MediaElement`, `.Camera` and `.Analysis` joined the Android host's `SkiaPortablePackage` list (their `net11.0-android` builds bring native Media3/CameraX handlers). |

Not done on Android: now-playing/MediaSession and picture-in-picture (not claimed in `Features`), the SurfaceTexture
transform's crop (decoders' padding rows), snapshots (`SKIA_TOUR`'s CPU PNGs show no video: an external texture can't
be read on a CPU canvas). CameraView and rotated videos: see the next section.

### Android camera and frame analysis (2026-12-07)

Verified on the API 37 arm64 emulator (`hw.camera.back=emulated`, one back camera, sensor orientation 90):

| Piece | How it works | Verified |
|---|---|---|
| Engine | `Platform.Maui.Skia.Android/Media/AndroidCamera.cs`: `AndroidCamera : ISkiaCamera` (`AndroidMediaPlatform.Camera`) and `AndroidCameraSession` on **Camera2** (platform APIs only, as the player: no CameraX). Discovery from `CameraManager` (`LENS_FACING` → facing), selection by id, else facing, else the first camera; permissions through MAUI Essentials (`Permissions.Camera` / `Microphone`; the manifest declares `CAMERA`, `RECORD_AUDIO`). Device and session callbacks on the main looper; the readers on a `HandlerThread`. The capture session is rebuilt whenever its outputs change (preview surface made or replaced, analysis reader added or resized, recording started or stopped). | Camera list, open/close on page navigation, restart on `Facing` change |
| Preview | The same `AndroidVideoSource` as the player (now constructed with a surface callback instead of a player): the camera renders into its SurfaceTexture at the largest `PRIVATE` size up to 1080p (16:9 preferred; 1280×720 here). **The SurfaceTexture transform is now decomposed in full** (`ReadTransform`): for output coordinates the texture is sampled at `[[a,-b],[c,-d]]·(X,Y)`, so the picture reaches the screen through its transpose: a turn in 90° steps, plus a mirror when its determinant is negative; the texture is wrapped top-down. The camera's transform carries the sensor's turn (90° here); the session adds `-displayRotation` (`ExtraRotation`) so it stays right when the interface rotates. Front cameras are flagged mirrored (XORed with any mirror the transform already applies). | Upright and unmirrored against the system Camera app's view of the same scene, in portrait and landscape (`user_rotation 1`); fill/crop in the drawn view; overlays drawn over it |
| Players too | The decomposition replaced the old "flip only" rule, so **rotated videos play upright**: MediaPlayer reports a rotated video's size already swapped, so the source un-swaps it for its natural `FrameSize` (`SizeIsUpright`) while `VideoSize` keeps the shown size. | The flower clip still upright (compared with an ffmpeg frame of the file); a portrait camera recording (1280×720 with a −90° display matrix) plays portrait in the MediaElement |
| Stills | A `JPEG` `ImageReader` at the largest JPEG size; a `TEMPLATE_STILL_CAPTURE` request with the quality; no `JPEG_ORIENTATION` (devices differ in rotating vs tagging), the pixels are turned upright in managed code (`SkiaCameraFrames.RotateJpeg`, after any EXIF orientation). Not available while recording (the session then holds the recorder surface instead). | Portrait, upright, unmirrored still shown in the page's Image |
| Recordings | `MediaRecorder` with a surface source: H.264 in `.mp4` at the preview size (5–10 Mbit/s, 30 fps), AAC 44.1 kHz from `CAMCORDER` when audio is asked for and granted, `setOrientationHint` with the upright turn; `TEMPLATE_RECORD` while recording. | 3 s clip: `ffprobe` shows h264 1280×720 + aac, display-matrix rotation −90; plays back in the page's MediaElement. (The emulator's encoder writes washed-out colours; the pixels never pass through our code, so that's the emulator.) |
| Zoom / torch | `CONTROL_ZOOM_RATIO` (range from `CONTROL_ZOOM_RATIO_RANGE`, API 30+) or a centred `SCALER_CROP_REGION` below; `FLASH_MODE_TORCH` when `FLASH_INFO_AVAILABLE`. Continuous AF (picture / video) when the lens can focus. | Zoom range 1–10 reported and applied (slider zooms the preview); the emulator has no flash, so the torch switch stays off |
| Analysis | `RequestLuminance(maxSide)` adds (or resizes) a `YUV_420_888` reader at the preview's aspect, longest side ≤ `maxSide` (640×360 for `AnalysisResolution.Default`); the next image's Y plane is copied (direct-buffer address + `Marshal.Copy`, row/pixel stride honoured, block-averaged further only if the reader is bigger), with `Rotation` = sensor ∓ display (front: +) and `Mirrored` = front facing. | 640×360 frames at rotation 90, ~15 analyses/s with the barcode analyzer |

Not done: focus/flash/tap-to-focus (not in the seam yet), stills during a recording, choosing among several back
lenses beyond the camera id, `CameraView.Orientation` pinning (the device orientation is always followed), an
end-to-end QR read through the lens (the shared emulator's camera is `emulated`; switching it to `virtualscene` with a
QR poster needs an emulator restart).

### Frame analysis and barcodes (every host, 2026-12-07)

M6's frame side is in: `Shiny.Maui.Controls.Camera.Skia/SkiaFrameAnalysisRunner.cs` stands in for the package's internal
`FrameAnalysisPipeline`, fed by a new per-host seam on `ISkiaCameraSession`:

```csharp
bool RequestLuminance(int maxSide);                 // the next frame, longer side <= maxSide; false = can't
event EventHandler<SkiaLumaFrame>? LuminanceReady;  // any thread
public sealed record SkiaLumaFrame(byte[] Data, int Width, int Height, int Rotation, bool Mirrored, TimeSpan Timestamp);
```

- **Runner**: on each preview `FrameAvailable` (UI thread), if the view's analyzer is enabled, no pass is in flight
  (or a request went unanswered for a second) and `WantsFrame()` says yes, it asks the host for luminance at
  `AnalysisResolution` (Default 640, Hd 1280, FullHd 1920 on the longer side). The frame arrives as a
  `SkiaLumaVideoFrame : VideoFrame` (`Grayscale8`, `MaterializeLuminance()` returns the plane, `IsMirrored` = the
  preview's mirroring so boxes line up with it) and `AnalyzeAsync` runs on the thread pool; its boxes go to
  `CameraView.OnOverlaysChanged(boxes, ScanWindow, uprightW, uprightH)` on the view's dispatcher, where a
  `CameraOverlayView` draws them over the preview (it's drawn by the backend like any GraphicsView).
  `OnAttached`/`OnDetached` alternate (attached while the handler is connected and the analyzer enabled, a detach
  during a pass deferred to its end, a re-attach cancelling it), `OnDiscontinuity` runs before the first frame of each
  camera session or analyzer, `IsEnabled`/`ScanWindow` changes are followed, and `FrameAnalyzer`'s typed events are
  raised on the UI thread through its internal `SetDispatcher` (an `UnsafeAccessor`).
- **Hosts**: web: `cameraLuma` draws the stream's `<video>` onto an `OffscreenCanvas` at the target size and converts
  `getImageData` to Y = (77R+150G+29B)>>8 (synchronous: the browser has one thread). Apple: the capture queue converts
  the next BGRA `CVPixelBuffer` (block averages, `SkiaCameraFrames.LuminanceFromColor`); rotation 0 since the
  connection already orients frames. Android: the YUV reader above.
- **Barcodes**: `Shiny.Maui.Controls.Analysis.Barcode` joined every native host's `SkiaPortablePackage` list (its
  native builds use ML Kit / Vision); its portable build reads with ZXing.Net, which those packages' Android/iOS/macOS
  dependency groups don't list, so the camera adapter references `ZXing.Net` 0.16.11 (trimmed away when unused). The
  gallery's CameraView page wires it as the Shiny gallery does: a `CameraOverlayView` over the camera in one grid
  cell, a "Scanner" switch assigning `CameraView.Analyzer` and calling `Scan()`, and `OnDetected` returning true to
  keep scanning.

| Host | Verified |
|---|---|
| Android emulator | Real camera frames read back (640×360, rotation 90); with a temporary hook substituting a generated QR code into the read-back plane, the page's label showed `QrCode: hello-android-qr` and the box was drawn centred over the preview (screenshot) |
| macOS (built-in camera) | Logs only (no screenshots of the preview): 640×360 planes from 1920×1080 BGRA, mean luma 56–64 and min/max 0/185 from the real camera, ~7 analyses/s; with the same temporary QR substitution, `QrCode: hello-mac-qr` and 100+ box results in 15 s |
| Web (Chrome, trimmed Release publish) | `getUserMedia` replaced (scratch copy of the page only) by a `canvas.captureStream()` showing a real QR code, so the whole browser path was exercised without the webcam: `cameraLuma` read 640×360 planes, ZXing decoded `hello-web-qr` (`QrCode: hello-web-qr` in the label), ~10 analyses/s on WASM. Logs only |
| iOS | Built (the same Apple code path as macOS); no simulator camera |

The temporary hooks (QR substitution, auto-enabling the scanner, environment variables for the web head) were removed
afterwards. Not done: the camera's `AudioAnalyzer` (microphone PCM), `AnalyzerSeesEffects`, analysis of a playing
`MediaElement` (`SetAnalysisSink`), the built-in detection overlay when no `CameraOverlayView` is placed (the native
Android handler doesn't draw one either), long-range barcode mode's zoom steering is untested.

## Apple hosts (macOS and iOS, 2026-12-07)

One implementation in `src/Platform.Maui.Skia.Apple/Media/` (no project of its own: both
`Platform.Maui.Skia.MacOS` and `Platform.Maui.Skia.iOS` compile it with
`<Compile Include="..\Platform.Maui.Skia.Apple\**\*.cs" Link="Apple\..." />`, `#if __IOS__` where the
platforms differ). Both hosts register it in `UseMauiAppSkiaMacOS` / `UseMauiAppSkiaIos` as `ISkiaMediaPlatform`, so
the two adapters and the gallery pages needed no change.

| File | What it does |
|---|---|
| `AppleMetalFrame.cs` | The hosts' `ISkiaGpuFrame` (Ganesh Metal). `SkiaMetalView` (mac) and `SkiaMetalUIView` (iOS) draw inside `SkiaGpuFrame.Enter(frame)` and call `frame.Commit(presentBuffer)` before committing it; `Wrap` makes a `GRBackendTexture(GRMtlTextureInfo)` and `SKImage.FromTexture` on the view's context; `OnCompleted` releases run on the main thread after that command buffer completes. |
| `AppleVideoSource.cs` | `ISkiaVideoFrameSource` over BGRA `CVPixelBuffer`s. On a Metal frame: `CVMetalTextureCache.TextureFromImage` (zero-copy over the buffer's IOSurface) → `Wrap`; the image is reused while the buffer is unchanged (paused video costs nothing), and the previous texture and buffer are released through `OnCompleted`. With no GPU frame (`Snapshot()`, `SKIA_SNAPSHOT`, `SKIA_TOUR`): lock and `SKImage.FromPixelCopy`. Always readable, so no overlay fallback. |
| `AppleMediaPlayer.cs` | `AppleMediaPlatform` and the AVPlayer engine. `AVPlayerItemVideoOutput` (BGRA, Metal-compatible) is checked at every refresh of a display link while an item is loaded (`ApplePlayerPresentation.cs`) (`GetItemTime(CACurrentMediaTime())` → `HasNewPixelBufferForItemTime` → `CopyPixelBuffer`), KVO on `timeControlStatus`, `status`, `duration`, `presentationSize`, `loadedTimeRanges`, the end / failed-to-end notifications (looping is done here). URL, app-package (bundle) and file sources; bytes go to a temp file. |
| `ApplePlayerPresentation.cs` | **Frame pacing**: `AppleDisplayLink`, a `CADisplayLink` in common modes (macOS: `NSView.GetDisplayLink` on the host view the video was last drawn in, so it follows the window to another screen and its refresh rate; before the first draw the key window's view or the main screen; iOS: `CADisplayLink.Create`). `AppleDrawnVideoSource` is what nodes get as the player's `Video`: the same `AppleVideoSource`, noting which host view (`AppleMetalFrame.View`) draws it. **Picture-in-picture**: `ApplePictureInPicture`, an `AVPlayerLayer` on the same `AVPlayer`, added as a 1 pt, 1 % opacity sublayer of the host's Metal view (AVKit refuses a hidden or fully transparent layer), and an `AVPictureInPictureController(playerLayer)` with a delegate: start/stop → `PictureInPicture` events, failure logged, the restore callback brings the window forward (macOS) and completes. The layer and the item's video output share the decoder, so the in-scene texture keeps drawing (zero-copy path untouched). Reported in `Features` only where `AVPictureInPictureController.IsPictureInPictureSupported`. `EnterPictureInPictureAsync` waits up to 3 s for `pictureInPicturePossible` (KVO), then for `DidStart`/`FailedToStart`. |
| `AppleMediaSystem.cs` | iOS audio session (Playback, non-mixable), keep-screen-on (`IdleTimerDisabled` on iOS, an `IdleDisplaySleepDisabled` activity on macOS) while playing, now-playing info and remote commands (`MPNowPlayingInfoCenter`, `MPRemoteCommandCenter`: play, pause, stop, toggle, seek; artwork loaded from the metadata URL). |
| `AppleCamera.cs` | `AVCaptureSession` (preset High) with an `AVCaptureVideoDataOutput` (BGRA, Metal-compatible) on a serial queue: the newest buffer is handed to the main thread (coalesced) and goes through the same `AppleVideoSource`. Discovery (`AVCaptureDeviceDiscoverySession`: built-in, external and Continuity cameras on the Mac; wide, ultra-wide, telephoto, external on iOS), selection by id or facing, permission requests, stills with `AVCapturePhotoOutput` (JPEG at the requested quality; EXIF orientation applied to the pixels), recordings with an `AVAssetWriter` fed from the same buffers (H.264 `.mov`, optional AAC from an `AVCaptureAudioDataOutput`; a movie file output can't run beside a video data output on iOS), zoom and torch on iOS, runtime-error / interruption → `Failed`. Async calls resume on the main thread (`AppleMain.Switch()`), since AVFoundation completes on its own queues. Front cameras and Mac webcams are mirrored in the preview only. |

**Window fullscreen** (core seam `ISkiaFullScreenWindowHost` in `Platform/ISkiaWindowHost.cs`: `IsFullScreen`,
`SetFullScreen(bool)`, `FullScreenChanged`): macOS `MacSkiaWindowHost` uses `NSWindow.ToggleFullScreen` (the window
gets `FullScreenPrimary`; the delegate's will/did enter/exit/fail callbacks settle the state, and a toggle during a
transition is ignored); iOS `IosSkiaWindowHost` hides the status bar and home indicator (`PrefersStatusBarHidden`,
`PrefersHomeIndicatorAutoHidden`) and paints the strips around the safe area black instead of the theme background;
the web `WebSkiaWindowHost` uses the Fullscreen API on the page's host element (`requestFullscreen` /
`webkitRequestFullscreen`, `fullscreenchange` → `SkiaWebExports.OnFullScreen`; a refusal, e.g. without a recent user
gesture, is logged to the console). The adapter's `SkiaMediaElementHandler` (MediaElement's handler on Skia, a
`ContentViewHandler`) listens to `MediaElement.FullScreenChanged`: entering the drawn modal page also makes the window
fullscreen, leaving it restores the window; a window that was already fullscreen is left alone, and leaving the
window's fullscreen from the system's UI (Esc, the green button, the browser's bar) closes the modal page.

Other changes: the iOS host's `SkiaPortablePackage` list gained Shiny.Maui.Controls.Camera / .MediaElement / .Analysis
(as macOS had); both sample heads' Info.plists declare `NSCameraUsageDescription` and `NSMicrophoneUsageDescription`
(required: without them the system ends the app when access is asked for); the iOS head's Info.plist has
`UIBackgroundModes` `audio` (picture-in-picture and background audio); the gallery's MediaElement shows the transport
bar's picture-in-picture button (`ShowPictureInPictureButton`).

### Verified

| Host | What | How |
|---|---|---|
| macOS (Apple silicon, Metal) | VideoText: three looping players, overlay, marquee and no-overlay modes | `SKIA_PAGE=VideoText` + `SKIA_WINDOW_SHOT`; logs `video: Metal texture (zero-copy)` |
| macOS | MediaElement: open (duration 5.01 s, 960×540), play, rate 2 (1.74 s in 1 s), pause, exact seek, volume/mute, loop (wraps past the end), no loop (stops at the end, Ended), stop (→ Stopped at 0), fullscreen modal on the same player and back, switching to the Sintel trailer (which needs the overlay fallback on the web: drawn in-scene here) and to an MP3 (audio only) | A temporary in-process script driving the MediaElement API with window shots (removed afterwards) |
| macOS | CameraView (built-in MacBook Pro camera): preview drawn as a zero-copy texture and mirrored; camera list; 1920×1080 JPEG; Sepia baked into a still; 3 s recording without audio written as a valid 3.0 s `.mov`; stop and restart; continuations on the main thread | Same kind of temporary script; camera access was already granted to the launching process (no TCC prompt) |
| macOS | `SKIA_TOUR`: 156 pages, no backend errors; the CPU snapshots of the media pages show the video (pixel-copy path) | `SKIA_TOUR` |
| iOS 27.2 simulator (iPhone 18 Pro) | VideoText looping and drawn; MediaElement playing (2.66 s in, state Playing) | `SKIA_PAGE` + `xcrun simctl io <udid> screenshot` |
| macOS | Picture-in-picture: `TryEnterPictureInPictureAsync` → true, `PictureInPictureChanged` true, the system's "Picture in Picture" window playing the clip (captured by its window id) while the in-scene texture keeps drawing; exit → false. Capabilities include PictureInPicture; the transport bar shows the button | Temporary in-process script (removed) + window shots; PiP window by id (`screencapture -l`) |
| macOS | Window fullscreen: `IsFullScreen = true` → the window enters its full-screen space with the modal page; false → back; the window leaving fullscreen on its own (as from the green button) closes the modal page (`IsFullScreen` false) | Same script, window shots, `FullScreenChanged` logs |
| macOS, iOS | Frame pacing: display link, 59-60 frames in 2 s for the 30 fps clip (as with the timer) | Same script, counting `FrameAvailable` |
| iOS simulator | Fullscreen: status bar and home indicator hidden, black strips around the safe area, back to normal on exit; the system-exit path closes the page. PiP: `IsPictureInPictureSupported` is false on the simulator, so `Features` (and the transport bar's button) leave it out and the call returns false | Same script, `simctl io screenshot` |

### Not done / open

- **Picture-in-picture on iOS**: implemented (same code as macOS) but not exercised: the simulator reports it
  unsupported. Check on a device (the `audio` background mode is in the sample's Info.plist). Every player that draws
  in a window gets the 1 pt layer and a controller, VideoText's muted players included (cheap, but could be skipped
  for players that never offer PiP). `CanStartPictureInPictureAutomaticallyFromInline` is not set.
- **Web fullscreen** is wired to the same seam but not exercised in a browser (it needs a real user gesture); iPhone
  Safari has no element fullscreen, so it stays the drawn page there.
- **iOS camera**: compiled and shares the macOS path, but untested (the simulator has no camera). Frames follow the
  interface orientation (portrait, upside down, both landscapes): the foreground window scene's
  `interfaceOrientation` is checked on each delivered frame and the video and photo connections'
  `VideoOrientation` updated on the capture queue when it changes (held while recording, so a clip keeps one size).
- Recording with audio, now-playing / remote commands and keep-screen-on are implemented but not exercised.
- No macOS zoom/torch (AVCaptureDevice has none on the Mac); focus and flash not in the seam yet (as on the web).
- Frame pacing: the display link runs while an item is loaded, also while paused (as the timer did); it could stop
  while paused and run briefly after a seek. iOS uses the main screen's link (no external-display following).
- Frame analysis (barcodes): done, see [Frame analysis](#frame-analysis-and-barcodes-every-host-2026-12-07). Stills
  use the shared `SkiaCameraFrames.UprightJpeg` (moved from `AppleJpeg` into the core).

## Decisions at a glance

| Question | Decision |
|---|---|
| How video reaches the screen | **Frames are imported into Skia as GPU textures and drawn by a scene node** (`SkiaVideoView`). A platform overlay (`<video>` / `AVPlayerLayer` over the canvas) is kept only as a **fallback for sources the app can't read pixels from** (cross-origin without CORS, DRM). |
| Web import | WebGPU: `copyExternalImageToTexture(<video>)` into a per-source `GPUTexture`, then `WebGPU.importJsTexture` → `SKGraphiteBackendTexture.CreateDawn` → `SKImage.FromTexture(recorder, …)`. WebGL2: `texImage2D(<video>)` → `GRBackendTexture(GRGlTextureInfo)`. CPU: `drawImage` → `getImageData` → `SKImage.FromPixelCopy`. |
| macOS import | `AVPlayerItemVideoOutput` / `AVCaptureVideoDataOutput` (BGRA, Metal-compatible) → `CVMetalTextureCache` → `GRBackendTexture(GRMtlTextureInfo)` → `SKImage.FromTexture(canvas.Context, …)`. |
| Frame pacing | Pull model: the platform says "a new frame exists" (web `requestVideoFrameCallback`, mac `CADisplayLink` + `hasNewPixelBuffer`, camera delegate); the node invalidates; the frame is copied/wrapped **only when drawn**. |
| Where platform media code lives | Platform-neutral seams in the core (`Platform.Maui.Skia/Media`). Engines (players, cameras, texture import) live **in the host packages** (`Platform.Maui.Skia.Web/Media`, `Platform.Maui.Skia.MacOS/Media`). Two thin `net11.0` adapters (`Shiny.Maui.Controls.MediaElement.Skia`, `Shiny.Maui.Controls.Camera.Skia`) map the Shiny contracts to those seams, the same way `Platform.Maui.Skia.SkiaSharp` maps SKCanvasView. |
| Barcode / AI | The handler builds a luminance `VideoFrame` subclass and runs the view's `IFrameAnalyzer` itself (max one in flight). The `net11.0` `BarcodeAnalyzer` (ZXing) then works unchanged. |
| Effects | Better than the DOM backend: `IColorEffect` → `SKColorFilter.CreateColorMatrix`, `INativeEffect.AgslShader` → `SKRuntimeEffect` (AGSL is Skia's SkSL dialect), `IDrawEffect` → drawn through `Microsoft.Maui.Graphics.Skia.SkiaCanvas`. Recordings stay raw in v1 (`EffectSupport.StillOnly` for pixel effects). |

---

## 0. The contract the Shiny packages impose (verified against the 3.1.1 `lib/net11.0` assemblies)

**MediaElement** (`Shiny.Maui.Controls.MediaElement.dll`)
- `MediaElement` and `VideoText` are `ContentView`s. The transport bar, `MediaSeekBar` (`GraphicsView`), glyph buttons
  and `MediaFullScreenPage` (a modal `ContentPage`) are ordinary MAUI views. **The Skia backend draws them already.**
- A backend supplies `IMediaPlayerBackend` through the static `MediaPlayerBackends.Factory` (a `Func<>`; no
  `IServiceProvider` and no window). Members: `SetOutput(object)`, `OpenAsync(MediaSource)`, `Play/Pause/Stop/Seek`,
  `SetVolume/SetMuted/SetRate/SetLooping/SetAspect/SetKeepScreenOn`, `SetBackgroundPlayback(bool, MediaMetadata)`,
  `TryEnterPictureInPictureAsync/ExitPictureInPictureAsync`, `SetAnalysisSink(IMediaAnalysisSink)`,
  `DecodeAudio(MediaSource, AudioAnalysisFormat, ct)`. It also has the `Capabilities`, `State`, `Position`, `Duration`,
  `BufferedProgress`, `VideoSize` and `IsPictureInPictureActive` properties and the `StateChanged`, `MediaOpened`,
  `VideoSizeChanged`, `MediaEnded`, `Failed`, `PictureInPictureChanged` and `RemoteCommandReceived` events.
- `MediaSurface` (a `View`) binds a native output to the backend through the **internal** `AttachOutput(object)` and
  `DetachOutput()`. The DOM web handler already calls them with `[UnsafeAccessor]`, which our zero-reflection rule
  allows. Fullscreen re-points the same backend at the modal page's surface (`SetOutput` again), so playback never
  re-buffers.
- `MediaPlaybackCapabilities` decides which buttons the control shows: `Volume | PlaybackRate | BufferProgress |
  PictureInPicture | BackgroundAudio | FrameAnalysis | AudioAnalysis | SourceAudioAnalysis`. Report only what works.
- Sources are only `UriMediaSource`, `FileMediaSource` and `ResourceMediaSource`. There is no stream source and no
  subtitle-track API. Captions come from the analysis package (`ICaptionSource`, `CaptionView`), fed by audio
  analysis.
- `VideoText` on `net11.0` has no mask: it shows a fallback label. The DOM backend replaces the whole control with its
  own handler and so will we. The internal `VideoTextSurface` can't be named in `AddHandler<T>`.

**Camera** (`Shiny.Maui.Controls.Camera.dll`, `Shiny.Controls.Camera.Shared.dll`, `Shiny.Controls.Analysis.Shared.dll`)
- The `CameraView` handler must implement `ICameraViewController`: `RequestPermissionAsync`,
  `GetAvailableCamerasAsync`, `StartAsync/StopAsync`, `CapturePhotoAsync`, `StartVideoRecordingAsync(VideoRecordingOptions)`
  and `StopVideoRecordingAsync`.
- Mapped properties: `Facing`, `CameraId`, `IsActive`, `IsTorchOn`, `FlashMode`, `Zoom` (with `MinZoom`/`MaxZoom`,
  reported back through `OnZoomRangeChanged`), `FocusMode`, `ScaleMode`, `ShowPreview`, `Filter`/`Effects`
  (`EffectChain`), `PhotoQuality`/`PhotoJpegQuality`, `VideoQuality`/`VideoBitrate`/`VideoFrameRate`,
  `MixWithOtherAudio`, `Orientation`, `AnalysisResolution`, `CaptureFormat`, `Analyzer`/`AudioAnalyzer`,
  `ShowDetectionOverlay`, `ScanWindow`.
- Callbacks into the view are public: `OnCameraError`, `OnZoomRangeChanged`,
  `OnOverlaysChanged(IReadOnlyList<OverlayBox>, RectF?, int, int)`.
- Analysis: `IFrameAnalyzer { WantsFrame(); AnalyzeAsync(VideoFrame, ct); OnAttached/OnDetached/OnDiscontinuity }`.
  `VideoFrame` is abstract but subclassable. Its constructor is protected; the abstract members are `Width`, `Height`,
  `Rotation`, `IsMirrored`, `Format` and `MaterializeLuminance()`; `Timestamp`'s setter is protected internal. The
  package's own pipeline (`FrameAnalysisPipeline`) is internal, so the handler runs analyzers itself (see §3).
- `Shiny.Maui.Controls.Analysis.Barcode` on `net11.0` is a `FrameAnalyzer` built on **ZXing.Net** reading luminance.
  A luminance `VideoFrame` is therefore the whole barcode hand-off.
- Effects: `IColorEffect.ColorMatrix` (`ColorMatrix4x5`), `IDrawEffect.Draw(ICanvas, RectF, CameraEffectContext)`,
  `INativeEffect.Descriptor` (`Css`, `AgslShader`, `CoreImageFilterName`, `SvgFilter`, `Managed`), and
  `ICaptureEffect.ApplyAsync(byte[])`. `CameraEffectChain.ResolveSupport(...)` and `Plan(...)` tell the view what the
  backend can do.
- The `net11.0` assembly contains `MediaCapturePage` (a drawn MAUI capture UI behind `IMediaService`). With a working
  `CameraView` handler, the modal capture flow may work on Skia for free. Verify in M3.
- `RemoteVideoView` / `VideoEncoder` (H.264 streaming) are out of scope.

**Asset-selection hazard (blocking for macOS).** These packages also ship `net11.0-macos27.2` assets.
Those assets contain an AVFoundation `CameraViewHandler`/`RemoteVideoPlatformView : NSView` written for the
maui-labs AppKit backend. A Skia macOS head (`net11.0-macos`) would pick them over `lib/net11.0`. The same problem
exists for MAUI itself on iOS/Android (readme "Next" item 1), so solve it once (§4.4).

---

## 1. Rendering strategy

### 1.1 Recommendation: textures by default, overlay only as a fallback

The overlay approach (`ISkiaNativeView`, as used for `WebView`) can't serve these controls as the default.
Overlays sit above the canvas, so **nothing drawn can appear on top of the video**. Yet every demo puts drawn content
on top:

- `MediaElement`'s own transport bar, seek bar and time labels are drawn **over** the video surface (same
  `ContentView`).
- `CameraOverlayView` / `ShowDetectionOverlay` draws barcode boxes over the preview. `MediaCapturePage` draws a
  shutter over it.
- `VideoText` needs the video masked by glyphs: impossible with an overlay.
- Rounded `Border`/`Clip`, `Rotation`/`Scale` animations, `Opacity`, and Shiny overlays/toasts over the page.
  `SkiaNativeViewHost` can only clip to an axis-aligned rect and hide when covered.
- `SkiaRoot.Snapshot()` tests would show an empty rectangle.
- The macOS host doesn't implement `ISkiaNativeViews` yet (WKWebView is still planned), so an overlay-first
  design would also wait on that.

The texture path costs a per-frame import and makes every video frame redraw the window (see §1.6), but it composites
correctly on every renderer, including the CPU one.

**Hybrid fallback (overlay), used only when pixels can't be read:**

| Trigger | Platform | Why the texture path fails |
|---|---|---|
| Cross-origin URL without CORS headers | web | The `<video>` is not origin-clean; `copyExternalImageToTexture`/`texImage2D`/`getImageData` throw `SecurityError` |
| EME/DRM (Widevine etc.) | web | Protected frames are never exposed to the page |
| FairPlay HLS | macOS | `AVPlayerItemVideoOutput` delivers no pixel buffers for protected content |

In fallback mode `SkiaVideoView` behaves like `SkiaNativeViewHost`: the platform element is placed each frame,
clipped to the rect, and hidden when covered. The drawn transport bar then sits *under* the video, a documented
limitation. Fallback logs once (`[maui-skia] video falls back to an overlay: <reason>`). Web detection: open with
`crossOrigin = "anonymous"` first. On a load `error` (CORS failure), reopen without it and switch to overlay mode;
a `SecurityError` thrown by the first copy also switches. Overlay on macOS (`AVPlayerLayer` sublayer of the
MTKView's superview) is **deferred** until FairPlay is actually needed.

### 1.2 Core seam (new, `src/Platform.Maui.Skia/Media/`, plain `net11.0`, no platform types)

```csharp
// SkiaExternalTexture.cs: a platform GPU texture a host can wrap for the frame being drawn.
public enum SkiaExternalTextureKind { Dawn, Metal, Gl, Vulkan, Direct3D }
public readonly record struct SkiaExternalTexture(
    SkiaExternalTextureKind Kind, nint Handle, int Width, int Height, SKColorType ColorType, GRSurfaceOrigin Origin);

// SkiaGpuFrame.cs: set by the renderer around a frame (null during Snapshot() = CPU canvas).
public interface ISkiaGpuFrame
{
    SkiaExternalTextureKind TextureKind { get; }
    /// <summary>Wraps a texture for drawing on this frame's canvas; the image is valid until the frame is submitted.</summary>
    SKImage? Wrap(in SkiaExternalTexture texture);
    /// <summary>Runs after the GPU has finished with this frame (release CVMetalTextures, JS texture refs).</summary>
    void OnCompleted(Action release);
}
public static class SkiaGpuFrame
{
    public static ISkiaGpuFrame? Current { get; }          // read by nodes while drawing
    public static Scope Enter(ISkiaGpuFrame frame);         // hosts: using (SkiaGpuFrame.Enter(this)) root.RenderFrame(canvas);
}

// ISkiaVideoFrameSource.cs: a decoder/camera producing frames (implemented by hosts).
public interface ISkiaVideoFrameSource
{
    event EventHandler? FrameAvailable;    // raised on the UI thread
    SKSizeI FrameSize { get; }             // natural size, before rotation
    int Rotation { get; }                  // 0/90/180/270, clockwise: matters on iOS/Android
    bool IsMirrored { get; }               // front/external camera preview
    bool IsReadable { get; }               // false: use the overlay fallback
    /// <summary>The latest frame for <paramref name="gpu"/>, or a CPU image when gpu is null (snapshots, raster renderer).</summary>
    SKImage? AcquireFrame(ISkiaGpuFrame? gpu, SKSizeI targetPixels);
    ISkiaNativeView? CreateOverlay();      // fallback only; null when the host has none
}

// SkiaVideoView.cs: the scene node.
public class SkiaVideoView : SkiaView
{
    public ISkiaVideoFrameSource? Source { get; set; }     // subscribes FrameAvailable → Invalidate()
    public SkiaVideoAspect Aspect { get; set; }            // Fit / Fill / Stretch (maps MediaAspect and PreviewScaleMode)
    public bool Mirror { get; set; }                       // defaults to Source.IsMirrored
    public SKColorFilter? ColorFilter { get; set; }        // camera colour effects
    public SKShader? Effect { get; set; }                  // SKRuntimeEffect child shader (AGSL); null = plain image
    public Action<SKCanvas, SKRect>? DrawOver { get; set; }// IDrawEffect hook
    public Rect VideoRect { get; }                         // where the picture landed: for analysis overlays
    protected override void OnDraw(SKCanvas canvas);       // AcquireFrame(SkiaGpuFrame.Current, size*scale) → DrawImage(dest, SKSamplingOptions(Linear))
}
```

How it draws: compute `dest` from `Aspect` and the rotated frame size, apply mirror/rotation about the centre, and
draw the image with `SKSamplingOptions(SKFilterMode.Linear)` (plus the colour filter or shader paint). Node transforms,
clips, opacity and shadows come from `SkiaView` as for any control. The node also owns the overlay fallback, reusing
`SkiaNativeViewHost`'s placement logic: move the `OnFrameRendered`/placement code into a shared helper rather than
inheriting.

The renderers implement `ISkiaGpuFrame`: `WebGpuRenderer`, `WebGlRenderer` and `SkiaMetalView`. `RasterRenderer`
and `Snapshot()` enter no frame, so `AcquireFrame(null, …)` returns a CPU image. Framed browser windows draw inside
the page's frame, so they get the same `Current` for free. That is why the seam is frame-scoped rather than a method
on `ISkiaWindowHost`.

### 1.3 Web import (SkiaSharp 4.159.0 APIs verified in `lib/net10.0/SkiaSharp.dll`)

| Renderer | Per drawn frame | SkiaSharp calls |
|---|---|---|
| **WebGPU (Graphite/Dawn)** | JS `videoToTexture(id)`: lazily (re)creates a `GPUTexture` `rgba8unorm`, usage `COPY_DST | TEXTURE_BINDING | RENDER_ATTACHMENT` at the video's size; `device.queue.copyExternalImageToTexture({ source: video }, { texture, colorSpace: 'srgb', premultipliedAlpha: true }, [w, h])`; returns `module.WebGPU.importJsTexture(texture)` (the same import `acquireTexture()` uses for the canvas) | `SKGraphiteBackendTexture.CreateDawn(handle)` → `SKImage.FromTexture(SKGraphiteRecorder, backendTexture, SKColorType.Rgba8888, SKAlphaType.Premul)`; after `Submit`, `_wgpuTextureRelease(handle)` via `OnCompleted` |
| **WebGL2 (Ganesh)** | JS creates a texture via Emscripten's `GL.textures` table (so it has a GL id), `texImage2D(TEXTURE_2D, 0, RGBA, RGBA, UNSIGNED_BYTE, video)` | `new GRBackendTexture(w, h, false, new GRGlTextureInfo(0x0DE1 /*TEXTURE_2D*/, id, 0x8058 /*RGBA8*/))` → `SKImage.FromTexture(GRContext, …, GRSurfaceOrigin.TopLeft, SKColorType.Rgba8888)`; `GRContext.ResetContext()` after the JS upload |
| **CPU** | JS `drawImage(video, 0, 0, tw, th)` on an `OffscreenCanvas` at the **node's device-pixel size** (not the video size), `getImageData`, copy into a reusable managed buffer through `JSImport` `Span<byte>` (like `PresentRaster`, reversed) | `SKImage.FromPixelCopy(info, span)` |

- **Why not `importExternalTexture`** (zero copy): it yields a `GPUExternalTexture`, which can only be bound as
  `texture_external` in WGSL. Graphite has no way to sample one. `copyExternalImageToTexture` is a GPU-side copy in
  Chrome (from the decoder's shared image), cheap at 1080p.
- No YUV import API exists in SkiaSharp 4.159 (no `SKYuvaPixmaps`/`FromYuvaTextures` in the assembly), so every path
  converts to RGBA/BGRA before Skia sees it. The browser and CoreVideo do that conversion on the GPU.
- The same `AcquireFrame(null, …)` CPU path serves `Snapshot()` on the web: Graphite has no synchronous readback in
  WASM.

### 1.4 macOS import

- Player: `AVPlayer` + `AVPlayerItemVideoOutput` with `kCVPixelBufferPixelFormatTypeKey = 32BGRA` and
  `kCVPixelBufferMetalCompatibilityKey = true`. Camera: `AVCaptureVideoDataOutput` with the same attributes and
  `AlwaysDiscardsLateVideoFrames = true`.
- One `CVMetalTextureCache` per process on `MTLDevice.SystemDefault` (every `SkiaMetalView` uses the same device).
  `CVMetalTextureCache.TextureFromImage(pixelBuffer, MTLPixelFormat.BGRA8Unorm, w, h, 0)` gives an `IMTLTexture`.
- Wrap: `new GRBackendTexture(w, h, false, new GRMtlTextureInfo(texture.Handle))` →
  `SKImage.FromTexture(canvas.Context /* GRRecordingContext */, bt, GRSurfaceOrigin.TopLeft, SKColorType.Bgra8888, SKAlphaType.Premul)`.
  Both overloads exist in 4.159.
- Lifetime: the `CVPixelBuffer` and `CVMetalTexture` must outlive the command buffer that samples them.
  `SkiaMetalView.Draw` gains `ISkiaGpuFrame.OnCompleted`, run from `commands.AddCompletedHandler`, and the source
  releases there. Simpler alternative if that proves fiddly: a 3-deep ring per source.
- CPU path (snapshots): `CVPixelBufferLockBaseAddress` → `SKImage.FromPixelCopy(Bgra8888 info, baseAddress, bytesPerRow)`.
- When the mac host moves to Graphite Metal (readme "Next" 6): `SKGraphiteBackendTexture.CreateMetal(w, h, handle)`
  + `SKImage.FromTexture(SKGraphiteRecorder, …)`. Both exist, so only the host's `ISkiaGpuFrame` changes.

### 1.5 Frame pacing

| Source | "New frame" signal | Notes |
|---|---|---|
| Web `<video>` (player and camera) | `video.requestVideoFrameCallback` re-armed each callback → one `[JSExport]` `OnMediaEvent(id, Frame)` → `FrameAvailable` → `Invalidate()` (coalesces into the existing `requestAnimationFrame`) | Fires only for presented frames, including after a seek. Paused video means no callbacks and no redraws. Fallback where it's missing: rAF polling while `!paused`. |
| Mac `AVPlayer` | `CADisplayLink` from `NSView.DisplayLink(target, selector)` (macOS 14, our minimum) on the window's MTKView, running only while a source plays; per tick `output.ItemTimeForHostTime(CACurrentMediaTime())` → `HasNewPixelBufferForItemTime` → `CopyPixelBuffer` into the "latest" slot | The MTKView stays `Paused`/on demand; `RequestFrame` sets `NeedsDisplay`. Stopped with the player and the window. |
| Mac camera | `DidOutputSampleBuffer` on a serial `DispatchQueue` → `Interlocked.Exchange` into the latest slot → one coalesced `BeginInvokeOnMainThread` | Late frames dropped by AVFoundation and by the slot |

The copy or wrap happens in `AcquireFrame` during draw (the pull), so a hidden, covered or off-screen node costs
nothing beyond decoding.

### 1.6 Per-frame cost (the real one)

Importing is cheap. What costs is that **today every frame redraws the whole window** (readme "Next" 6). A playing
video makes the gallery page lay out and draw at 30–60 fps in an *interpreted* WASM runtime (AOT is off). Plan:
measure in spike S5. If a full frame costs more than ~8 ms, pull a cheap version of dirty-region repaint forward:
cache the unchanged siblings in an `SKPicture`/layer, or clip the redraw to the union of dirty node bounds. The CPU
renderer caps video invalidation at 15 fps.

---

## 2. Playback (MediaElement, VideoText)

Core seam `ISkiaMediaPlayer` (in `Platform.Maui.Skia/Media/ISkiaMediaPlatform.cs`) mirrors what both engines can do,
in platform-neutral types. `SkiaMediaPlayerBackend` in the adapter maps it 1:1 onto `IMediaPlayerBackend`.

```csharp
public interface ISkiaMediaPlatform            // registered by the host: services.AddSingleton<ISkiaMediaPlatform>(_ => new WebMediaPlatform())
{
    ISkiaMediaPlayer CreatePlayer();
    ISkiaCamera? Camera { get; }                // null where there is no camera support
}
public interface ISkiaMediaPlayer : IDisposable
{
    ISkiaVideoFrameSource Video { get; }
    SkiaMediaFeatures Features { get; }         // → MediaPlaybackCapabilities
    void Open(SkiaMediaSource? source);         // record: Url | FilePath | Bytes(+mime) | AppPackagePath
    void Play(); void Pause(); void Stop(); void Seek(TimeSpan position);
    double Volume { set; } bool Muted { set; } double Rate { set; } bool Loop { set; } bool KeepScreenOn { set; }
    TimeSpan Position { get; } TimeSpan Duration { get; } double Buffered { get; } SKSizeI VideoSize { get; }
    void SetNowPlaying(bool enabled, string? title, string? artist, string? album, string? artworkUrl);
    Task<bool> EnterPictureInPictureAsync(); Task ExitPictureInPictureAsync();
    event EventHandler<SkiaMediaEvent>? Event;  // Opened, Duration, Size, Playing, Paused, Buffering, Ended, Blocked, Error(msg), PipChanged(bool), Remote(cmd, seek)
}
```

`MediaPlayerBackends.Factory` has no services, so `UseShinyMediaElementSkia()` sets
`MediaPlayerBackends.Factory = () => new SkiaMediaPlayerBackend()`. The backend resolves the platform lazily from
`IPlatformApplication.Current.Services.GetService<ISkiaMediaPlatform>()` (a lookup, not type activation).
`SetOutput(object)` receives our `SkiaVideoView` node from `SkiaMediaSurfaceHandler` and sets `node.Source = player.Video`.

| Feature | Web | macOS | Notes |
|---|---|---|---|
| **Engine** | one `<video>` per player, created by the new `maui-skia-media.js` module, parked in a 1×1, `opacity:0`, `pointer-events:none` container **in the DOM** (not `display:none`) | `AVPlayer` + `AVPlayerItem` + `AVPlayerItemVideoOutput` | Element-level JS (sources, wake lock, Media Session, PiP) is ported from `shiny-mediaelement-web.js`; only `attach()` is replaced by the texture pump |
| **Audio** | the `<video>` element's own output; volume/muted/rate on the element | `AVPlayer.Volume/Muted/Rate`; `MixWithOtherAudio` n/a on mac | The texture path doesn't touch audio |
| **State** | element events → `Opening/Buffering/Playing/Paused/Stopped/Ended/Failed`; `play()` rejection (autoplay policy) → `Blocked` → state `Paused`, and the transport bar's play button works after a user gesture | KVO on `timeControlStatus`, `status`, `AVPlayerItemDidPlayToEndTime`, `AVPlayerItemFailedToPlayToEndTime` (observers created with `AddObserver` lambdas; no reflection) | `Stop()` = pause + seek 0 + `Stopped` (the DOM backend's `stopping` flag trick) |
| **Transport controls** | drawn by the package (MAUI views) | same | Free. Verify hover/auto-hide with pointer input |
| **Uri** | `src` (+ `crossOrigin="anonymous"`, overlay fallback on CORS failure, §1.1) | `AVUrlAsset(NSUrl)`; HLS plays natively | Chrome/Firefox don't play HLS natively. An optional MSE adapter (hls.js) is out of scope and documented |
| **Resource** | resolved against the document base URI (MauiAssets sit next to `index.html`), same as the DOM backend | `NSBundle.MainBundle.PathForResource` (the resolver `MacSkiaPlatform.OpenBundleResource` already uses) → file URL | |
| **File** | read from the in-memory wasm FS → `Blob` → object URL (revoked on next open) | file URL | Large files cost memory on web. Accepted, as in the DOM backend |
| **Stream** | not in the Shiny API | | Out of scope until the package adds a source type |
| **Subtitles/captions** | no track API; captions = `CaptionView` fed by `AudioAnalyzer` → needs audio analysis (M6) | same | WebVTT `<track>` rendering is not planned: we'd draw cues ourselves via `CaptionView` anyway |
| **Fullscreen** | `MediaFullScreenPage` modal (drawn) re-targets `SetOutput`; also the Fullscreen API on the host element | modal page + `NSWindow.ToggleFullScreen` | Done: `ISkiaFullScreenWindowHost { IsFullScreen; SetFullScreen(bool); FullScreenChanged }` on the macOS, iOS and web hosts; the adapter's `SkiaMediaElementHandler` calls it when the modal opens/closes |
| **Picture-in-picture** | `video.requestPictureInPicture()` on the parked element (the browser shows its own PiP window, so the parked element is fine); `enter/leavepictureinpicture` → `PipChanged` | `AVPictureInPictureController(playerLayer)` with an `AVPlayerLayer` on the same player in the Metal view's layer tree (1 pt, 1 % opacity: a zero-alpha layer isn't accepted) | Done on macOS (iOS: same code, untested). Reported only when supported |
| **Background audio / now playing** | tabs keep playing; Media Session metadata and action handlers → `RemoteCommandReceived` (port of the DOM code) | `MPNowPlayingInfoCenter.DefaultCenter.NowPlaying` + `MPRemoteCommandCenter` (play/pause/toggle/seek: media keys and Control Center) | `BackgroundAudio` capability on both |
| **Keep screen on** | Screen Wake Lock while playing (port) | `IOPMAssertionCreateWithName(kIOPMAssertionTypeNoDisplaySleep)` while playing | |
| **Frame analysis** (`SetAnalysisSink`) | when `WantsFrame()`, a CPU luminance frame from the analysis canvas at ≤ 640 px (§3) | `AVPlayerItemVideoOutput` buffer → Y plane / BGRA → luminance | `FrameAnalysis` capability, M6 |
| **Audio analysis / DecodeAudio** | `MediaElementAudioSourceNode` → `AudioWorklet` → Float32 PCM batches to .NET (needs CORS); `DecodeAudio`: `fetch` + `decodeAudioData` | `MTAudioProcessingTap` on the item's audio mix; `DecodeAudio`: `AVAssetReader` | `AudioAnalysis`/`SourceAudioAnalysis`, M6 |

**VideoText** (`SkiaVideoTextHandler : SkiaViewHandler<VideoText, SkiaVideoTextNode>`, replaces the control like
`WebVideoTextHandler`; maps `Content` to a no-op). It owns its own muted, looping, autoplaying
`ISkiaMediaPlayer` (no PiP) and draws:
- with an overlay colour: video (Fill) → `SaveLayer` → overlay rect at `OverlayOpacity` → glyphs with
  `SKBlendMode.DstOut` → `Restore`;
- without one: `SaveLayer` → video → glyphs with `SKBlendMode.DstIn` → `Restore`.

Glyphs come from the backend's `TextLayout`/`SkiaFonts`, so **custom fonts work in both modes**. The DOM backend
falls back to system fonts in mask mode. Line breaking and auto-fit reuse the public
`Shiny.Controls.Media.VideoTextLayout` so sizes match the other platforms. The marquee animates an offset with
`RequestAnimationFrame`.

---

## 3. Camera

Core seam (same file):

```csharp
public interface ISkiaCamera
{
    Task<SkiaPermission> RequestPermissionAsync(bool microphone);
    Task<IReadOnlyList<SkiaCameraDevice>> GetDevicesAsync();            // record(Id, Name, SkiaCameraFacing, IsDefault)
    Task<ISkiaCameraSession> OpenAsync(SkiaCameraRequest request, CancellationToken ct); // device id or facing, resolution/fps hints
}
public interface ISkiaCameraSession : IAsyncDisposable
{
    ISkiaVideoFrameSource Video { get; }                                 // preview
    SkiaCameraFacing Facing { get; }                                     // as opened (drives mirroring)
    SkiaCameraControls Controls { get; }                                 // zoom range, torch?, focus modes, flash?
    Task SetZoomAsync(double zoom); Task SetTorchAsync(bool on); Task SetFocusAsync(SkiaFocusMode mode, Point? normalizedPoint);
    Task<SkiaPhoto> CapturePhotoAsync(SkiaPhotoRequest request);         // JPEG bytes + size; flash mode
    Task StartRecordingAsync(SkiaRecordingRequest request);              // audio?, bitrate, fps, quality
    Task<SkiaRecording> StopRecordingAsync();                            // file path + duration + mime
    /// <summary>Luminance at ≤ maxSide pixels for analyzers; null when no new frame since the last call.</summary>
    SkiaLumaFrame? TryGetAnalysisFrame(int maxSide);                     // pooled buffer, Width, Height, Rotation, Mirrored, Timestamp
    event EventHandler<string>? Failed;                                  // track ended, device unplugged, permission revoked
}
```

`SkiaCameraViewHandler : SkiaViewHandler<CameraView, SkiaVideoView>, ICameraViewController` lives in
`Shiny.Maui.Controls.Camera.Skia`. It keeps the DOM handler's proven start/stop **generation counter** so a slow
start never wins over a newer stop.

| Feature | Web | macOS | Notes |
|---|---|---|---|
| **Permission** | `getUserMedia` prompt; `navigator.permissions.query({name:'camera'})` for state; secure context required (HTTPS/localhost) | `AVCaptureDevice.GetAuthorizationStatus` / `RequestAccessForMediaTypeAsync(AVAuthorizationMediaType.Video/Audio)`; app needs `NSCameraUsageDescription`/`NSMicrophoneUsageDescription` and, if sandboxed, `com.apple.security.device.camera`/`.audio-input` | Denied → `OnCameraError` + `RequestPermissionAsync` returns false |
| **Enumeration** | `enumerateDevices()` (labels only after permission); facing guessed from the label until opened (as the DOM handler does) | `AVCaptureDeviceDiscoverySession` (`BuiltInWideAngleCamera`, `External`, `ContinuityCamera`); `Position` gives facing | |
| **Switching** | stop the tracks → `getUserMedia({deviceId | facingMode})` | `BeginConfiguration` → swap `AVCaptureDeviceInput` → `CommitConfiguration` (no session restart) | `Facing`/`CameraId` mappers restart |
| **Preview** | `MediaStream` on a parked `<video>`, same texture pump as playback | `AVCaptureVideoDataOutput` → CVMetalTextureCache | `ShowPreview=false` hides the node's image only; the session keeps running |
| **ScaleMode** | `SkiaVideoView.Aspect` (Fit/Fill) | same | |
| **Mirroring** | front/`user` and desktop webcams (no facing reported) mirror the **preview only** | front/external/Continuity mirror the preview; `AVCaptureConnection.AutomaticallyAdjustsVideoMirroring=false` so frames stay unmirrored | Stills and recordings are never mirrored; `VideoFrame.IsMirrored` tells analyzers |
| **Rotation** | none (the browser delivers upright frames) | none on mac (fixed sensors) | `ISkiaVideoFrameSource.Rotation` is the iOS/Android seam (sensor orientation + `CameraView.Orientation`) |
| **Photo** | `ImageCapture.takePhoto()` (full sensor resolution, Chrome) else the analysis canvas grab at track size → JPEG bytes | `AVCapturePhotoOutput.CapturePhoto` (JPEG, `PhotoQuality` → prioritization, `FlashMode`) | Effects then baked in managed code: decode → draw with the same filter/shader/draw effects into a raster `SKSurface` → `Encode(Jpeg, PhotoJpegQuality*100)` → each `ICaptureEffect.ApplyAsync`. Same code on both platforms |
| **Recording** | `MediaRecorder` on the stream (+ audio track); WebM or MP4 by browser; bytes → wasm FS file (port of the DOM code) | `AVCaptureMovieFileOutput` alongside the data output (macOS supports both at once; confirm in M5) → `.mov`/`.mp4` | Raw stream in v1 (pixel effects `StillOnly`). Baked effects later via an encoder fed from our composited frames (web `canvas.captureStream`/WebCodecs; mac `AVAssetWriter`) |
| **Torch / zoom** | `track.applyConstraints({advanced:[{torch}|{zoom}]})` where `getCapabilities()` exposes them (mostly Chrome Android) | `LockForConfiguration` → `TorchMode`, `VideoZoomFactor` (range from `MinAvailableVideoZoomFactor`/`MaxAvailable…`) | Range → `OnZoomRangeChanged`; the package's pinch-to-zoom gesture works because pinch is a MAUI gesture (check the Skia pinch recognizer covers trackpad magnify on mac) |
| **Focus** | `focusMode` constraint + `pointsOfInterest` where supported | `FocusMode` (`ContinuousAutoFocus`/`AutoFocus`/`Locked`), `FocusPointOfInterest` | Tap-to-focus: map the tap through `SkiaVideoView.VideoRect` to normalized sensor coordinates |
| **Flash** | n/a (report unsupported) | `AVCapturePhotoSettings.FlashMode` where the device has one | |
| **Effects** | `IColorEffect` → `SKColorFilter.CreateColorMatrix(matrix)`; `INativeEffect.AgslShader` → `SKRuntimeEffect.CreateShader(agsl)` with the frame as the `AgslInputName` child (`SKRuntimeShaderBuilder`); `IDrawEffect` via `DrawOver` + `Microsoft.Maui.Graphics.Skia.SkiaCanvas`; `Css`/`CoreImage` ignored | same code | Report support through `EffectSupport`: `Full` for preview, `StillOnly` for recordings. AGSL compile errors → effect disabled + `OnCameraError` once |
| **Analysis / barcode** | `TryGetAnalysisFrame`: `drawImage` to an `OffscreenCanvas` at `AnalysisResolution` (≤ 640 px default), `getImageData`, Y = (77R+150G+29B)>>8 computed in JS into a `Uint8Array` copied into a pooled managed buffer | BGRA buffer → luminance into a pooled buffer on the capture queue (or the Y plane directly if we request `420YpCbCr8BiPlanarFullRange` for the analysis output) | See below |

**Analysis runner** (in the adapter, `SkiaFrameAnalysisRunner`):
1. A frame tick (the same `FrameAvailable`) arrives while `view.Analyzer is { IsEnabled: true }`, the analyzer's
   `WantsFrame()` is true, and nothing is in flight. Then `TryGetAnalysisFrame`, wrapped in a pooled
   `SkiaLumaVideoFrame : VideoFrame` (`Format = Grayscale8`, `MaterializeLuminance()` returns the buffer, `Dispose`
   returns it to the pool).
2. `await analyzer.AnalyzeAsync(frame, ct)`: the threadpool on mac, inline on WASM.
3. `view.OnOverlaysChanged(boxes, view.ScanWindow, frame.Width, frame.Height)` on the UI thread. `CameraOverlayView`
   (a `GraphicsView`, drawn) paints the boxes **over** the preview. That works because the preview is a texture
   (§1.1).
4. `OnAttached/OnDetached/OnDiscontinuity` on analyzer change, camera switch and stop.

The `net11.0` `BarcodeAnalyzer` (ZXing) needs nothing else. `AudioAnalyzer` on the camera (microphone PCM: web
`AudioWorklet` on the mic track, mac `AVCaptureAudioDataOutput`) is part of M6.

---

## 4. Project structure, seams, interop, threading

### 4.1 Projects

| Project | TFM | New contents |
|---|---|---|
| `src/Platform.Maui.Skia` | `net11.0` | `Media/SkiaExternalTexture.cs`, `Media/SkiaGpuFrame.cs`, `Media/ISkiaVideoFrameSource.cs`, `Media/SkiaVideoView.cs`, `Media/ISkiaMediaPlatform.cs` (player, camera, DTOs), shared overlay-placement helper extracted from `SkiaNativeViewHost` |
| `src/Platform.Maui.Skia.Web` | `net11.0-browser` | `WebRenderers.cs`: each renderer implements `ISkiaGpuFrame`. `Media/WebVideoSource.cs` (texture pump per renderer), `Media/WebMediaPlayer.cs`, `Media/WebCamera.cs`, `Media/WebMediaPlatform.cs`, `Interop/SkiaMediaJs.cs`, `wwwroot/maui-skia-media.js` (**lazy-loaded** on first player/camera, so apps without media download nothing) |
| `src/Platform.Maui.Skia.MacOS` | `net11.0-macos` | `SkiaMetalView`: `ISkiaGpuFrame` + `OnCompleted` via `AddCompletedHandler`. `Media/MacMetalTextures.cs` (CVMetalTextureCache), `Media/MacPlayerVideoSource.cs` (display link), `Media/MacMediaPlayer.cs`, `Media/MacCamera.cs`, `Media/MacNowPlaying.cs`, `Media/MacMediaPlatform.cs` |
| `src/Shiny.Maui.Controls.MediaElement.Skia` (new) | `net11.0` | `SkiaMediaPlayerBackend`, `SkiaMediaSurfaceHandler` (+ `[UnsafeAccessor]` `AttachOutput`/`DetachOutput`), `SkiaVideoTextHandler` + `SkiaVideoTextNode`, `UseShinyMediaElementSkia()` |
| `src/Shiny.Maui.Controls.Camera.Skia` (new) | `net11.0` | `SkiaCameraViewHandler`, `SkiaFrameAnalysisRunner`, `SkiaLumaVideoFrame`, `SkiaCameraEffects` (colour matrix, AGSL, draw effects, still baking), `UseShinyCameraSkia()` |
| `samples/SampleSkia/SampleSkia.Shared` | | Port `CameraWebPage`, `MediaElementWebPage` and `Media/VideoTextPage` as gallery pages (no sample-side workarounds: gaps get fixed in the backend) |

**Why engines in the hosts, not in per-control platform packages.** Texture import needs renderer internals
(`WebGpuRenderer`'s recorder, the GL context, the MTKView's command buffer) that are rightly `internal`. Players and
cameras are generic platform services, like `ISkiaNativeViews` web views, and any future integration can reuse
them (a Lottie-video control, a SkiaSharp video-texture helper). The adapters then stay plain `net11.0` with one
build for every host, like `Platform.Maui.Skia.SkiaSharp`. Cost: the host packages grow by ~1.5k lines each.
On the web, trimming removes them when unused and the JS is lazy. On mac, AVFoundation is a system framework. If size
ever matters, the `Media/` folders can move out to `Platform.Maui.Skia.{Web,MacOS}.Media` add-on packages without
changing the core seam.

**Apple code sharing for iOS later:** keep the AVFoundation code free of AppKit, except the display link and the PiP
layer. Put it in `src/Platform.Maui.Skia.Apple/Media/*.cs`, compiled into both hosts with
`<Compile Include="..\Platform.Maui.Skia.Apple\Media\**\*.cs" />`. Start with the mac host; split when iOS lands.

### 4.2 Registration (zero reflection)

```csharp
builder.UseMauiAppSkiaWeb(_ => new App())            // host registers ISkiaMediaPlatform with a factory
       .UseShinyMediaElementSkia()                   // handlers.AddHandler<MediaSurface>(_ => new SkiaMediaSurfaceHandler()),
                                                     // AddHandler<VideoText>(_ => new SkiaVideoTextHandler()), MediaPlayerBackends.Factory = ...
       .UseShinyCameraSkia();                        // AddHandler<CameraView>(_ => new SkiaCameraViewHandler()), plus the
                                                     // package's shared services (see below)
```

- Factories only: `AddHandler<TView, THandler>()` and type-based `AddSingleton<,>` are banned by `BannedSymbols.txt`.
- `UseShinyCamera()` on `net11.0` (which the DOM backend calls for `IMediaService`) is third-party code. Check what it
  registers. If it activates types by reflection or registers a conflicting handler, register `IMediaService` and its
  options ourselves with factories instead of calling it.
- Each adapter project imports `NoReflection.props`, like every Skia project.

### 4.3 JS interop shape (web)

- `[JSImport]` partial `SkiaMediaJs` against module `maui-skia-media`, imported on first use (`JSHost.ImportAsync`).
- **Integer handles**, not `JSObject`s, for players, cameras and textures, like `WebFrames`/`createFrame`.
- **One callback**: `[JSExport] static void OnMediaEvent(int id, int kind, double a, double b, string? text)`
  dispatches to the `WebMediaPlayer`/`WebCamera` by id. No JSON on hot paths; JSON only for one-off payloads
  (device lists, track capabilities).
- Hot-path calls per drawn frame: one `videoToTexture(id, backend)` returning an `int` (Dawn handle, GL id, or 0 when
  there's no new frame and the previous texture can be reused). The CPU path passes a `Span<byte>` view to copy into.
- Buffers (photos, recordings, PCM): the DOM camera's `takeBuffer(id)` + `copyBuffer(id, view)` pattern.

### 4.4 Asset selection on Skia heads

Add `src/Platform.Maui.Skia/build/PortableAssets.targets`, imported by the mac host's `buildTransitive` and by
samples. After `ResolvePackageAssets`, for each package in an item list (`SkiaPortablePackage Include=
"Shiny.Maui.Controls.Camera;Shiny.Maui.Controls.MediaElement;Shiny.Maui.Controls.Analysis;Shiny.Maui.Controls.Analysis.Barcode;…"`),
it replaces the resolved `ResolvedCompileFileDefinitions`/`RuntimeCopyLocalItems` for `lib/net11.0-<platform>` with
the package's `lib/net11.0` files. The same target is what the iOS/Android spike needs for MAUI itself, so build it
generically there and reuse it. No reflection is involved; it's an MSBuild item swap.

### 4.5 Threading

- **Web:** single-threaded WASM. Every JS callback, decode notification and analyzer run is on the main thread.
  Analyzer work must stay short. ZXing at 640 px under the Mono **interpreter** is a risk (S6): throttle analysis to
  ≤ 5 fps and let `AnalysisResolution` go smaller.
- **macOS:** AVFoundation delivers on its own serial queues. Sources keep a "latest frame" slot written with
  `Interlocked.Exchange` and post **one** coalesced notification to the main thread. `FrameAvailable`, all
  `ISkiaMediaPlayer.Event`s, `SkiaView.Invalidate` and every Shiny callback (`OnOverlaysChanged`, `StateChanged`) run
  on main. Analyzers run on the threadpool with max one in flight. CVMetalTexture creation happens on main at draw
  time, the only place the GPU frame is known.

---

## 5. Verification, risks, phases

### 5.1 Testing

- **Scene tests on `Snapshot()` (CPU, any OS):** a `FakeVideoFrameSource` (a checkerboard with a frame counter)
  drives `SkiaVideoView`. Golden PNGs check Fit/Fill/Stretch, mirroring, rotation 90/180/270, a rounded `Border`
  clip, rotation/scale transforms, a drawn bar *over* the video, the `VideoText` overlay and mask modes, and the
  camera colour matrix and an AGSL shader. These live in a test project, not in the sample (no sample hacks), and
  are the readme's planned `Snapshot()`-based tests.
- **Chrome (web):** the publish recipe from the readme (`dotnet publish samples/SampleSkia/SampleSkia.Web …`,
  `python3 -m http.server`).
  - Log the import path once per source (`[maui-skia] video: WebGpu texture`, `… overlay fallback: CORS`).
  - Run with `PreferredBackends` forced to WebGl and Raster to cover all three importers.
  - Camera without hardware or prompts: launch Chrome with `--use-fake-device-for-media-stream
    --use-fake-ui-for-media-stream`, and `--use-file-for-fake-video-capture=qr.y4m` (a clip containing a QR code) so
    the barcode path is checked end to end.
  - Check pixels: a screenshot at a known point shows video colour and the transport bar is visible over it.
  - Pacing: a debug counter (presented frames from `requestVideoFrameCallback` metadata vs drawn frames) shown
    through `SkiaDiagnostics`; the Performance panel for frame cost; `chrome://media-internals` to confirm players
    are destroyed after navigating away 20 times.
  - Browser matrix: Chrome and Edge (WebGPU); Safari 26 (WebGPU; confirm `copyExternalImageToTexture` with video);
    Firefox (WebGPU where shipped, else WebGL2).
- **macOS:**
  - `SKIA_SNAPSHOT=/tmp/shot.png` renders through `Snapshot()`, which exercises the **CPU** frame path. Extend the
    hook with `SKIA_SNAPSHOT_ROUTE=<gallery route>` and `SKIA_SNAPSHOT_DELAY=<seconds>` so it can open the media page
    and wait for the first frame.
  - Add `SKIA_SNAPSHOT_GPU=1`: read back the presented drawable (`FramebufferOnly = false` is already set) to cover
    the Metal texture path the CPU snapshot skips.
  - Reset camera permission between runs with `tccutil reset Camera org.shiny.skia.sample`.
  - Without a camera (CI), the scene tests' fake source covers rendering. Device behaviour is checked manually with
    a built-in or Continuity camera.
  - Leaks: navigate in and out 20 times; Instruments (Allocations / Metal) shows `AVPlayer`, `CVMetalTexture` and
    the display link released.

### 5.2 Spikes first (ordered by what they unblock)

| # | Spike | Question | Effort |
|---|---|---|---|
| **S1** | WebGPU video → Graphite | Within one frame: does `copyExternalImageToTexture(video)` + `WebGPU.importJsTexture` + `SKGraphiteBackendTexture.CreateDawn` + `SKImage.FromTexture(recorder, …)` draw correctly? Do the texture usage flags satisfy Graphite (it may require `TEXTURE_BINDING` only, or validate the format)? Is the release after an async `Submit` safe? **Go/no-go for the texture-first decision on web.** | 1–2 d |
| **S2** | Portable assets on the mac head | Can the MSBuild swap force the Shiny `lib/net11.0` assets in a `net11.0-macos` app, cleanly for restore, build and bundle? | 1 d |
| **S3** | Browser constraints | CORS taint detection and the reopen-without-`crossOrigin` fallback with the demo's MDN URLs. Does a parked (1×1, opacity 0) `<video>` keep decoding and firing `requestVideoFrameCallback` in Chrome and Safari, or is it throttled like off-screen muted autoplay? Does PiP work from the parked element? | 1 d |
| **S4** | Metal import | CVMetalTextureCache → Ganesh `FromTexture(canvas.Context, …)` in `SkiaMetalView.Draw`, with lifetime through `AddCompletedHandler`. `NSView.DisplayLink` cadence with an on-demand MTKView. | 1–2 d |
| **S5** | Redraw cost | Gallery page with a playing 1080p video on WebGPU (interpreted WASM) and on mac: ms per frame. Decides whether dirty-region repaint or layer caching moves into M2. | 1 d |
| S6 | ZXing on WASM | `BarcodeAnalyzer` at 640/480/320 px under the interpreter: ms per frame | 0.5 d |

### 5.3 Risks

1. **Full-window redraw at video frame rate** (S5). Mitigation: layer caching / dirty regions; the CPU renderer
   capped at 15 fps.
2. **Graphite/Dawn external-texture details on emdawnwebgpu** (S1). Mixing a WebGL2 video importer with the WebGPU UI
   isn't possible (different contexts). The fallback is to copy into a texture *Graphite created*
   (`SKGraphiteRecorder.CreateBackendTexture`, its handle exported to JS) instead of one JS created. Worst case: the
   CPU importer on the WebGPU renderer.
3. **Wrong package assets on Apple heads** (S2). Without the swap, the mac head loads an AppKit `NSView` handler and
   fails at runtime.
4. **CORS-less remote videos** fall back to an overlay, with the drawn transport bar hidden beneath it. This is
   visible in demos that use third-party URLs. Mitigation: document it; samples use same-origin or CORS-enabled
   media.
5. **ZXing performance in interpreted WASM** (S6): throttle and downscale; AOT now works with SkiaSharp kept
   interpreted ([web-aot.md](web-aot.md)), so measure again under AOT.
6. **Shiny contract drift:** `AttachOutput`/`DetachOutput` are internal (UnsafeAccessor by name). Pin the package
   version and add a test that fails if the accessor no longer binds.
7. **Browser gaps:** torch, zoom and focus constraints are mostly Chrome Android; `ImageCapture` is Chrome-only;
   HLS is Safari-only. Each is reported through capabilities, not faked.

### 5.4 Phases

| Phase | Content | Exit criteria | Effort |
|---|---|---|---|
| **M0** | Spikes S1–S6 | Written go/no-go per spike, appended to this doc | ~1 wk |
| **M1** | Core seam (`SkiaExternalTexture`, `SkiaGpuFrame`, `ISkiaVideoFrameSource`, `SkiaVideoView`, `ISkiaMediaPlatform`), renderers implement `ISkiaGpuFrame`, fake source + snapshot tests, overlay helper extracted from `SkiaNativeViewHost` | Golden tests green; no behaviour change for existing pages | 3–4 d |
| **M2** | **Web MediaElement + VideoText:** `WebMediaPlayer`, the three importers, `requestVideoFrameCallback` pacing, Uri/Resource/File sources, state/events, transport bar, fullscreen modal (+ optional page fullscreen), PiP, Media Session, wake lock, CORS overlay fallback; `Shiny.Maui.Controls.MediaElement.Skia`; gallery pages | The DOM demos behave the same in Chrome on all three renderers; the bar draws over the video | 1.5–2 wk |
| **M3** | **Web Camera:** permission, enumeration, switching, preview, mirroring, photo (+ baked effects), recording, torch/zoom/focus where exposed, colour/AGSL/draw effects, analysis runner + barcode; verify the `IMediaService` capture page | Fake-device Chrome run decodes the QR clip; photo and recording round-trip into `Image`/`MediaElement` | 1.5 wk |
| **M4** | **macOS MediaElement + VideoText:** AVPlayer engine, display link, CVMetalTextureCache import, now playing / remote commands, keep-screen-on, PiP spike → implementation, window fullscreen | Same demos on mac; `SKIA_SNAPSHOT` (CPU) and `SKIA_SNAPSHOT_GPU` both show the video frame | 1.5 wk |
| **M5** | **macOS Camera:** capture session, discovery/switching, preview, photo (flash, quality), movie recording, torch/zoom/focus, analysis frames, permissions/entitlements doc | Built-in and Continuity camera manual pass; barcode demo works | 1.5–2 wk |
| M6 (optional) | Analysis extras: media frame analysis, audio taps (web AudioWorklet, mac MTAudioProcessingTap / AVCaptureAudioDataOutput), `DecodeAudio`, captions; effects baked into recordings | `FrameAnalysis`/`AudioAnalysis`/`SourceAudioAnalysis` capabilities reported and demoed | ~2 wk |
| Later | **iOS:** shares the Apple `Media/` code; `CAMetalLayer` host with `CADisplayLink`; sensor rotation via `ISkiaVideoFrameSource.Rotation`; `AVAudioSession` for background audio. **Android:** ExoPlayer/CameraX → `SurfaceTexture` (GL `TEXTURE_EXTERNAL_OES`, wrapped with `GRGlTextureInfo` target `0x8D65`) or `HardwareBuffer` → Vulkan (`GRVkImageInfo`). **Windows:** Media Foundation / `MediaPlayer` → D3D11 shared texture → `GRD3DTextureResourceInfo` (or ANGLE GL). **Linux:** GStreamer `appsink` (or dmabuf) → GL/Vulkan texture. Each host only adds its `SkiaExternalTextureKind` to `ISkiaGpuFrame.Wrap` plus an `ISkiaMediaPlatform`; the adapters don't change. | | per host 2–3 wk |

**Rough totals:** web MVP (M0–M3) ≈ 5 weeks; web + macOS complete (M0–M5) ≈ 9–10 weeks; M6 adds ~2.

### 5.5 Code-style reminders for this work

- No `continue` in loops: filter first (`Where(e => e.IsEnabled).OfType<IColorEffect>()`), or invert the condition
  and nest.
- No objects constructed inside `if` conditions. Assign first:
  `using var bt = SKGraphiteBackendTexture.CreateDawn(handle); if (bt is not { IsValid: true }) return null;`
- No reflection anywhere. Internal Shiny members only through `[UnsafeAccessor]`; KVO and NSNotification observers
  through the lambda overloads; handlers and services registered with factories.
