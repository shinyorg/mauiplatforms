namespace Bench;

/// <summary>
/// What each frame cost to make, from the drawn backend's own frame statistics: the scene's render on the UI thread and
/// the host's whole frame (render, GPU submit, present) and its present share, where a host waits for a free buffer
/// when it's ahead of the display (Android's eglSwapBuffers, unlockCanvasAndPost; 0 where not measured). The display clock (<see cref="FrameClock"/>) caps every build at
/// the refresh rate; this shows how much of each frame was used, so a faster renderer shows up even when nothing is
/// dropped. Empty on the native and DOM heads (their drawing happens in the OS or the browser).
/// </summary>
public static class FrameCost
{
	static List<double>? s_scene;
	static List<double>? s_host;
	static List<double>? s_present;

	/// <summary>Whether the head's backend reports frame costs.</summary>
	public static bool Supported =>
#if BENCH_SKIA || BENCH_IMPELLER || BENCH_GRAPHICS
		true;
#else
		false;
#endif

	public static void Start()
	{
		var scene = new List<double>(512);
		var host = new List<double>(512);
		var present = new List<double>(512);
		s_scene = scene;
		s_host = host;
		s_present = present;
		// The hosts can draw on a render thread: the lists are swapped out under a lock.
#if BENCH_SKIA
		Microsoft.Maui.Platform.Skia.SkiaFrameStats.SceneFrameObserver = ms => Add(scene, ms);
		Microsoft.Maui.Platform.Skia.SkiaFrameStats.HostFrameObserver = ms => Add(host, ms);
		Microsoft.Maui.Platform.Skia.SkiaFrameStats.PresentFrameObserver = ms => Add(present, ms);
#elif BENCH_IMPELLER
		Microsoft.Maui.Platform.Impeller.ImpellerFrameStats.SceneFrameObserver = ms => Add(scene, ms);
		Microsoft.Maui.Platform.Impeller.ImpellerFrameStats.HostFrameObserver = ms => Add(host, ms);
		Microsoft.Maui.Platform.Impeller.ImpellerFrameStats.PresentFrameObserver = ms => Add(present, ms);
#elif BENCH_GRAPHICS
		Microsoft.Maui.Platform.MauiGraphics.MgFrameStats.SceneFrameObserver = ms => Add(scene, ms);
		Microsoft.Maui.Platform.MauiGraphics.MgFrameStats.HostFrameObserver = ms => Add(host, ms);
		Microsoft.Maui.Platform.MauiGraphics.MgFrameStats.PresentFrameObserver = ms => Add(present, ms);
#endif
	}

	/// <summary>Stops collecting: the scene, host and present frame times (ms) since <see cref="Start"/>.</summary>
	public static (List<double> Scene, List<double> Host, List<double> Present) Stop()
	{
#if BENCH_SKIA
		Microsoft.Maui.Platform.Skia.SkiaFrameStats.SceneFrameObserver = null;
		Microsoft.Maui.Platform.Skia.SkiaFrameStats.HostFrameObserver = null;
		Microsoft.Maui.Platform.Skia.SkiaFrameStats.PresentFrameObserver = null;
#elif BENCH_IMPELLER
		Microsoft.Maui.Platform.Impeller.ImpellerFrameStats.SceneFrameObserver = null;
		Microsoft.Maui.Platform.Impeller.ImpellerFrameStats.HostFrameObserver = null;
		Microsoft.Maui.Platform.Impeller.ImpellerFrameStats.PresentFrameObserver = null;
#elif BENCH_GRAPHICS
		Microsoft.Maui.Platform.MauiGraphics.MgFrameStats.SceneFrameObserver = null;
		Microsoft.Maui.Platform.MauiGraphics.MgFrameStats.HostFrameObserver = null;
		Microsoft.Maui.Platform.MauiGraphics.MgFrameStats.PresentFrameObserver = null;
#endif
		var scene = s_scene ?? [];
		var host = s_host ?? [];
		var present = s_present ?? [];
		s_scene = null;
		s_host = null;
		s_present = null;
		lock (scene)
		lock (host)
		lock (present)
			return ([.. scene], [.. host], [.. present]);
	}

	static void Add(List<double> list, double ms)
	{
		lock (list)
			list.Add(ms);
	}
}
