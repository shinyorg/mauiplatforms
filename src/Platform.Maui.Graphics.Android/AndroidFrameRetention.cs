namespace Microsoft.Maui.Platform.MauiGraphics.Android;

/// <summary>
/// Holds what retained frames still draw. A window's kept frame (see <see cref="MgSurfaceView"/>: a RenderNode with
/// the last whole frame plus patches of later damage) refers to the RenderNodes of cached pictures and to the bitmaps
/// of images, by reference. Discarding a node's display list or recycling a bitmap while a kept frame still draws it
/// would blank that part of the window (or worse), so those releases wait here until every window has recorded a whole
/// frame since: no kept frame can refer to them then.
/// </summary>
internal static class AndroidFrameRetention
{
	static readonly object s_lock = new();
	static readonly List<(long Epoch, IDisposable Item)> s_retired = new();
	// Each window that keeps frames, and the epoch its last whole frame started in.
	static readonly Dictionary<object, long> s_windows = new();
	static long s_epoch;

	/// <summary>Releases kept by windows' frames: a window draws a whole frame again once there are too many.</summary>
	public static int Pending
	{
		get
		{
			lock (s_lock)
				return s_retired.Count;
		}
	}

	/// <summary>Releases <paramref name="item"/> now, or once no kept frame can refer to it.</summary>
	public static void Retire(IDisposable? item)
	{
		if (item is null)
			return;
		lock (s_lock)
		{
			if (s_windows.Count > 0)
			{
				s_retired.Add((s_epoch, item));
				return;
			}
		}
		item.Dispose();
	}

	/// <summary>
	/// <paramref name="window"/> starts recording a whole frame, which replaces everything it kept: what was retired
	/// before now no longer concerns it.
	/// </summary>
	public static void BeginWholeFrame(object window)
	{
		lock (s_lock)
			s_windows[window] = ++s_epoch;
	}

	/// <summary>After a whole frame is posted: releases what no window's kept frame refers to any more.</summary>
	public static void Release()
	{
		List<IDisposable> released;
		lock (s_lock)
		{
			var oldest = s_windows.Count == 0 ? long.MaxValue : s_windows.Values.Min();
			released = s_retired.Where(r => r.Epoch < oldest).Select(r => r.Item).ToList();
			s_retired.RemoveAll(r => r.Epoch < oldest);
		}
		foreach (var item in released)
			Dispose(item);
	}

	/// <summary><paramref name="window"/> keeps no frame any more (its surface went away).</summary>
	public static void Stop(object window)
	{
		lock (s_lock)
			s_windows.Remove(window);
		Release();
	}

	static void Dispose(IDisposable item)
	{
		try
		{
			item.Dispose();
		}
		catch (Exception ex)
		{
			MgDiagnostics.ReportUnhandled("release", ex);
		}
	}
}
