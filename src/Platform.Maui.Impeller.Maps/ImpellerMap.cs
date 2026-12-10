using System.Diagnostics;
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Maps;
using Microsoft.Maui.Maps.Handlers;
using Microsoft.Maui.Platform.Impeller.Controls;
using Microsoft.Maui.Platform.Impeller.Handlers;
using Microsoft.Maui.Platform.Impeller.Text;
using IMap = Microsoft.Maui.Maps.IMap;

namespace Microsoft.Maui.Platform.Impeller.Maps;

/// <summary>A raster tile source: a URL template with {z}, {x} and {y}, and the credit the provider requires.</summary>
public sealed record ImpellerMapTileLayer(string UrlTemplate, string Attribution, int MaxZoom = 19)
{
	public static ImpellerMapTileLayer OpenStreetMap { get; } = new("https://tile.openstreetmap.org/{z}/{x}/{y}.png", "© OpenStreetMap contributors");
	public static ImpellerMapTileLayer EsriWorldImagery { get; } = new("https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}", "Tiles © Esri", 18);
	public static ImpellerMapTileLayer EsriLabels { get; } = new("https://server.arcgisonline.com/ArcGIS/rest/services/Reference/World_Boundaries_and_Places/MapServer/tile/{z}/{y}/{x}", "Labels © Esri", 18);

	public string Url(int z, int x, int y) => UrlTemplate.Replace("{z}", z.ToString()).Replace("{x}", x.ToString()).Replace("{y}", y.ToString());
}

public sealed class ImpellerMapOptions
{
	public ImpellerMapTileLayer StreetTiles { get; set; } = ImpellerMapTileLayer.OpenStreetMap;
	public ImpellerMapTileLayer SatelliteTiles { get; set; } = ImpellerMapTileLayer.EsriWorldImagery;
	public ImpellerMapTileLayer HybridLabelTiles { get; set; } = ImpellerMapTileLayer.EsriLabels;

	/// <summary>How many decoded tiles are kept (each is a 256 × 256 texture plus its pixels).</summary>
	public int TileCacheSize { get; set; } = 400;
}

public static class ImpellerMapsAppHostBuilderExtensions
{
	/// <summary>.NET MAUI's Map on the Impeller backend. Call after the host's UseMauiAppImpeller..., instead of UseMauiMaps().</summary>
	public static MauiAppBuilder UseMauiMapsImpeller(this MauiAppBuilder builder, Action<ImpellerMapOptions>? configure = null)
	{
		configure?.Invoke(ImpellerMapView.Options);
		builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<Microsoft.Maui.Controls.Maps.Map>(static _ => new ImpellerMapHandler());
			handlers.AddHandler<Pin>(static _ => new ImpellerMapPinHandler());
		});
		return builder;
	}
}

/// <summary>Web Mercator: world pixel coordinates at a zoom (256 × 2^zoom pixels around).</summary>
static class Mercator
{
	public static RenderPoint ToWorld(double latitude, double longitude, double zoom)
	{
		var size = 256 * Math.Pow(2, zoom);
		var lat = Math.Clamp(latitude, -85.05112878, 85.05112878) * Math.PI / 180;
		var x = (longitude + 180) / 360 * size;
		var y = (1 - Math.Log(Math.Tan(lat) + 1 / Math.Cos(lat)) / Math.PI) / 2 * size;
		return new RenderPoint((float)x, (float)y);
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
/// pan, pinch, wheel or double click / double tap to zoom; click and right click or long press report the location.
/// </summary>
/// <remarks>
/// Tiles are fetched and decoded with the host's codec (<see cref="ImpellerImaging"/>), uploaded as textures on first
/// draw and cached across maps. Each tile that arrives invalidates the maps showing it, so the retained surface repaints
/// only their rects.
/// </remarks>
public class ImpellerMapView : ImpellerView
{
	public static ImpellerMapOptions Options { get; } = new();

	static readonly HttpClient Http = CreateHttp();
	static readonly Dictionary<string, RenderImage?> Tiles = new();
	static readonly HashSet<string> Loading = new();
	static readonly LinkedList<string> Recent = new();
	// Maps on screen: a tile one of them asked for repaints every map (another may be showing the same area).
	static readonly List<ImpellerMapView> Attached = new();

	const int ZoomInAction = 1;
	const int ZoomOutAction = 2;
	static readonly TimeSpan LongPress = TimeSpan.FromMilliseconds(500);

	static HttpClient CreateHttp()
	{
		var http = new HttpClient();
		// A generic client name, as tile servers ask of apps.
		if (!OperatingSystem.IsBrowser())
			http.DefaultRequestHeaders.UserAgent.ParseAdd("Platform.Maui.Impeller.Maps/1.0");
		return http;
	}

	double _latitude;
	double _longitude;
	double _zoom = 2;
	Point _pressAt;
	Point _centerAtPress;
	bool _dragging;
	bool _longPressed;
	long _pressTimestamp;
	(Location From, double FromZoom, Location To, double ToZoom, TimeSpan Start)? _flight;
	// Touch points down on the map, for pinch zoom.
	readonly Dictionary<long, Point> _touches = new();
	(double Distance, double Zoom, Location Anchor)? _pinch;

	public ImpellerMapView()
	{
		HandlesInput = true;
		ClipsToBounds = true;
		KeepsDrag = true;
		Cursor = ImpellerCursor.Move;
		Semantics.Role = ImpellerSemanticRole.Group;
	}

	public MapType MapType { get; set; } = MapType.Street;

	public bool IsScrollEnabled
	{
		get => _isScrollEnabled;
		set
		{
			_isScrollEnabled = value;
			// A map that doesn't pan lets a scroll view around it take the drag.
			KeepsDrag = value || IsZoomEnabled;
		}
	}
	bool _isScrollEnabled = true;

	public bool IsZoomEnabled
	{
		get => _isZoomEnabled;
		set
		{
			_isZoomEnabled = value;
			KeepsDrag = value || IsScrollEnabled;
		}
	}
	bool _isZoomEnabled = true;

	public bool IsClusteringEnabled { get; set; }

	public IReadOnlyList<IMapPin> Pins { get; set; } = [];
	public IReadOnlyList<IMapElement> Elements { get; set; } = [];

	/// <summary>Custom pin images, by pin.</summary>
	public Dictionary<IMapPin, RenderImage> PinImages { get; } = new(ReferenceEqualityComparer.Instance);

	public IMapPin? InfoWindowPin { get; set; }

	public event EventHandler<MapSpan>? RegionChanged;
	public event EventHandler<Location>? MapClicked;
	public event EventHandler<Location>? MapLongClicked;
	public event EventHandler<IMapPin>? PinClicked;
	public event EventHandler<IMapPin>? InfoWindowClicked;
	public event EventHandler<IMapElement>? ElementClicked;
	public event EventHandler<(IReadOnlyList<IMapPin> Pins, Location Center)>? ClusterClicked;

	ImpellerMapTileLayer BaseLayer => MapType == MapType.Street ? Options.StreetTiles : Options.SatelliteTiles;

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

	protected override void OnAttached()
	{
		base.OnAttached();
		Attached.Add(this);
	}

	protected override void OnDetached()
	{
		Attached.Remove(this);
		_flight = null;
		_pinch = null;
		_touches.Clear();
		base.OnDetached();
	}

	/// <summary>A location in this view's coordinates.</summary>
	RenderPoint ToView(Location location)
	{
		var center = Mercator.ToWorld(_latitude, _longitude, _zoom);
		var point = Mercator.ToWorld(location.Latitude, location.Longitude, _zoom);
		return new RenderPoint((float)(point.X - center.X + Width / 2), (float)(point.Y - center.Y + Height / 2));
	}

	Location FromView(Point p)
	{
		var center = Mercator.ToWorld(_latitude, _longitude, _zoom);
		return Mercator.FromWorld(center.X + p.X - Width / 2, center.Y + p.Y - Height / 2, _zoom);
	}

	// ── Tiles ───────────────────────────────────────────────────────────────

	static RenderImage? Tile(ImpellerMapTileLayer layer, int z, int x, int y)
	{
		var url = layer.Url(z, x, y);
		if (Tiles.TryGetValue(url, out var image))
			return image;
		if (Loading.Add(url))
			_ = LoadTileAsync(url);
		return null;
	}

	static async Task LoadTileAsync(string url)
	{
		RenderImage? image = null;
		try
		{
			var bytes = await Http.GetByteArrayAsync(url);
			// The host's codec, or the browser's asynchronous decoder on the web.
			var bitmap = await ImpellerImaging.DecodeAsync(bytes);
			image = bitmap is null ? null : RenderImage.FromBitmap(bitmap);
			if (image is null)
				Console.Error.WriteLine($"[maui-impeller] Map tile could not be decoded: {url}");
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"[maui-impeller] Map tile failed: {ex.Message}");
		}
		finally
		{
			Loading.Remove(url);
		}
		Tiles[url] = image;
		Recent.AddFirst(url);
		while (Recent.Count > Math.Max(64, Options.TileCacheSize))
		{
			// A display list already recorded keeps its own reference to the texture.
			if (Tiles.Remove(Recent.Last!.Value, out var evicted))
				evicted?.Dispose();
			Recent.RemoveLast();
		}
		// Only the maps' own rects are damaged: the retained surface repaints nothing else.
		foreach (var map in Attached.ToList())
			map.Invalidate();
	}

	void DrawLayer(ImpellerCanvas canvas, ImpellerMapTileLayer layer)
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
		var sampling = new RenderSamplingOptions(RenderFilterMode.Linear, RenderMipmapMode.None);
		for (var ty = firstY; ty <= lastY; ty++)
		{
			for (var tx = firstX; tx <= lastX; tx++)
			{
				var wrapped = ((tx % count) + count) % count;
				var image = Tile(layer, z, wrapped, ty);
				if (image is not null)
				{
					var dest = RenderRect.Create(originX + tx * tileSize, originY + ty * tileSize, tileSize + 0.5f, tileSize + 0.5f);
					canvas.DrawImage(image, dest, sampling);
				}
			}
		}
	}

	// ── Drawing ─────────────────────────────────────────────────────────────

	protected override void OnDraw(ImpellerCanvas canvas)
	{
		// Tiles cover whole 256-unit squares around the view: keep them (and pins near the edge) inside it.
		var save = canvas.Save();
		var bounds = Bounds.ToRenderRect();
		canvas.ClipRect(bounds);
		canvas.DrawRect(bounds, new RenderPaint { IsAntialias = true, Color = new RenderColor(0xE5, 0xE3, 0xDF) });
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

	void DrawElement(ImpellerCanvas canvas, IMapElement element)
	{
		var path = new RenderPath();
		switch (element)
		{
			case ICircleMapElement { Center: { } center } circle:
			{
				var c = ToView(center);
				var edge = ToView(new Location(center.Latitude + circle.Radius.Kilometers / 111.32, center.Longitude));
				path.AddCircle(c.X, c.Y, Math.Abs(edge.Y - c.Y));
				break;
			}
			case IGeoPathMapElement geo when geo.Count > 0:
			{
				var first = true;
				foreach (var location in geo)
				{
					var p = ToView(location);
					if (first)
						path.MoveTo(p);
					else
						path.LineTo(p);
					first = false;
				}
				if (element is IFilledMapElement)
					path.Close();
				break;
			}
			default:
				return;
		}
		var paint = new RenderPaint { IsAntialias = true };
		if (element is IFilledMapElement filled && ImpellerPaints.Apply(paint, filled.Fill, path.Bounds.ToRect()))
			canvas.DrawPath(path, paint);
		paint.Style = RenderPaintStyle.Stroke;
		paint.StrokeWidth = (float)Math.Max(1, element.StrokeThickness);
		paint.StrokeJoin = RenderStrokeJoin.Round;
		paint.StrokeCap = RenderStrokeCap.Round;
		paint.Shader = null;
		if (ImpellerPaints.Apply(paint, element.Stroke, path.Bounds.ToRect()))
			canvas.DrawPath(path, paint);
	}

	/// <summary>Pins, or clusters of pins close together on screen.</summary>
	IEnumerable<(IReadOnlyList<IMapPin> Pins, RenderPoint At)> Markers()
	{
		var placed = Pins.Select(p => (Pin: p, At: ToView(p.Location))).ToList();
		if (!IsClusteringEnabled)
			return placed.Select(p => ((IReadOnlyList<IMapPin>)[p.Pin], p.At));
		const float cell = 64;
		return placed
			.GroupBy(p => (p.Pin.ClusteringIdentifier, (int)Math.Floor(p.At.X / cell), (int)Math.Floor(p.At.Y / cell)))
			.Select(g => ((IReadOnlyList<IMapPin>)g.Select(p => p.Pin).ToList(), new RenderPoint(g.Average(p => p.At.X), g.Average(p => p.At.Y))));
	}

	void DrawPins(ImpellerCanvas canvas)
	{
		var paint = new RenderPaint { IsAntialias = true };
		var shadow = new RenderPaint { IsAntialias = true, Color = new RenderColor(0, 0, 0, 0x40), ImageFilter = RenderImageFilter.CreateBlur(2, 2) };
		var view = Bounds.Inflate(40, 60);
		foreach (var (pins, at) in Markers().Where(m => view.Contains(m.At.X, m.At.Y)))
		{
			if (pins.Count > 1)
			{
				paint.Color = new RenderColor(0x67, 0x50, 0xA4);
				canvas.DrawCircle(at, 18, paint);
				var text = new TextLayout(pins.Count.ToString(), new TextStyle { FontSize = 13, FontWeight = 700, Color = RenderColors.White }, new TextLayoutOptions());
				text.Draw(canvas, at.X - (float)text.Size.Width / 2, at.Y - (float)text.Size.Height / 2, (float)text.Size.Width);
			}
			else if (PinImages.TryGetValue(pins[0], out var image))
			{
				var w = image.Width / 2f;
				var h = image.Height / 2f;
				canvas.DrawImage(image, RenderRect.Create(at.X - w / 2, at.Y - h, w, h), new RenderSamplingOptions(RenderFilterMode.Linear, RenderMipmapMode.Linear));
			}
			else
			{
				// The classic teardrop marker, its point on the location.
				var marker = new RenderPath();
				marker.MoveTo(at);
				marker.CubicTo(at.X - 5, at.Y - 10, at.X - 12, at.Y - 16, at.X - 12, at.Y - 24);
				marker.ArcTo(new RenderRect(at.X - 12, at.Y - 36, at.X + 12, at.Y - 12), 180, 180, false);
				marker.CubicTo(at.X + 12, at.Y - 16, at.X + 5, at.Y - 10, at.X, at.Y);
				marker.Close();
				canvas.DrawOval(new RenderRect(at.X - 6, at.Y - 2, at.X + 6, at.Y + 2), shadow);
				paint.Color = new RenderColor(0xD3, 0x2F, 0x2F);
				canvas.DrawPath(marker, paint);
				paint.Color = RenderColors.White;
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
		title = new TextLayout(pin.Label ?? "", new TextStyle { FontSize = 14, FontWeight = 600, Color = new RenderColor(0x1C, 0x1B, 0x1F) }, new TextLayoutOptions { MaxWidth = 240 });
		address = string.IsNullOrEmpty(pin.Address) ? null : new TextLayout(pin.Address, new TextStyle { FontSize = 12, Color = new RenderColor(0x62, 0x5B, 0x71) }, new TextLayoutOptions { MaxWidth = 240 });
		var width = Math.Max(title.Size.Width, address?.Size.Width ?? 0) + 24;
		var height = title.Size.Height + (address?.Size.Height + 4 ?? 0) + 20;
		var at = ToView(pin.Location);
		return new Rect(at.X - width / 2, at.Y - 44 - height, width, height);
	}

	void DrawInfoWindow(ImpellerCanvas canvas)
	{
		if (InfoWindowBounds(out var title, out var address) is not { } rect || title is null)
			return;
		var paint = new RenderPaint { IsAntialias = true, Color = RenderColors.White, ImageFilter = RenderImageFilter.CreateDropShadow(0, 2, 6, 6, new RenderColor(0, 0, 0, 0x50)) };
		canvas.DrawRoundRect(rect.ToRenderRect(), 8, 8, paint);
		var tail = new RenderPath();
		tail.MoveTo((float)rect.Center.X - 8, (float)rect.Bottom - 1);
		tail.LineTo((float)rect.Center.X, (float)rect.Bottom + 8);
		tail.LineTo((float)rect.Center.X + 8, (float)rect.Bottom - 1);
		tail.Close();
		paint.ImageFilter = null;
		canvas.DrawPath(tail, paint);
		title.Draw(canvas, (float)rect.X + 12, (float)rect.Y + 10, (float)rect.Width - 24);
		address?.Draw(canvas, (float)rect.X + 12, (float)(rect.Y + 14 + title.Size.Height), (float)rect.Width - 24);
	}

	string Credit => BaseLayer.Attribution + (MapType == MapType.Hybrid ? " · " + Options.HybridLabelTiles.Attribution : "");

	void DrawAttribution(ImpellerCanvas canvas)
	{
		var text = new TextLayout(Credit, new TextStyle { FontSize = 10, Color = new RenderColor(0x33, 0x33, 0x33) }, new TextLayoutOptions());
		var rect = new Rect(Width - text.Size.Width - 10, Height - text.Size.Height - 4, text.Size.Width + 10, text.Size.Height + 4);
		canvas.DrawRect(rect.ToRenderRect(), new RenderPaint { Color = RenderColors.White.WithAlpha(0xC0) });
		text.Draw(canvas, (float)rect.X + 5, (float)rect.Y + 2, (float)text.Size.Width);
	}

	// ── Accessibility ───────────────────────────────────────────────────────
	// The map reads as a group named after what it shows; each pin (or cluster) on screen and the open info window are
	// buttons of their own, activated by a tap at their center, and the map offers zoom in / out as custom actions.

	protected override string? SemanticText
	{
		get
		{
			var region = VisibleRegion;
			return $"Map, {region.Center.Latitude:0.###}, {region.Center.Longitude:0.###}, {Credit}";
		}
	}

	protected override void AddVirtualSemantics(List<ImpellerVirtualSemantic> items)
	{
		var origin = ToRoot(Point.Zero);
		Rect InRoot(Rect r) => new(origin.X + r.X, origin.Y + r.Y, r.Width, r.Height);
		items.AddRange(Markers()
			.Select(m => (m.Pins, Rect: MarkerRect(m)))
			.Where(m => Bounds.IntersectsWith(m.Rect))
			.Select(m => new ImpellerVirtualSemantic(ImpellerSemanticRole.Button, MarkerLabel(m.Pins), InRoot(m.Rect), null)
			{
				Hint = m.Pins.Count > 1 ? "Zooms in on the pins" : "Shows the pin's details",
			}));
		if (InfoWindowBounds(out _, out _) is { } info && InfoWindowPin is { } pin)
		{
			var label = string.IsNullOrEmpty(pin.Address) ? pin.Label ?? "" : $"{pin.Label}, {pin.Address}";
			items.Add(new ImpellerVirtualSemantic(ImpellerSemanticRole.Button, label, InRoot(info), null) { Hint = "Info window" });
		}
	}

	static string MarkerLabel(IReadOnlyList<IMapPin> pins)
	{
		if (pins.Count > 1)
			return $"Cluster of {pins.Count} pins";
		var pin = pins[0];
		var label = string.IsNullOrEmpty(pin.Label) ? "Pin" : pin.Label;
		return string.IsNullOrEmpty(pin.Address) ? label : $"{label}, {pin.Address}";
	}

	Rect MarkerRect((IReadOnlyList<IMapPin> Pins, RenderPoint At) marker)
	{
		if (marker.Pins.Count > 1)
			return new Rect(marker.At.X - 18, marker.At.Y - 18, 36, 36);
		if (PinImages.TryGetValue(marker.Pins[0], out var image))
			return new Rect(marker.At.X - image.Width / 4.0, marker.At.Y - image.Height / 2.0, image.Width / 2.0, image.Height / 2.0);
		return new Rect(marker.At.X - 12, marker.At.Y - 36, 24, 36);
	}

	protected override void AddSemanticCustomActions(List<ImpellerSemanticCustomAction> actions)
	{
		if (!IsZoomEnabled)
			return;
		actions.Add(new ImpellerSemanticCustomAction(ZoomInAction, "Zoom in"));
		actions.Add(new ImpellerSemanticCustomAction(ZoomOutAction, "Zoom out"));
	}

	protected override bool OnSemanticCustomAction(int id)
	{
		if (!IsZoomEnabled || id is not (ZoomInAction or ZoomOutAction))
			return false;
		var center = new Point(Width / 2, Height / 2);
		ZoomAround(center, _zoom + (id == ZoomInAction ? 1 : -1));
		return true;
	}

	// ── Input ───────────────────────────────────────────────────────────────

	protected override void OnPointerPressed(ImpellerPointerEventArgs e)
	{
		e.Handled = true;
		_flight = null;
		if (e.Device != ImpellerPointerDevice.Mouse)
			_touches[e.PointerId] = e.Position;
		if (_touches.Count >= 2)
		{
			BeginPinch();
			return;
		}
		_pressAt = e.Position;
		_centerAtPress = new Point(_latitude, _longitude);
		_dragging = false;
		_longPressed = false;
		_pressTimestamp = Stopwatch.GetTimestamp();
		if (e.Device != ImpellerPointerDevice.Mouse)
			RequestAnimationFrame(_ => CheckLongPress(e.PointerId));
	}

	// A touch held still reports a long click (as the native maps do), checked on each frame until it lifts or moves.
	void CheckLongPress(long pointerId)
	{
		if (_dragging || _pinch is not null || _longPressed || !_touches.ContainsKey(pointerId) || _touches.Count != 1)
			return;
		if (Stopwatch.GetElapsedTime(_pressTimestamp) < LongPress)
		{
			RequestAnimationFrame(_ => CheckLongPress(pointerId));
			return;
		}
		_longPressed = true;
		MapLongClicked?.Invoke(this, FromView(_pressAt));
	}

	void BeginPinch()
	{
		var points = _touches.Values.Take(2).ToArray();
		var distance = Math.Max(1, Distance(points[0], points[1]));
		_pinch = (distance, _zoom, FromView(Midpoint(points[0], points[1])));
		_dragging = true;
	}

	protected override void OnPointerMoved(ImpellerPointerEventArgs e)
	{
		if (e.Device != ImpellerPointerDevice.Mouse && _touches.ContainsKey(e.PointerId))
			_touches[e.PointerId] = e.Position;
		if (_pinch is { } pinch && _touches.Count >= 2)
		{
			var points = _touches.Values.Take(2).ToArray();
			var zoom = IsZoomEnabled ? pinch.Zoom + Math.Log2(Distance(points[0], points[1]) / pinch.Distance) : _zoom;
			// The place under the fingers' midpoint stays under it (two fingers pan as they zoom).
			var anchor = IsScrollEnabled ? Midpoint(points[0], points[1]) : new Point(Width / 2, Height / 2);
			var location = IsScrollEnabled ? pinch.Anchor : FromView(anchor);
			Place(location, anchor, zoom);
			return;
		}
		var held = e.Device == ImpellerPointerDevice.Mouse ? IsPressed : _touches.ContainsKey(e.PointerId);
		if (!held || !IsScrollEnabled)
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

	protected override void OnPointerCanceled(ImpellerPointerEventArgs e)
	{
		_touches.Remove(e.PointerId);
		_pinch = null;
		_dragging = false;
	}

	protected override void OnPointerReleased(ImpellerPointerEventArgs e)
	{
		var wasPinching = _pinch is not null;
		_touches.Remove(e.PointerId);
		if (wasPinching)
		{
			_pinch = null;
			// The finger still down carries on panning from here.
			var remaining = _touches.Values.FirstOrDefault();
			_pressAt = remaining;
			_centerAtPress = new Point(_latitude, _longitude);
			_dragging = true;
			return;
		}
		if (_dragging || _longPressed)
		{
			_dragging = _touches.Count > 0 && _dragging;
			_longPressed = false;
			return;
		}
		var location = FromView(e.Position);
		if (e.Buttons.HasFlag(ImpellerPointerButtons.Secondary))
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
		var marker = Markers().Reverse().FirstOrDefault(m => MarkerRect(m).Contains(e.Position) && Hits(m, e.Position));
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

	static bool Hits((IReadOnlyList<IMapPin> Pins, RenderPoint At) marker, Point p)
		=> marker.Pins.Count == 1 || Math.Sqrt(Math.Pow(p.X - marker.At.X, 2) + Math.Pow(p.Y - marker.At.Y, 2)) <= 18;

	bool HitsElement(IMapElement element, Point p)
	{
		var point = new RenderPoint((float)p.X, (float)p.Y);
		switch (element)
		{
			case ICircleMapElement { Center: { } center } circle:
			{
				var c = ToView(center);
				var edge = ToView(new Location(center.Latitude + circle.Radius.Kilometers / 111.32, center.Longitude));
				return RenderPoint.Distance(c, point) <= Math.Abs(edge.Y - c.Y);
			}
			case IGeoPathMapElement geo when geo.Count > 1:
			{
				var points = geo.Select(ToView).ToArray();
				if (element is IFilledMapElement && Contains(points, point))
					return true;
				var tolerance = Math.Max(6, element.StrokeThickness);
				return points.Zip(points.Skip(1)).Any(seg => DistanceToSegment(point, seg.First, seg.Second) <= tolerance);
			}
			default:
				return false;
		}
	}

	static bool Contains(RenderPoint[] polygon, RenderPoint p)
	{
		var path = new RenderPath();
		path.AddPoly(polygon, true);
		return path.Contains(p.X, p.Y);
	}

	static double DistanceToSegment(RenderPoint p, RenderPoint a, RenderPoint b)
	{
		var ab = b - a;
		var length = ab.X * ab.X + ab.Y * ab.Y;
		var t = length == 0 ? 0 : Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / length, 0, 1);
		var closest = new RenderPoint(a.X + ab.X * (float)t, a.Y + ab.Y * (float)t);
		return RenderPoint.Distance(p, closest);
	}

	static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

	static Point Midpoint(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

	protected override void OnPointerWheel(ImpellerPointerEventArgs e)
	{
		if (!IsZoomEnabled)
			return;
		e.Handled = true;
		ZoomAround(e.Position, _zoom - e.WheelDelta.Y / 300);
	}

	/// <summary>Zooms keeping the location under <paramref name="anchor"/> where it is.</summary>
	void ZoomAround(Point anchor, double zoom) => Place(FromView(anchor), anchor, zoom);

	/// <summary>Sets the zoom and puts <paramref name="location"/> at <paramref name="anchor"/> (view coordinates).</summary>
	void Place(Location location, Point anchor, double zoom)
	{
		zoom = Math.Clamp(zoom, 1, MaxZoom);
		var point = Mercator.ToWorld(location.Latitude, location.Longitude, zoom);
		var center = Mercator.FromWorld(point.X - anchor.X + Width / 2, point.Y - anchor.Y + Height / 2, zoom);
		SetView(center.Latitude, center.Longitude, zoom);
	}
}

/// <summary>.NET MAUI's Map (<see cref="IMap"/>) drawn by Impeller: see <see cref="ImpellerMapView"/>.</summary>
public class ImpellerMapHandler : ImpellerViewHandler<IMap, ImpellerMapView>, IMapHandler
{
	public static IPropertyMapper<IMap, ImpellerMapHandler> Mapper =
		new PropertyMapper<IMap, ImpellerMapHandler>(ImpellerViewHandler.ViewMapper)
		{
			[nameof(IMap.MapType)] = (h, v) => { h.PlatformView.MapType = v.MapType; h.PlatformView.Invalidate(); },
			[nameof(IMap.IsScrollEnabled)] = (h, v) => h.PlatformView.IsScrollEnabled = v.IsScrollEnabled,
			[nameof(IMap.IsZoomEnabled)] = (h, v) => h.PlatformView.IsZoomEnabled = v.IsZoomEnabled,
			[nameof(IMap.IsClusteringEnabled)] = (h, v) => { h.PlatformView.IsClusteringEnabled = v.IsClusteringEnabled; h.PlatformView.Invalidate(); },
			[nameof(IMap.Pins)] = (h, v) => h.SyncPins(),
			[nameof(IMap.Elements)] = (h, v) => { h.PlatformView.Elements = v.Elements.ToList(); h.PlatformView.Invalidate(); },
		};

	public static CommandMapper<IMap, ImpellerMapHandler> CommandMapper = new(ImpellerViewHandler.ViewCommandMapper)
	{
		[nameof(IMap.MoveToRegion)] = MapMoveToRegion,
		[nameof(IMap.ShowInfoWindow)] = MapShowInfoWindow,
		[nameof(IMap.HideInfoWindow)] = (h, _, _) => { h.PlatformView.InfoWindowPin = null; h.PlatformView.Invalidate(); },
		[nameof(IMapHandler.UpdateMapElement)] = (h, v, _) => { h.PlatformView.Elements = v.Elements.ToList(); h.PlatformView.Invalidate(); },
	};

	public ImpellerMapHandler() : base(Mapper, CommandMapper)
	{
	}

	IMap IMapHandler.VirtualView => VirtualView;
	object IMapHandler.PlatformView => PlatformView;
	MapSpan? _pending;
	bool _pendingAnimated;

	protected override ImpellerMapView CreatePlatformView() => new();

	protected override void ConnectHandler(ImpellerMapView platformView)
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

	protected override void DisconnectHandler(ImpellerMapView platformView)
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

	static void MapShowInfoWindow(ImpellerMapHandler handler, IMap map, object? arg)
	{
		if (arg is not IMapPin pin)
			return;
		handler.PlatformView.InfoWindowPin = pin;
		handler.PlatformView.Invalidate();
	}

	static void MapMoveToRegion(ImpellerMapHandler handler, IMap map, object? arg)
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
		var (image, _) = await ImpellerImages.LoadAsync(pin.ImageSource);
		if (image is not null)
		{
			PlatformView.PinImages[pin] = image;
			PlatformView.Invalidate();
		}
	}
}

/// <summary>A Pin: the map handler draws it; property changes ask the map to redraw.</summary>
public class ImpellerMapPinHandler : MapPinHandler
{
	public static new IPropertyMapper<IMapPin, ImpellerMapPinHandler> Mapper =
		new PropertyMapper<IMapPin, ImpellerMapPinHandler>(Microsoft.Maui.Handlers.ElementHandler.ElementMapper)
		{
			[nameof(IMapPin.Location)] = MapPin,
			[nameof(IMapPin.Label)] = MapPin,
			[nameof(IMapPin.Address)] = MapPin,
			[nameof(IMapPin.ImageSource)] = MapPin,
			[nameof(IMapPin.ClusteringIdentifier)] = MapPin,
		};

	public ImpellerMapPinHandler() : base(Mapper)
	{
	}

	protected override object CreatePlatformElement() => new();

	public static void MapPin(ImpellerMapPinHandler handler, IMapPin pin) => (pin.Parent?.Handler as ImpellerMapHandler)?.UpdatePin(pin);
}
