using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Skia;
using Microsoft.Maui.Platform.Skia.Handlers;
using Microsoft.Maui.Platform.Skia.Media;
using Microsoft.Maui.Platform.Skia.Text;
using Shiny.Controls.Media;
using SkiaSharp;

namespace Shiny.Maui.Controls.Media.Skia;

/// <summary>
/// <see cref="VideoText"/> on the Skia backend: a looping, muted video seen only through the letters of the text, or
/// behind an overlay with the letters knocked out of it. The <c>net11.0</c> VideoText has no mask and shows a fallback
/// label, so this handler replaces the whole control (as the DOM backend's does) and draws it: video, then the text
/// as a DstIn / DstOut mask, with the backend's own fonts (custom fonts work in both modes).
/// </summary>
public class SkiaVideoTextHandler : SkiaViewHandler<VideoText, SkiaVideoTextNode>
{
	public static IPropertyMapper<VideoText, SkiaVideoTextHandler> Mapper =
		new PropertyMapper<VideoText, SkiaVideoTextHandler>(SkiaViewHandler.ViewMapper)
		{
			[nameof(VideoText.Source)] = MapSource,
			[nameof(VideoText.IsMuted)] = MapIsMuted,
			[nameof(VideoText.Text)] = MapText,
			[nameof(VideoText.FontFamily)] = MapText,
			[nameof(VideoText.FontSize)] = MapText,
			[nameof(VideoText.FontAttributes)] = MapText,
			[nameof(VideoText.OverlayColor)] = MapText,
			[nameof(VideoText.OverlayOpacity)] = MapText,
			[nameof(VideoText.Marquee)] = MapText,
			[nameof(VideoText.MarqueeDuration)] = MapText,
			// The fallback label is what net11.0 VideoText shows without a mask; this handler is the mask.
			[nameof(IContentView.Content)] = static (_, _) => { },
		};

	public SkiaVideoTextHandler() : base(Mapper)
	{
	}

	protected override SkiaVideoTextNode CreatePlatformView() => new();

	protected override void ConnectHandler(SkiaVideoTextNode platformView)
	{
		base.ConnectHandler(platformView);
		platformView.Player = SkiaMediaPlayerBackend.ResolvePlatform()?.CreatePlayer();
		MapSource(this, VirtualView);
		MapText(this, VirtualView);
	}

	protected override void DisconnectHandler(SkiaVideoTextNode platformView)
	{
		var player = platformView.Player;
		platformView.Player = null;
		player?.Dispose();
		base.DisconnectHandler(platformView);
	}

	// Like the other platforms: fill the width, 200 high when nothing constrains it.
	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 320, double.IsFinite(heightConstraint) ? heightConstraint : 200);

	public static void MapSource(SkiaVideoTextHandler handler, VideoText view)
	{
		if (handler.PlatformView is not { } node)
			return;
		node.MediaSource = view.Source switch
		{
			UriMediaSource { Uri: { } uri } => SkiaMediaSource.FromUrl(uri.OriginalString),
			ResourceMediaSource { Path: { Length: > 0 } path } => SkiaMediaSource.FromAppPackage(path),
			FileMediaSource { Path: { Length: > 0 } path } => SkiaMediaSource.FromFile(path),
			_ => null,
		};
		node.IsMuted = view.IsMuted;
	}

	public static void MapIsMuted(SkiaVideoTextHandler handler, VideoText view)
	{
		if (handler.PlatformView is { } node)
			node.IsMuted = view.IsMuted;
	}

	public static void MapText(SkiaVideoTextHandler handler, VideoText view)
	{
		if (handler.PlatformView is not { } node)
			return;
		node.Semantics.Description = string.IsNullOrEmpty(view.Text) ? null : view.Text;
		node.SetText(new SkiaVideoTextStyle(
			view.Text ?? "",
			view.FontFamily,
			view.FontSize,
			view.FontAttributes.HasFlag(FontAttributes.Bold),
			view.FontAttributes.HasFlag(FontAttributes.Italic),
			view.OverlayColor is { Alpha: > 0 } color ? color.WithAlpha((float)(color.Alpha * Math.Clamp(view.OverlayOpacity, 0, 1))) : null,
			view.MarqueeDuration > TimeSpan.Zero ? view.Marquee : MarqueeDirection.None,
			view.MarqueeDuration));
	}
}

/// <summary>What <see cref="SkiaVideoTextNode"/> draws.</summary>
public sealed record SkiaVideoTextStyle(
	string Text, string? FontFamily, double FontSize, bool Bold, bool Italic, Color? Overlay, MarqueeDirection Marquee, TimeSpan MarqueeDuration);

/// <summary>Draws a video masked by text (see <see cref="SkiaVideoTextHandler"/>).</summary>
public class SkiaVideoTextNode : SkiaVideoView
{
	ISkiaMediaPlayer? _player;
	SkiaMediaSource? _source;
	bool _muted = true;
	bool _attached;
	SkiaVideoTextStyle _style = new("", null, 0, false, false, null, MarqueeDirection.None, TimeSpan.Zero);
	TextLayout? _measure;
	float _lineHeight;
	string? _measureKey;
	TimeSpan? _marqueeStart;
	TimeSpan _marqueeNow;

	public SkiaVideoTextNode()
	{
		Aspect = SkiaVideoAspect.Fill;
		ClipsToBounds = true;
	}

	/// <summary>The node's own player: muted, looping and playing while the node is on screen.</summary>
	public ISkiaMediaPlayer? Player
	{
		get => _player;
		set
		{
			if (_player is not null)
				_player.Event -= OnPlayerEvent;
			_player = value;
			base.Source = value?.Video;
			if (value is null)
				return;
			value.Event += OnPlayerEvent;
			value.Loop = true;
			value.Muted = _muted;
			Open();
		}
	}

	/// <summary>What the node's player opens.</summary>
	public SkiaMediaSource? MediaSource
	{
		get => _source;
		set
		{
			if (Equals(_source, value))
				return;
			_source = value;
			Open();
		}
	}

	public bool IsMuted
	{
		get => _muted;
		set
		{
			_muted = value;
			if (_player is null)
				return;
			_player.Muted = value;
			if (_attached)
				_player.Play();
		}
	}

	void Open()
	{
		if (_player is null)
			return;
		_player.Open(_source);
		if (_attached && _source is not null)
			_player.Play();
	}

	// Audible autoplay needs a user gesture first. A frozen decorative loop is worse than a silent one.
	void OnPlayerEvent(object? sender, SkiaMediaEvent e)
	{
		if (e.Kind != SkiaMediaEventKind.Blocked || _player is null || _muted)
			return;
		_player.Muted = true;
		_player.Play();
	}

	protected override void OnAttached()
	{
		base.OnAttached();
		_attached = true;
		if (_source is not null)
			_player?.Play();
		ScheduleMarquee();
	}

	protected override void OnDetached()
	{
		_attached = false;
		_player?.Pause();
		base.OnDetached();
	}

	public void SetText(SkiaVideoTextStyle style)
	{
		_style = style;
		_marqueeStart = null;
		Invalidate();
		ScheduleMarquee();
	}

	void ScheduleMarquee()
	{
		if (_attached && _style.Marquee != MarqueeDirection.None)
			RequestAnimationFrame(OnMarqueeFrame);
	}

	void OnMarqueeFrame(TimeSpan now)
	{
		_marqueeStart ??= now;
		_marqueeNow = now;
		Invalidate();
		ScheduleMarquee();
	}

	TextLayout Layout(float fontSize, float lineHeight)
	{
		var style = new TextStyle
		{
			FontFamily = string.IsNullOrWhiteSpace(_style.FontFamily) ? null : _style.FontFamily,
			FontSize = fontSize,
			FontWeight = _style.Bold ? 700 : 400,
			Italic = _style.Italic,
			Color = SKColors.Black,
		};
		var text = string.Join('\n', VideoTextLayout.SplitLines(_style.Text));
		return new TextLayout(text, style, new TextLayoutOptions
		{
			LineBreakMode = LineBreakMode.NoWrap,
			Alignment = Microsoft.Maui.TextAlignment.Center,
			LineHeight = lineHeight,
		});
	}

	protected override void OnDraw(SKCanvas canvas)
	{
		if (Width <= 0 || Height <= 0)
			return;
		var bounds = Bounds.ToSKRect();
		var hasText = _style.Text.Length > 0;

		// Glyph extents at 100 units predict every other size (text scales linearly).
		var key = $"{_style.Text}\u0001{_style.FontFamily}\u0001{_style.Bold}\u0001{_style.Italic}\u0001{SkiaFonts.Generation}";
		if (_measureKey != key)
		{
			// The layout's line height multiplies the font's own spacing: pick the factor that gives the other
			// platforms' pitch (VideoTextLayout.LineHeight × the font size).
			var natural = hasText ? Layout(100, 0) : null;
			var naturalLine = natural?.Lines.Count > 0 ? natural.Lines[0].Height : 0;
			_lineHeight = naturalLine > 0 ? (float)(VideoTextLayout.LineHeight * 100 / naturalLine) : 0;
			_measure = hasText ? Layout(100, _lineHeight) : null;
			_measureKey = key;
		}
		var measured = _measure?.Size ?? Size.Zero;
		var fontSize = (float)VideoTextLayout.ResolveFontSize(_style.FontSize, measured.Width, measured.Height, 100, Width, Height, _style.Marquee);
		var text = hasText && fontSize > 0 ? Layout(fontSize, _lineHeight) : null;

		if (_style.Overlay is { } overlay)
		{
			// The video, then a sheet over it with the letters knocked out.
			base.OnDraw(canvas);
			canvas.SaveLayer(bounds, null);
			using (var sheet = new SKPaint { Color = overlay.ToSK() })
				canvas.DrawRect(bounds, sheet);
			DrawText(canvas, text, SKBlendMode.DstOut);
			canvas.Restore();
		}
		else
		{
			// The video seen only through the letters (nothing at all without text).
			canvas.SaveLayer(bounds, null);
			base.OnDraw(canvas);
			DrawText(canvas, text, SKBlendMode.DstIn);
			canvas.Restore();
		}
	}

	void DrawText(SKCanvas canvas, TextLayout? text, SKBlendMode blend)
	{
		using var paint = new SKPaint { BlendMode = blend };
		canvas.SaveLayer(paint);
		if (text is not null)
		{
			var size = text.Size;
			var (dx, dy) = (0d, 0d);
			if (_style.Marquee != MarqueeDirection.None && _marqueeStart is { } start)
			{
				var seconds = Math.Max(0.1, _style.MarqueeDuration.TotalSeconds);
				var progress = ((_marqueeNow - start).TotalSeconds % seconds) / seconds;
				(dx, dy) = VideoTextLayout.MarqueeOffset(_style.Marquee, progress, Width, Height, size.Width, size.Height);
			}
			var x = (float)((Width - size.Width) / 2 + dx);
			var y = (float)((Height - size.Height) / 2 + dy);
			text.Draw(canvas, x, y, (float)size.Width);
		}
		canvas.Restore();
	}

	protected override void OnSizeChanged()
	{
		base.OnSizeChanged();
		Invalidate();
	}
}
