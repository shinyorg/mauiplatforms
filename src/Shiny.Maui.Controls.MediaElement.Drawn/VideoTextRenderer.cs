using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform.Drawn;
using Microsoft.Maui.Platform.Drawn.Media;
using Shiny.Controls.Media;

namespace Shiny.Maui.Controls.Media.Drawn;

/// <summary>
/// <see cref="VideoText"/> on every drawn backend: a looping, muted video seen only through the letters of the text, or
/// behind an overlay with the letters knocked out of it. The <c>net11.0</c> VideoText has no mask and shows a fallback
/// label, so this renderer replaces the whole control (as the DOM backend's handler does) with a
/// <see cref="DrawnVideoView"/> whose mask is the text, drawn through <see cref="ICanvas"/> with the backend's fonts.
/// </summary>
public sealed class VideoTextRenderer : DrawnRenderer
{
	readonly DrawnVideoView _video = new() { Aspect = DrawnVideoAspect.Fill };
	IDrawnMediaPlayer? _player;
	DrawnMediaSource? _source;
	bool _muted = true;
	TimeSpan? _marqueeStart;
	TimeSpan _marqueeNow;
	bool _animating;

	VideoText Text => (VideoText)VirtualView;

	protected override void OnAttached()
	{
		base.OnAttached();
		_video.DrawMask = DrawText;
		SetContent(_video);
		_player = DrawnMediaPlayerBackend.ResolvePlatform()?.CreatePlayer();
		if (_player is { } player)
		{
			player.Event += OnPlayerEvent;
			player.Loop = true;
			_video.Source = player.Video;
		}
		ApplySource();
		ApplyText();
	}

	protected override void OnDetached()
	{
		_animating = false;
		_video.Source = null;
		_video.DrawMask = null;
		if (_player is { } player)
		{
			player.Event -= OnPlayerEvent;
			player.Pause();
			player.Dispose();
		}
		_player = null;
		_source = null;
		SetContent(null);
		base.OnDetached();
	}

	public override void OnPropertyChanged(string propertyName)
	{
		switch (propertyName)
		{
			case nameof(VideoText.Source):
				ApplySource();
				break;
			case nameof(VideoText.IsMuted):
				ApplyMuted();
				break;
			case nameof(VideoText.Text):
			case nameof(VideoText.FontFamily):
			case nameof(VideoText.FontSize):
			case nameof(VideoText.FontAttributes):
			case nameof(VideoText.OverlayColor):
			case nameof(VideoText.OverlayOpacity):
			case nameof(VideoText.Marquee):
			case nameof(VideoText.MarqueeDuration):
				ApplyText();
				break;
		}
	}

	// Like the other platforms: fill the width, 200 high when nothing constrains it.
	public override Size Measure(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 320, double.IsFinite(heightConstraint) ? heightConstraint : 200);

	// The fallback label is what net11.0 VideoText shows without a mask; the video view is the mask.
	public override void Arrange(Rect bounds)
	{
		IView content = _video;
		content.Measure(bounds.Width, bounds.Height);
		content.Arrange(bounds);
	}

	public override string? SemanticText => string.IsNullOrEmpty(Text.Text) ? null : Text.Text;

	void ApplySource()
	{
		var source = DrawnMediaPlayerBackend.ToSource(Text.Source);
		if (Equals(source, _source) || _player is not { } player)
			return;
		_source = source;
		player.Muted = _muted = Text.IsMuted;
		player.Open(source);
		if (source is not null)
			player.Play();
	}

	void ApplyMuted()
	{
		_muted = Text.IsMuted;
		if (_player is not { } player)
			return;
		player.Muted = _muted;
		player.Play();
	}

	// Audible autoplay needs a user gesture first. A frozen decorative loop is worse than a silent one.
	void OnPlayerEvent(object? sender, DrawnMediaEvent e)
	{
		if (e.Kind != DrawnMediaEventKind.Blocked || _player is not { } player || _muted)
			return;
		player.Muted = true;
		player.Play();
	}

	void ApplyText()
	{
		var view = Text;
		var overlay = view.OverlayColor is { Alpha: > 0 } color ? color.WithAlpha((float)(color.Alpha * Math.Clamp(view.OverlayOpacity, 0, 1))) : null;
		_video.Mask = overlay is null ? DrawnVideoMask.Inside : DrawnVideoMask.KnockOut;
		_video.MaskColor = overlay;
		_marqueeStart = null;
		_video.InvalidateMask();
		if (Marquee != MarqueeDirection.None && !_animating)
		{
			_animating = true;
			Host.RequestAnimationFrame(OnMarqueeFrame);
		}
	}

	MarqueeDirection Marquee => Text.MarqueeDuration > TimeSpan.Zero ? Text.Marquee : MarqueeDirection.None;

	void OnMarqueeFrame(TimeSpan now)
	{
		if (!IsAttached || Marquee == MarqueeDirection.None)
		{
			_animating = false;
			return;
		}
		_marqueeStart ??= now;
		_marqueeNow = now;
		_video.InvalidateMask();
		Host.RequestAnimationFrame(OnMarqueeFrame);
	}

	/// <summary>The text as the mask: centred lines at the platforms' pitch, auto-fitted unless a size is set, scrolling with the marquee.</summary>
	void DrawText(ICanvas canvas, RectF bounds)
	{
		var view = Text;
		var lines = VideoTextLayout.SplitLines(view.Text);
		if (lines.Count == 0 || bounds.Width <= 0 || bounds.Height <= 0)
			return;

		var bold = view.FontAttributes.HasFlag(FontAttributes.Bold);
		var italic = view.FontAttributes.HasFlag(FontAttributes.Italic);
		var font = new Microsoft.Maui.Graphics.Font(
			string.IsNullOrWhiteSpace(view.FontFamily) ? null : view.FontFamily,
			bold ? FontWeights.Bold : FontWeights.Normal,
			italic ? FontStyleType.Italic : FontStyleType.Normal);

		// Glyph extents at 100 units predict every other size (text scales linearly).
		var widestAt100 = lines.Max(line => canvas.GetStringSize(line, font, 100).Width);
		var heightAt100 = lines.Count * VideoTextLayout.LineHeight * 100;
		var marquee = Marquee;
		var fontSize = (float)VideoTextLayout.ResolveFontSize(view.FontSize, widestAt100, heightAt100, 100, bounds.Width, bounds.Height, marquee);
		if (fontSize <= 0)
			return;

		var pitch = (float)(VideoTextLayout.LineHeight * fontSize);
		var width = widestAt100 * fontSize / 100;
		var height = pitch * lines.Count;
		var (dx, dy) = (0d, 0d);
		if (marquee != MarqueeDirection.None && _marqueeStart is { } start)
		{
			var seconds = Math.Max(0.1, view.MarqueeDuration.TotalSeconds);
			var progress = ((_marqueeNow - start).TotalSeconds % seconds) / seconds;
			(dx, dy) = VideoTextLayout.MarqueeOffset(marquee, progress, bounds.Width, bounds.Height, width, height);
		}

		canvas.Font = font;
		canvas.FontSize = fontSize;
		canvas.FontColor = Colors.Black;
		var x = (float)((bounds.Width - width) / 2 + dx);
		var y = (float)((bounds.Height - height) / 2 + dy);
		for (var i = 0; i < lines.Count; i++)
			canvas.DrawString(lines[i], x, y + i * pitch, width, pitch, HorizontalAlignment.Center, VerticalAlignment.Center);
	}
}
