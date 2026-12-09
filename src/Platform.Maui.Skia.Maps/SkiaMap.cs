using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Maps;
using Microsoft.Maui.Maps.Handlers;
using Microsoft.Maui.Platform.Skia.Controls;
using Microsoft.Maui.Platform.Skia.Handlers;
using Microsoft.Maui.Platform.Skia.Text;
using SkiaSharp;
using IMap = Microsoft.Maui.Maps.IMap;

namespace Microsoft.Maui.Platform.Skia.Maps;

/// <summary>A raster tile source: a URL template with {z}, {x} and {y}, and the credit the provider requires.</summary>
public sealed record SkiaMapTileLayer(string UrlTemplate, string Attribution, int MaxZoom = 19)
{
	public static SkiaMapTileLayer OpenStreetMap { get; } = new("https://tile.openstreetmap.org/{z}/{x}/{y}.png", "© OpenStreetMap contributors");
	public static SkiaMapTileLayer EsriWorldImagery { get; } = new("https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}", "Tiles © Esri", 18);
	public static SkiaMapTileLayer EsriLabels { get; } = new("https://server.arcgisonline.com/ArcGIS/rest/services/Reference/World_Boundaries_and_Places/MapServer/tile/{z}/{y}/{x}", "Labels © Esri", 18);

	public string Url(int z, int x, int y) => UrlTemplate.Replace("{z}", z.ToString()).Replace("{x}", x.ToString()).Replace("{y}", y.ToString());
}

public sealed class SkiaMapOptions
{
	public SkiaMapTileLayer StreetTiles { get; set; } = SkiaMapTileLayer.OpenStreetMap;
	public SkiaMapTileLayer SatelliteTiles { get; set; } = SkiaMapTileLayer.EsriWorldImagery;
	public SkiaMapTileLayer HybridLabelTiles { get; set; } = SkiaMapTileLayer.EsriLabels;
}

public static class SkiaMapsAppHostBuilderExtensions
{
	/// <summary>.NET MAUI's Map on the Skia backend. Call after the host's UseMauiAppSkia..., instead of UseMauiMaps().</summary>
	public static MauiAppBuilder UseMauiMapsSkia(this MauiAppBuilder builder, Action<SkiaMapOptions>? configure = null)
	{
		configure?.Invoke(SkiaMapView.Options);
		builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<Microsoft.Maui.Controls.Maps.Map>(static _ => new SkiaMapHandler());
			handlers.AddHandler<Pin>(static _ => new SkiaMapPinHandler());
		});
		return builder;
	}
}

/// <summary>Web Mercator: world pixel coordinates at a zoom (256 × 2^zoom pixels around).</summary>
static class Mercator
{
	public static SKPoint ToWorld(double latitude, double longitude, double zoom)
	{
		var size = 256 * Math.Pow(2, zoom);
		var lat = Math.Clamp(latitude, -85.05112878, 85.05112878) * Math.PI / 180;
		var x = (longitude + 180) / 360 * size;
		var y = (1 - Math.Log(Math.Tan(lat) + 1 / Math.Cos(lat)) / Math.PI) / 2 * size;
		return new SKPoint((float)x, (float)y);
	}

	public static Location FromWorld(double x, double y, double zoom)
	{
		var size = 256 * Math.Pow(2, zoom);
		var longitude = x / size * 360 - 180;
		var n = Math.PI - 2 * Math.PI * y / size;
		var latitude = 180 / Math.PI * Math.Atan(Math.Sinh(n));
		return new Location(latitude, longitude);
	}
}

/// <summary>
/// The drawn map: raster tiles, shapes, pins (with info windows and clustering) and the provider's credit. Drag to
/// pan, wheel or double click to zoom, click and right click (long click) report the location.
/// </summary>
public class SkiaMapView : SkiaView
{
	public static SkiaMapOptions Options { get; } = new();

	static readonly HttpClient Http = CreateHttp();
	static readonly Dictionary<string, SKImage?> Tiles = new();
	static readonly HashSet<string> Loading = new();
	static readonly LinkedList<string> Recent = new();

	static HttpClient CreateHttp()
	{
		var http = new HttpClient();
		// A generic client name, as tile servers ask of apps.
		if (!OperatingSystem.IsBrowser())
			http.DefaultRequestHeaders.UserAgent.ParseAdd("Platform.Maui.Skia.Maps/1.0");
		return http;
	}

	double _latitude;
	double _longitude;
	double _zoom = 2;
	Point _pressAt;
	Point _centerAtPress;
	bool _dragging;
	(Location From, double FromZoom, Location To, double ToZoom, TimeSpan Start)? _flight;

	public SkiaMapView()
	{
		HandlesInput = true;
		ClipsToBounds = true;
		Cursor = SkiaCursor.Move;
	}

	public MapType MapType { get; set; } = MapType.Street;
	public bool IsScrollEnabled { get; set; } = true;
	public bool IsZoomEnabled { get; set; } = true;
	public bool IsClusteringEnabled { get; set; }

	public IReadOnlyList<IMapPin> Pins { get; set; } = [];
	public IReadOnlyList<IMapElement> Elements { get; set; } = [];

	/// <summary>Custom pin images, by pin.</summary>
	public Dictionary<IMapPin, SKImage> PinImages { get; } = new(ReferenceEqualityComparer.Instance);

	public IMapPin? InfoWindowPin { get; set; }

	public event EventHandler<MapSpan>? RegionChanged;
	public event EventHandler<Location>? MapClicked;
	public event EventHandler<Location>? MapLongClicked;
	public event EventHandler<IMapPin>? PinClicked;
	public event EventHandler<IMapPin>? InfoWindowClicked;
	public event EventHandler<IMapElement>? ElementClicked;
	public event EventHandler<(IReadOnlyList<IMapPin> Pins, Location Center)>? ClusterClicked;

	SkiaMapTileLayer BaseLayer => MapType == MapType.Street ? Options.StreetTiles : Options.SatelliteTiles;

	int MaxZoom => BaseLayer.MaxZoom;

	public MapSpan VisibleRegion
	{
		get
		{
			var center = Mercator.ToWorld(_latitude, _longitude, _zoom);
			var topLeft = Mercator.FromWorld(center.X - Width / 2, center.Y - Height / 2, _zoom);
			var bottomRight = Mercator.FromWorld(center.X + Width / 2, center.Y + Height / 2, _zoom);
			return new MapSpan(new Location(_latitude, _longitude), Math.Abs(topLeft.Latitude - bottomRight.Latitude), Math.Abs(bottomRight.Longitude - topLeft.Longitude));
		}
	}

	/// <summary>The zoom that fits <paramref name="span"/> in the view.</summary>
	double ZoomFor(MapSpan span)
	{
		var width = Math.Max(1, Width);
		var height = Math.Max(1, Height);
		var lngZoom = Math.Log2(360 / Math.Max(1e-6, span.LongitudeDegrees) * width / 256);
		var latFraction = Math.Max(1e-6, span.LatitudeDegrees) / 170;
		var latZoom = Math.Log2(1 / latFraction * height / 256);
		return Math.Clamp(Math.Min(lngZoom, latZoom), 1, MaxZoom);
	}

	public void MoveTo(MapSpan span, bool animated)
	{
		var target = ZoomFor(span);
		if (!animated || Root is null || Width <= 0)
		{
			SetView(span.Center.Latitude, span.Center.Longitude, target);
			return;
		}
		_flight = (new Location(_latitude, _longitude), _zoom, span.Center, target, TimeSpan.MinValue);
		RequestAnimationFrame(Fly);
	}

	void Fly(TimeSpan now)
	{
		if (_flight is not { } f)
			return;
		if (f.Start == TimeSpan.MinValue)
			_flight = f = f with { Start = now };
		var t = Math.Clamp((now - f.Start).TotalMilliseconds / 600, 0, 1);
		var e = t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;
		SetView(f.From.Latitude + (f.To.Latitude - f.From.Latitude) * e, f.From.Longitude + (f.To.Longitude - f.From.Longitude) * e, f.FromZoom + (f.ToZoom - f.FromZoom) * e);
		if (t < 1)
			RequestAnimationFrame(Fly);
		else
			_flight = null;
	}

	void SetView(double latitude, double longitude, double zoom)
	{
		_latitude = Math.Clamp(latitude, -85, 85);
		_longitude = ((longitude + 180) % 360 + 360) % 360 - 180;
		_zoom = Math.Clamp(zoom, 1, MaxZoom);
		Invalidate();
		if (Width > 0)
			RegionChanged?.Invoke(this, VisibleRegion);
	}

	protected override void OnSizeChanged()
	{
		base.OnSizeChanged();
		if (Width > 0)
			RegionChanged?.Invoke(this, VisibleRegion);
	}

	/// <summary>A location in this view's coordinates.</summary>
	SKPoint ToView(Location location)
	{
		var center = Mercator.ToWorld(_latitude, _longitude, _zoom);
		var point = Mercator.ToWorld(location.Latitude, location.Longitude, _zoom);
		return new SKPoint((float)(point.X - center.X + Width / 2), (float)(point.Y - center.Y + Height / 2));
	}

	Location FromView(Point p)
	{
		var center = Mercator.ToWorld(_latitude, _longitude, _zoom);
		return Mercator.FromWorld(center.X + p.X - Width / 2, center.Y + p.Y - Height / 2, _zoom);
	}

	// ── Tiles ───────────────────────────────────────────────────────────────

	SKImage? Tile(SkiaMapTileLayer layer, int z, int x, int y)
	{
		var url = layer.Url(z, x, y);
		if (Tiles.TryGetValue(url, out var image))
			return image;
		if (Loading.Add(url))
			_ = LoadTileAsync(url);
		return null;
	}

	async Task LoadTileAsync(string url)
	{
		try
		{
			var bytes = await Http.GetByteArrayAsync(url);
			Tiles[url] = SkiaImages.Decode(bytes);
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-skia] Map tile failed: {ex.Message}");
			Tiles[url] = null;
		}
		finally
		{
			Loading.Remove(url);
		}
		Recent.AddFirst(url);
		while (Recent.Count > 600)
		{
			Tiles.Remove(Recent.Last!.Value);
			Recent.RemoveLast();
		}
		Invalidate();
	}

	void DrawLayer(SKCanvas canvas, SkiaMapTileLayer layer)
	{
		var z = (int)Math.Clamp(Math.Round(_zoom), 1, layer.MaxZoom);
		var scale = (float)Math.Pow(2, _zoom - z);
		var tileSize = 256 * scale;
		var center = Mercator.ToWorld(_latitude, _longitude, z);
		var originX = (float)(Width / 2 - center.X * scale);
		var originY = (float)(Height / 2 - center.Y * scale);
		var count = 1 << z;
		var firstX = (int)Math.Floor(-originX / tileSize);
		var firstY = Math.Max(0, (int)Math.Floor(-originY / tileSize));
		var lastX = (int)Math.Floor((Width - originX) / tileSize);
		var lastY = Math.Min(count - 1, (int)Math.Floor((Height - originY) / tileSize));
		var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
		for (var ty = firstY; ty <= lastY; ty++)
		{
			for (var tx = firstX; tx <= lastX; tx++)
			{
				var wrapped = ((tx % count) + count) % count;
				var image = Tile(layer, z, wrapped, ty);
				if (image is not null)
				{
					var dest = SKRect.Create(originX + tx * tileSize, originY + ty * tileSize, tileSize + 0.5f, tileSize + 0.5f);
					canvas.DrawImage(image, dest, sampling, null);
				}
			}
		}
	}

	// ── Drawing ─────────────────────────────────────────────────────────────

	protected override void OnDraw(SKCanvas canvas)
	{
		// Tiles cover whole 256-unit squares around the view: keep them (and pins near the edge) inside it.
		var save = canvas.Save();
		canvas.ClipRect(Bounds.ToSKRect());
		using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(0xE5, 0xE3, 0xDF) };
		canvas.DrawRect(Bounds.ToSKRect(), paint);
		DrawLayer(canvas, BaseLayer);
		if (MapType == MapType.Hybrid)
			DrawLayer(canvas, Options.HybridLabelTiles);
		foreach (var element in Elements.Where(e => e.IsVisible).OrderBy(e => e.ZIndex))
			DrawElement(canvas, element);
		DrawPins(canvas);
		DrawInfoWindow(canvas);
		DrawAttribution(canvas);
		canvas.RestoreToCount(save);
	}

	void DrawElement(SKCanvas canvas, IMapElement element)
	{
		using var builder = new SKPathBuilder();
		switch (element)
		{
			case ICircleMapElement { Center: { } center } circle:
			{
				var c = ToView(center);
				var edge = ToView(new Location(center.Latitude + circle.Radius.Kilometers / 111.32, center.Longitude));
				builder.AddCircle(c.X, c.Y, Math.Abs(edge.Y - c.Y));
				break;
			}
			case IGeoPathMapElement geo when geo.Count > 0:
			{
				var first = true;
				foreach (var location in geo)
				{
					var p = ToView(location);
					if (first)
						builder.MoveTo(p);
					else
						builder.LineTo(p);
					first = false;
				}
				if (element is IFilledMapElement)
					builder.Close();
				break;
			}
			default:
				return;
		}
		using var path = builder.Detach();
		using var paint = new SKPaint { IsAntialias = true };
		if (element is IFilledMapElement filled && SkiaPaints.Apply(paint, filled.Fill, path.Bounds.ToRect()))
			canvas.DrawPath(path, paint);
		paint.Style = SKPaintStyle.Stroke;
		paint.StrokeWidth = (float)Math.Max(1, element.StrokeThickness);
		paint.StrokeJoin = SKStrokeJoin.Round;
		paint.StrokeCap = SKStrokeCap.Round;
		paint.Shader = null;
		if (SkiaPaints.Apply(paint, element.Stroke, path.Bounds.ToRect()))
			canvas.DrawPath(path, paint);
	}

	/// <summary>Pins, or clusters of pins close together on screen.</summary>
	IEnumerable<(IReadOnlyList<IMapPin> Pins, SKPoint At)> Markers()
	{
		var placed = Pins.Select(p => (Pin: p, At: ToView(p.Location))).ToList();
		if (!IsClusteringEnabled)
			return placed.Select(p => ((IReadOnlyList<IMapPin>)[p.Pin], p.At));
		const float cell = 64;
		return placed
			.GroupBy(p => (p.Pin.ClusteringIdentifier, (int)Math.Floor(p.At.X / cell), (int)Math.Floor(p.At.Y / cell)))
			.Select(g => ((IReadOnlyList<IMapPin>)g.Select(p => p.Pin).ToList(), new SKPoint(g.Average(p => p.At.X), g.Average(p => p.At.Y))));
	}

	void DrawPins(SKCanvas canvas)
	{
		using var paint = new SKPaint { IsAntialias = true };
		foreach (var (pins, at) in Markers())
		{
			if (pins.Count > 1)
			{
				paint.Color = new SKColor(0x67, 0x50, 0xA4);
				canvas.DrawCircle(at, 18, paint);
				paint.Color = SKColors.White;
				var text = new TextLayout(pins.Count.ToString(), new TextStyle { FontSize = 13, FontWeight = 700, Color = SKColors.White }, new TextLayoutOptions());
				text.Draw(canvas, at.X - (float)text.Size.Width / 2, at.Y - (float)text.Size.Height / 2, (float)text.Size.Width);
			}
			else if (PinImages.TryGetValue(pins[0], out var image))
			{
				var w = image.Width / 2f;
				var h = image.Height / 2f;
				canvas.DrawImage(image, SKRect.Create(at.X - w / 2, at.Y - h, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
			}
			else
			{
				// The classic teardrop marker, its point on the location.
				using var markerBuilder = new SKPathBuilder();
				markerBuilder.MoveTo(at);
				markerBuilder.CubicTo(at.X - 5, at.Y - 10, at.X - 12, at.Y - 16, at.X - 12, at.Y - 24);
				markerBuilder.ArcTo(new SKRect(at.X - 12, at.Y - 36, at.X + 12, at.Y - 12), 180, 180, false);
				markerBuilder.CubicTo(at.X + 12, at.Y - 16, at.X + 5, at.Y - 10, at.X, at.Y);
				markerBuilder.Close();
				using var marker = markerBuilder.Detach();
				paint.Color = new SKColor(0, 0, 0, 0x40);
				paint.ImageFilter = SKImageFilter.CreateBlur(2, 2);
				canvas.DrawOval(new SKRect(at.X - 6, at.Y - 2, at.X + 6, at.Y + 2), paint);
				paint.ImageFilter = null;
				paint.Color = new SKColor(0xD3, 0x2F, 0x2F);
				canvas.DrawPath(marker, paint);
				paint.Color = SKColors.White;
				canvas.DrawCircle(at.X, at.Y - 24, 4.5f, paint);
			}
		}
	}

	Rect? InfoWindowBounds(out TextLayout? title, out TextLayout? address)
	{
		title = null;
		address = null;
		if (InfoWindowPin is not { } pin)
			return null;
		title = new TextLayout(pin.Label ?? "", new TextStyle { FontSize = 14, FontWeight = 600, Color = new SKColor(0x1C, 0x1B, 0x1F) }, new TextLayoutOptions { MaxWidth = 240 });
		address = string.IsNullOrEmpty(pin.Address) ? null : new TextLayout(pin.Address, new TextStyle { FontSize = 12, Color = new SKColor(0x62, 0x5B, 0x71) }, new TextLayoutOptions { MaxWidth = 240 });
		var width = Math.Max(title.Size.Width, address?.Size.Width ?? 0) + 24;
		var height = title.Size.Height + (address?.Size.Height + 4 ?? 0) + 20;
		var at = ToView(pin.Location);
		return new Rect(at.X - width / 2, at.Y - 44 - height, width, height);
	}

	void DrawInfoWindow(SKCanvas canvas)
	{
		if (InfoWindowBounds(out var title, out var address) is not { } rect || title is null)
			return;
		using var paint = new SKPaint { IsAntialias = true, Color = SKColors.White, ImageFilter = SKImageFilter.CreateDropShadow(0, 2, 6, 6, new SKColor(0, 0, 0, 0x50)) };
		using var card = SkiaPaints.RoundRect(rect, 8);
		canvas.DrawRoundRect(card, paint);
		using var tailBuilder = new SKPathBuilder();
		tailBuilder.MoveTo((float)rect.Center.X - 8, (float)rect.Bottom - 1);
		tailBuilder.LineTo((float)rect.Center.X, (float)rect.Bottom + 8);
		tailBuilder.LineTo((float)rect.Center.X + 8, (float)rect.Bottom - 1);
		tailBuilder.Close();
		using var tail = tailBuilder.Detach();
		paint.ImageFilter = null;
		canvas.DrawPath(tail, paint);
		title.Draw(canvas, (float)rect.X + 12, (float)rect.Y + 10, (float)rect.Width - 24);
		address?.Draw(canvas, (float)rect.X + 12, (float)(rect.Y + 14 + title.Size.Height), (float)rect.Width - 24);
	}

	void DrawAttribution(SKCanvas canvas)
	{
		var credit = BaseLayer.Attribution + (MapType == MapType.Hybrid ? " · " + Options.HybridLabelTiles.Attribution : "");
		var text = new TextLayout(credit, new TextStyle { FontSize = 10, Color = new SKColor(0x33, 0x33, 0x33) }, new TextLayoutOptions());
		var rect = new Rect(Width - text.Size.Width - 10, Height - text.Size.Height - 4, text.Size.Width + 10, text.Size.Height + 4);
		using var paint = new SKPaint { Color = SKColors.White.WithAlpha(0xC0) };
		canvas.DrawRect(rect.ToSKRect(), paint);
		text.Draw(canvas, (float)rect.X + 5, (float)rect.Y + 2, (float)text.Size.Width);
	}

	// ── Input ───────────────────────────────────────────────────────────────

	protected override void OnPointerPressed(SkiaPointerEventArgs e)
	{
		e.Handled = true;
		_pressAt = e.Position;
		_centerAtPress = new Point(_latitude, _longitude);
		_dragging = false;
		_flight = null;
	}

	protected override void OnPointerMoved(SkiaPointerEventArgs e)
	{
		if (!IsPressed || !IsScrollEnabled)
			return;
		var dx = e.Position.X - _pressAt.X;
		var dy = e.Position.Y - _pressAt.Y;
		if (!_dragging && Math.Sqrt(dx * dx + dy * dy) < 4)
			return;
		_dragging = true;
		var start = Mercator.ToWorld(_centerAtPress.X, _centerAtPress.Y, _zoom);
		var center = Mercator.FromWorld(start.X - dx, start.Y - dy, _zoom);
		SetView(center.Latitude, center.Longitude, _zoom);
	}

	protected override void OnPointerReleased(SkiaPointerEventArgs e)
	{
		if (_dragging)
		{
			_dragging = false;
			return;
		}
		var location = FromView(e.Position);
		if (e.Buttons.HasFlag(SkiaPointerButtons.Secondary))
		{
			MapLongClicked?.Invoke(this, location);
			return;
		}
		if (e.ClickCount == 2 && IsZoomEnabled)
		{
			ZoomAround(e.Position, _zoom + 1);
			return;
		}
		if (InfoWindowBounds(out _, out _) is { } info && info.Contains(e.Position) && InfoWindowPin is { } infoPin)
		{
			InfoWindowClicked?.Invoke(this, infoPin);
			return;
		}
		var marker = Markers().Reverse().FirstOrDefault(m => Hits(m, e.Position));
		if (marker.Pins is { Count: > 1 } cluster)
		{
			ClusterClicked?.Invoke(this, (cluster, FromView(new Point(marker.At.X, marker.At.Y))));
			return;
		}
		if (marker.Pins is { Count: 1 } single)
		{
			PinClicked?.Invoke(this, single[0]);
			return;
		}
		var element = Elements.Where(el => el.IsVisible).OrderByDescending(el => el.ZIndex).FirstOrDefault(el => HitsElement(el, e.Position));
		if (element is not null)
		{
			ElementClicked?.Invoke(this, element);
			return;
		}
		InfoWindowPin = null;
		Invalidate();
		MapClicked?.Invoke(this, location);
	}

	static bool Hits((IReadOnlyList<IMapPin> Pins, SKPoint At) marker, Point p)
		=> marker.Pins.Count > 1
			? Math.Sqrt(Math.Pow(p.X - marker.At.X, 2) + Math.Pow(p.Y - marker.At.Y, 2)) <= 18
			: p.X >= marker.At.X - 12 && p.X <= marker.At.X + 12 && p.Y >= marker.At.Y - 36 && p.Y <= marker.At.Y;

	bool HitsElement(IMapElement element, Point p)
	{
		var point = new SKPoint((float)p.X, (float)p.Y);
		switch (element)
		{
			case ICircleMapElement { Center: { } center } circle:
			{
				var c = ToView(center);
				var edge = ToView(new Location(center.Latitude + circle.Radius.Kilometers / 111.32, center.Longitude));
				return SKPoint.Distance(c, point) <= Math.Abs(edge.Y - c.Y);
			}
			case IGeoPathMapElement geo when geo.Count > 1:
			{
				using var builder = new SKPathBuilder();
				builder.AddPoly(geo.Select(ToView).ToArray(), element is IFilledMapElement);
				using var path = builder.Detach();
				if (element is IFilledMapElement && path.Contains(point.X, point.Y))
					return true;
				var points = geo.Select(ToView).ToList();
				var tolerance = Math.Max(6, element.StrokeThickness);
				return points.Zip(points.Skip(1)).Any(seg => DistanceToSegment(point, seg.First, seg.Second) <= tolerance);
			}
			default:
				return false;
		}
	}

	static double DistanceToSegment(SKPoint p, SKPoint a, SKPoint b)
	{
		var ab = b - a;
		var length = ab.X * ab.X + ab.Y * ab.Y;
		var t = length == 0 ? 0 : Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / length, 0, 1);
		var closest = new SKPoint(a.X + ab.X * (float)t, a.Y + ab.Y * (float)t);
		return SKPoint.Distance(p, closest);
	}

	protected override void OnPointerWheel(SkiaPointerEventArgs e)
	{
		if (!IsZoomEnabled)
			return;
		e.Handled = true;
		ZoomAround(e.Position, _zoom - e.WheelDelta.Y / 300);
	}

	/// <summary>Zooms keeping the location under <paramref name="anchor"/> where it is.</summary>
	void ZoomAround(Point anchor, double zoom)
	{
		var under = FromView(anchor);
		zoom = Math.Clamp(zoom, 1, MaxZoom);
		var point = Mercator.ToWorld(under.Latitude, under.Longitude, zoom);
		var center = Mercator.FromWorld(point.X - anchor.X + Width / 2, point.Y - anchor.Y + Height / 2, zoom);
		SetView(center.Latitude, center.Longitude, zoom);
	}
}

/// <summary>.NET MAUI's Map (<see cref="IMap"/>) drawn by Skia: see <see cref="SkiaMapView"/>.</summary>
public class SkiaMapHandler : SkiaViewHandler<IMap, SkiaMapView>, IMapHandler
{
	public static IPropertyMapper<IMap, SkiaMapHandler> Mapper =
		new PropertyMapper<IMap, SkiaMapHandler>(SkiaViewHandler.ViewMapper)
		{
			[nameof(IMap.MapType)] = (h, v) => { h.PlatformView.MapType = v.MapType; h.PlatformView.Invalidate(); },
			[nameof(IMap.IsScrollEnabled)] = (h, v) => h.PlatformView.IsScrollEnabled = v.IsScrollEnabled,
			[nameof(IMap.IsZoomEnabled)] = (h, v) => h.PlatformView.IsZoomEnabled = v.IsZoomEnabled,
			[nameof(IMap.IsClusteringEnabled)] = (h, v) => { h.PlatformView.IsClusteringEnabled = v.IsClusteringEnabled; h.PlatformView.Invalidate(); },
			[nameof(IMap.Pins)] = (h, v) => h.SyncPins(),
			[nameof(IMap.Elements)] = (h, v) => { h.PlatformView.Elements = v.Elements.ToList(); h.PlatformView.Invalidate(); },
		};

	public static CommandMapper<IMap, SkiaMapHandler> CommandMapper = new(SkiaViewHandler.ViewCommandMapper)
	{
		[nameof(IMap.MoveToRegion)] = MapMoveToRegion,
		[nameof(IMap.ShowInfoWindow)] = (h, _, arg) => { if (arg is IMapPin pin) { h.PlatformView.InfoWindowPin = pin; h.PlatformView.Invalidate(); } },
		[nameof(IMap.HideInfoWindow)] = (h, _, arg) => { h.PlatformView.InfoWindowPin = null; h.PlatformView.Invalidate(); },
		[nameof(IMapHandler.UpdateMapElement)] = (h, v, _) => { h.PlatformView.Elements = v.Elements.ToList(); h.PlatformView.Invalidate(); },
	};

	public SkiaMapHandler() : base(Mapper, CommandMapper)
	{
	}

	IMap IMapHandler.VirtualView => VirtualView;
	object IMapHandler.PlatformView => PlatformView;
	MapSpan? _pending;
	bool _pendingAnimated;

	protected override SkiaMapView CreatePlatformView() => new();

	protected override void ConnectHandler(SkiaMapView platformView)
	{
		base.ConnectHandler(platformView);
		platformView.RegionChanged += OnRegionChanged;
		platformView.MapClicked += OnMapClicked;
		platformView.MapLongClicked += OnMapLongClicked;
		platformView.PinClicked += OnPinClicked;
		platformView.InfoWindowClicked += OnInfoWindowClicked;
		platformView.ElementClicked += OnElementClicked;
		platformView.ClusterClicked += OnClusterClicked;
		platformView.SizeChanged += OnSizeChanged;
	}

	protected override void DisconnectHandler(SkiaMapView platformView)
	{
		platformView.RegionChanged -= OnRegionChanged;
		platformView.MapClicked -= OnMapClicked;
		platformView.MapLongClicked -= OnMapLongClicked;
		platformView.PinClicked -= OnPinClicked;
		platformView.InfoWindowClicked -= OnInfoWindowClicked;
		platformView.ElementClicked -= OnElementClicked;
		platformView.ClusterClicked -= OnClusterClicked;
		platformView.SizeChanged -= OnSizeChanged;
		base.DisconnectHandler(platformView);
	}

	// A region requested before the map had a size waits until it has one (the zoom depends on it).
	void OnSizeChanged(object? sender, EventArgs e)
	{
		if (_pending is { } span && PlatformView.Width > 0)
		{
			_pending = null;
			PlatformView.MoveTo(span, _pendingAnimated);
		}
	}

	void OnRegionChanged(object? sender, MapSpan region)
	{
		if (CurrentView is { } map)
			map.VisibleRegion = region;
	}

	void OnMapClicked(object? sender, Location location) => CurrentView?.Clicked(location);

	void OnMapLongClicked(object? sender, Location location) => CurrentView?.LongClicked(location);

	// SendMarkerClick returns true to keep the info window closed.
	void OnPinClicked(object? sender, IMapPin pin)
	{
		var handled = pin.SendMarkerClick();
		PlatformView.InfoWindowPin = handled ? null : pin;
		PlatformView.Invalidate();
	}

	// SendInfoWindowClick returns true to close the window.
	void OnInfoWindowClicked(object? sender, IMapPin pin)
	{
		if (pin.SendInfoWindowClick())
		{
			PlatformView.InfoWindowPin = null;
			PlatformView.Invalidate();
		}
	}

	void OnElementClicked(object? sender, IMapElement element) => element.Clicked();

	// ClusterClicked returns true to skip zooming in.
	void OnClusterClicked(object? sender, (IReadOnlyList<IMapPin> Pins, Location Center) cluster)
	{
		if (CurrentView is { } map && !map.ClusterClicked(cluster.Pins.ToList(), cluster.Center))
		{
			var region = PlatformView.VisibleRegion;
			PlatformView.MoveTo(new MapSpan(cluster.Center, region.LatitudeDegrees / 4, region.LongitudeDegrees / 4), true);
		}
	}

	protected override Size MeasureNative(double widthConstraint, double heightConstraint)
		=> new(double.IsFinite(widthConstraint) ? widthConstraint : 300, double.IsFinite(heightConstraint) ? heightConstraint : 300);

	static void MapMoveToRegion(SkiaMapHandler handler, IMap map, object? arg)
	{
		var (span, animated) = arg switch
		{
			MoveToRegionRequest r => (r.Region, r.Animated),
			MapSpan s => (s, true),
			_ => (null, false),
		};
		if (span is null)
			return;
		if (handler.PlatformView.Width <= 0)
		{
			handler._pending = span;
			handler._pendingAnimated = animated;
			return;
		}
		handler.PlatformView.MoveTo(span, animated);
	}

	public void UpdateMapElement(IMapElement element)
	{
		PlatformView.Elements = VirtualView.Elements.ToList();
		PlatformView.Invalidate();
	}

	public void SyncPins()
	{
		if (CurrentView is not { } map)
			return;
		PlatformView.Pins = map.Pins.ToList();
		foreach (var pin in map.Pins.Where(p => p.ImageSource is not null && !PlatformView.PinImages.ContainsKey(p)))
			_ = LoadPinImageAsync(pin);
		PlatformView.Invalidate();
	}

	public void UpdatePin(IMapPin pin) => SyncPins();

	async Task LoadPinImageAsync(IMapPin pin)
	{
		var (image, _) = await SkiaImages.LoadAsync(pin.ImageSource);
		if (image is not null)
		{
			PlatformView.PinImages[pin] = image;
			PlatformView.Invalidate();
		}
	}
}

/// <summary>A Pin: the map handler draws it; property changes ask the map to redraw.</summary>
public class SkiaMapPinHandler : MapPinHandler
{
	public static new IPropertyMapper<IMapPin, SkiaMapPinHandler> Mapper =
		new PropertyMapper<IMapPin, SkiaMapPinHandler>(Microsoft.Maui.Handlers.ElementHandler.ElementMapper)
		{
			[nameof(IMapPin.Location)] = MapPin,
			[nameof(IMapPin.Label)] = MapPin,
			[nameof(IMapPin.Address)] = MapPin,
			[nameof(IMapPin.ImageSource)] = MapPin,
			[nameof(IMapPin.ClusteringIdentifier)] = MapPin,
		};

	public SkiaMapPinHandler() : base(Mapper)
	{
	}

	protected override object CreatePlatformElement() => new();

	public static void MapPin(SkiaMapPinHandler handler, IMapPin pin) => (pin.Parent?.Handler as SkiaMapHandler)?.UpdatePin(pin);
}
