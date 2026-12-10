using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Impeller.Media;
using Shiny.Controls.Analysis;
using Shiny.Maui.Controls.Analysis;

namespace Shiny.Maui.Controls.Camera.Impeller;

/// <summary>
/// Runs a <see cref="CameraView"/>'s <see cref="CameraView.Analyzer"/> on the Impeller backend, standing in for the package's
/// internal frame pipeline: on each preview frame, when the analyzer is enabled, nothing is in flight and
/// <see cref="IFrameAnalyzer.WantsFrame"/> says yes, the host is asked for that frame's luminance
/// (<see cref="IImpellerCameraSession.RequestLuminance"/>, downscaled to <see cref="CameraView.AnalysisResolution"/>); the
/// analyzer gets it as a <see cref="VideoFrame"/>, and its boxes go back to the view
/// (<see cref="CameraView.OnOverlaysChanged"/>, which a <c>CameraOverlayView</c> draws over the preview).
/// </summary>
/// <remarks>
/// At most one pass is in flight. <see cref="IFrameAnalyzer.OnAttached"/> / <see cref="IFrameAnalyzer.OnDetached"/>
/// alternate (attached while the handler is connected and the analyzer enabled; a detach during a pass waits for it to
/// end), and <see cref="IFrameAnalyzer.OnDiscontinuity"/> runs before the first frame of each camera session.
/// </remarks>
internal sealed class ImpellerFrameAnalysisRunner
{
	// How long a request may go unanswered (the host rebuilt its session, the frame was lost) before asking again.
	static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(1);

	readonly object _gate = new();
	readonly Func<CameraView?> _view;
	IFrameAnalyzer? _analyzer;
	IFrameAnalyzer? _attached;
	IFrameAnalyzer? _detachAfterPass;
	bool _connected;
	bool _enabled;
	RectF? _scanWindow;
	IImpellerCameraSession? _session;
	CancellationTokenSource? _sessionCts;
	readonly Stopwatch _clock = new();
	int _maxSide = 640;
	// 0 idle, 1 a frame was requested (at _requestedAt), 2 a pass is running.
	int _state;
	TimeSpan _requestedAt;
	bool _discontinuity;
	bool _unsupported;
	IReadOnlyList<OverlayBox> _latest = [];
	int _uprightWidth;
	int _uprightHeight;

	public ImpellerFrameAnalysisRunner(Func<CameraView?> view) => _view = view;

	// FrameAnalyzer raises its typed events through a dispatcher the host's pipeline injects (internal in the package).
	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "SetDispatcher")]
	static extern void SetDispatcher(FrameAnalyzer analyzer, Action<Action>? post);

	/// <summary>Frames are requested at this size (the longer side, in pixels).</summary>
	public void SetResolution(AnalysisResolution resolution)
		=> _maxSide = resolution switch
		{
			AnalysisResolution.Hd => 1280,
			AnalysisResolution.FullHd => 1920,
			_ => 640,
		};

	public void Connect()
	{
		_connected = true;
		Sync();
	}

	public void Disconnect()
	{
		SetSession(null);
		_connected = false;
		SetAnalyzer(null);
	}

	/// <summary>The view's analyzer (or none); boxes from the previous one are cleared.</summary>
	public void SetAnalyzer(IFrameAnalyzer? analyzer)
	{
		if (ReferenceEquals(analyzer, _analyzer))
		{
			Sync();
			return;
		}
		if (_analyzer is FrameAnalyzer old)
		{
			SetDispatcher(old, null);
			old.PropertyChanged -= OnAnalyzerPropertyChanged;
		}
		_analyzer = analyzer;
		if (analyzer is FrameAnalyzer current)
		{
			var view = _view();
			SetDispatcher(current, view is null ? null : action => view.Dispatcher.Dispatch(action));
			current.PropertyChanged += OnAnalyzerPropertyChanged;
		}
		lock (_gate)
			_latest = [];
		_discontinuity = true;
		Sync();
		Emit();
	}

	void OnAnalyzerPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName != FrameAnalyzer.IsEnabledProperty.PropertyName && e.PropertyName != FrameAnalyzer.ScanWindowProperty.PropertyName)
			return;
		Sync();
		Emit();
	}

	/// <summary>Recomputes enabled / scan window and keeps OnAttached / OnDetached in step.</summary>
	void Sync()
	{
		var analyzer = _analyzer;
		_enabled = _connected && analyzer is not null && (analyzer as FrameAnalyzer)?.IsEnabled != false;
		_scanWindow = _enabled ? (analyzer as FrameAnalyzer)?.ScanWindow : null;
		if (!_enabled)
		{
			lock (_gate)
				_latest = [];
		}
		var target = _enabled ? analyzer : null;
		if (ReferenceEquals(target, _attached))
			return;
		lock (_gate)
		{
			if (target is not null)
			{
				// Re-attached before a deferred detach ran: it no longer runs.
				if (ReferenceEquals(_detachAfterPass, target))
					_detachAfterPass = null;
				else
					Invoke(target.OnAttached);
			}
			if (_attached is { } previous)
			{
				if (_state == 2)
					_detachAfterPass = previous;
				else
					Invoke(previous.OnDetached);
			}
			_attached = target;
		}
	}

	/// <summary>The camera session frames come from (null when stopped). A new session is a discontinuity.</summary>
	public void SetSession(IImpellerCameraSession? session)
	{
		if (ReferenceEquals(session, _session))
			return;
		if (_session is { } old)
		{
			old.Video.FrameAvailable -= OnFrameAvailable;
			old.LuminanceReady -= OnLuminanceReady;
		}
		_sessionCts?.Cancel();
		_sessionCts?.Dispose();
		_sessionCts = null;
		_session = session;
		_unsupported = false;
		lock (_gate)
		{
			if (_state == 1)
				_state = 0;
		}
		_discontinuity = true;
		var hadBoxes = false;
		lock (_gate)
		{
			hadBoxes = _latest.Count > 0;
			_latest = [];
		}
		if (hadBoxes)
			Emit();
		if (session is null)
			return;
		_sessionCts = new CancellationTokenSource();
		_clock.Restart();
		session.Video.FrameAvailable += OnFrameAvailable;
		session.LuminanceReady += OnLuminanceReady;
	}

	// UI thread, once per preview frame: decide whether this frame is worth reading back.
	void OnFrameAvailable(object? sender, EventArgs e)
	{
		if (!_enabled || _unsupported || _session is not { } session || _attached is not { } analyzer)
			return;
		lock (_gate)
		{
			if (_state == 2 || (_state == 1 && _clock.Elapsed - _requestedAt < RequestTimeout))
				return;
		}
		bool wants;
		try
		{
			wants = analyzer.WantsFrame();
		}
		catch
		{
			wants = true;
		}
		if (!wants)
			return;
		lock (_gate)
		{
			_state = 1;
			_requestedAt = _clock.Elapsed;
		}
		if (session.RequestLuminance(_maxSide))
			return;
		_unsupported = true;
		lock (_gate)
			_state = 0;
	}

	// Any thread: the host read a frame back.
	void OnLuminanceReady(object? sender, ImpellerLumaFrame luma)
	{
		if (!ReferenceEquals(sender, _session) || _sessionCts is not { } cts || _attached is not { } analyzer || luma.Width <= 0 || luma.Height <= 0)
		{
			lock (_gate)
			{
				if (_state == 1)
					_state = 0;
			}
			return;
		}
		lock (_gate)
		{
			if (_state == 2)
				return;
			_state = 2;
		}
		var discontinuity = _discontinuity;
		_discontinuity = false;
		var frame = new ImpellerLumaVideoFrame(luma, discontinuity);
		_ = Task.Run(() => RunAsync(analyzer, frame, cts.Token));
	}

	async Task RunAsync(IFrameAnalyzer analyzer, ImpellerLumaVideoFrame frame, CancellationToken ct)
	{
		try
		{
			if (frame.IsDiscontinuity)
				analyzer.OnDiscontinuity();
			var boxes = await analyzer.AnalyzeAsync(frame, ct).ConfigureAwait(false);
			OnResult(analyzer, frame, boxes);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// An analyzer's failure must not take the camera down; the next frame tries again.
		}
		finally
		{
			frame.Dispose();
			IFrameAnalyzer? detach;
			lock (_gate)
			{
				_state = 0;
				detach = _detachAfterPass;
				_detachAfterPass = null;
			}
			if (detach is not null)
				Invoke(detach.OnDetached);
		}
	}

	void OnResult(IFrameAnalyzer analyzer, ImpellerLumaVideoFrame frame, IReadOnlyList<OverlayBox>? boxes)
	{
		var sideways = frame.Rotation is 90 or 270;
		var width = sideways ? frame.Height : frame.Width;
		var height = sideways ? frame.Width : frame.Height;
		var sizeChanged = width != _uprightWidth || height != _uprightHeight;
		_uprightWidth = width;
		_uprightHeight = height;
		lock (_gate)
		{
			if (!_enabled || !ReferenceEquals(analyzer, _attached))
				return;
			var next = boxes ?? [];
			if (next.Count == 0 && _latest.Count == 0 && !(sizeChanged && _scanWindow is not null))
				return;
			_latest = next;
		}
		Emit();
	}

	/// <summary>Hands the current boxes, scan window and upright frame size to the view, on its UI thread.</summary>
	void Emit()
	{
		if (_view() is not { } view)
			return;
		IReadOnlyList<OverlayBox> boxes;
		lock (_gate)
			boxes = _latest;
		var window = _scanWindow;
		var width = _uprightWidth;
		var height = _uprightHeight;
		if (view.Dispatcher.IsDispatchRequired)
			view.Dispatcher.Dispatch(() => _view()?.OnOverlaysChanged(boxes, window, width, height));
		else
			view.OnOverlaysChanged(boxes, window, width, height);
	}

	static void Invoke(Action hook)
	{
		try
		{
			hook();
		}
		catch
		{
			// Analyzer hooks are user code: a throwing one must not take the host down.
		}
	}

	/// <summary>A host's luminance read-back as the frame analyzers take it (8-bit grey, never mirrored in memory).</summary>
	sealed class ImpellerLumaVideoFrame : VideoFrame
	{
		readonly ImpellerLumaFrame _luma;

		public ImpellerLumaVideoFrame(ImpellerLumaFrame luma, bool discontinuity)
		{
			_luma = luma;
			Timestamp = luma.Timestamp;
			IsDiscontinuity = discontinuity;
		}

		public override int Width => _luma.Width;

		public override int Height => _luma.Height;

		public override int Rotation => _luma.Rotation;

		public override bool IsMirrored => _luma.Mirrored;

		public override VideoFrameFormat Format => VideoFrameFormat.Grayscale8;

		protected override byte[] MaterializeLuminance() => _luma.Data;
	}
}
