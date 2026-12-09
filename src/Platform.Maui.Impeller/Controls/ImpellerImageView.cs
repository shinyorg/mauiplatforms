using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Platform.Impeller.Controls;

/// <summary>Draws a bitmap with MAUI's Aspect.</summary>
public class ImpellerImageView : ImpellerView
{
	RenderImage? _image;
	Aspect _aspect = Aspect.AspectFit;

	public ImpellerImageView()
	{
		Semantics.Role = ImpellerSemanticRole.Image;
	}

	public RenderImage? Image
	{
		get => _image;
		set
		{
			if (_image == value)
				return;
			_image = value;
			Invalidate();
		}
	}

	public Aspect Aspect { get => _aspect; set => Set(ref _aspect, value); }

	/// <summary>Device-independent size of the image: pixels divided by its scale (2 for an @2x file).</summary>
	public double ImageScale { get; set; } = 1;

	public Size NaturalSize => _image is null ? Size.Zero : new Size(_image.Width / ImageScale, _image.Height / ImageScale);

	public override Size Measure(double widthConstraint, double heightConstraint)
	{
		var natural = NaturalSize;
		if (natural.Width <= 0 || natural.Height <= 0)
			return Size.Zero;
		// Scale down to fit the constraints, keeping the aspect ratio, as the native image views report.
		var scale = Math.Min(1, Math.Min(
			double.IsFinite(widthConstraint) ? widthConstraint / natural.Width : 1,
			double.IsFinite(heightConstraint) ? heightConstraint / natural.Height : 1));
		return _aspect == Aspect.Fill ? natural : new Size(natural.Width * scale, natural.Height * scale);
	}

	protected override void OnDraw(ImpellerCanvas canvas) => DrawImageIn(canvas, Bounds);

	/// <summary>Draws the image with the view's Aspect inside <paramref name="area"/>, clipped to it.</summary>
	protected void DrawImageIn(ImpellerCanvas canvas, Rect area)
	{
		if (_image is null || area.Width <= 0 || area.Height <= 0)
			return;
		var dest = ImpellerImages.AspectRect(_aspect, NaturalSize, area);
		var save = canvas.Save();
		canvas.ClipRect(area.ToRenderRect());
		var paint = new RenderPaint { IsAntialias = true };
		if (!IsEffectivelyEnabled)
			paint.Color = RenderColors.Black.WithOpacity(ImpellerTheme.Current.DisabledOpacity);
		canvas.DrawImage(_image, dest.ToRenderRect(), new RenderSamplingOptions(RenderFilterMode.Linear, RenderMipmapMode.Linear), paint);
		canvas.RestoreToCount(save);
	}
}

/// <summary>Loads MAUI image sources into Impeller images.</summary>
public static class ImpellerImages
{
	static readonly HttpClient Http = new();
	static readonly Dictionary<string, (RenderImage? Image, double Scale)> FileCache = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Opens an app file (an image, a raw asset) the host can't read from disk: the browser fetches it. Set by the host.</summary>
	public static Func<string, Task<Stream?>>? AssetLoader { get; set; }

	/// <summary>Opens app files on hosts that can read them synchronously (embedded resources, the app bundle).</summary>
	public static Func<string, Stream?>? SyncAssetLoader { get; set; }

	public static Rect AspectRect(Aspect aspect, Size image, Rect bounds)
	{
		if (image.Width <= 0 || image.Height <= 0)
			return bounds;
		switch (aspect)
		{
			case Aspect.Fill:
				return bounds;
			case Aspect.Center:
				return new Rect(bounds.X + (bounds.Width - image.Width) / 2, bounds.Y + (bounds.Height - image.Height) / 2, image.Width, image.Height);
			default:
				var scale = aspect == Aspect.AspectFill
					? Math.Max(bounds.Width / image.Width, bounds.Height / image.Height)
					: Math.Min(bounds.Width / image.Width, bounds.Height / image.Height);
				var w = image.Width * scale;
				var h = image.Height * scale;
				return new Rect(bounds.X + (bounds.Width - w) / 2, bounds.Y + (bounds.Height - h) / 2, w, h);
		}
	}

	/// <summary>Loads an image source, or null when it can't be read.</summary>
	public static async Task<(RenderImage? Image, double Scale)> LoadAsync(IImageSource? source, IFontManager? fonts = null, CancellationToken cancellationToken = default)
	{
		try
		{
			switch (source)
			{
				case null:
					return (null, 1);
				case IFileImageSource file:
					return await LoadFileAsync(file.File);
				case IUriImageSource uri:
					var bytes = await Http.GetByteArrayAsync(uri.Uri, cancellationToken);
					return (await DecodeAsync(bytes), ScaleOf(bytes));
				case IStreamImageSource stream:
					using (var s = await stream.GetStreamAsync(cancellationToken))
					{
						var data = s is null ? null : ReadAll(s);
						return data is null ? (null, 1) : (await DecodeAsync(data), ScaleOf(data));
					}
				case IFontImageSource font:
					// A font the browser is still fetching would draw a missing-glyph box.
					await ImpellerFonts.WhenFontLoaded(font.Font.Family);
					return (RenderGlyph(font), 2);
				default:
					return (null, 1);
			}
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			Console.Error.WriteLine($"[maui-impeller] Image failed to load: {ex.Message}");
			return (null, 1);
		}
	}

	static async Task<(RenderImage? Image, double Scale)> LoadFileAsync(string file)
	{
		if (string.IsNullOrEmpty(file))
			return (null, 1);
		if (FileCache.TryGetValue(file, out var cached))
			return cached;

		// MAUI's resizetizer turns name.svg into name.png; here the SVG itself is shipped. An app's SVG MauiImages are listed
		// by the host's build (VectorImages), so those are read as SVG at once; anything else falls back to the SVG.
		var raster = Path.GetExtension(file).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg";
		var vector = raster && VectorImages.Contains(Path.GetFileNameWithoutExtension(file));
		var bytes = await ReadAppFileAsync(vector ? Path.ChangeExtension(file, ".svg") : file);
		if (bytes is null && raster)
			bytes = await ReadAppFileAsync(vector ? file : Path.ChangeExtension(file, ".svg"));
		var result = bytes is null ? (null, 1) : (await DecodeAsync(bytes), ScaleOf(bytes));
		if (result.Item1 is not null)
			FileCache[file] = result;
		return result;
	}

	/// <summary>
	/// The app's SVG MauiImages by name, which the host's build lists in the runtime config (Platform.Maui.Impeller.VectorImages,
	/// ';'-separated), so "logo.png" fetches logo.svg without asking for a PNG that was never shipped.
	/// </summary>
	static readonly HashSet<string> VectorImages = new(
		(AppContext.GetData("Platform.Maui.Impeller.VectorImages") as string ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
		StringComparer.OrdinalIgnoreCase);

	/// <summary>Reads an app file: from disk, the host's synchronous loader (app bundle) or its asynchronous one (fetch).</summary>
	public static async Task<byte[]?> ReadAppFileAsync(string file)
	{
		var candidates = new[] { file, Path.Combine(AppContext.BaseDirectory, file), Path.Combine(AppContext.BaseDirectory, "Resources", file) };
		var path = OperatingSystem.IsBrowser() ? null : candidates.FirstOrDefault(File.Exists);
		if (path is not null)
			return await File.ReadAllBytesAsync(path);

		using var sync = SyncAssetLoader?.Invoke(file);
		if (sync is not null)
			return ReadAll(sync);
		if (AssetLoader is not { } loader)
			return null;
		using var stream = await loader(file);
		return stream is null ? null : ReadAll(stream);
	}

	static byte[] ReadAll(Stream stream)
	{
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		return memory.ToArray();
	}

	/// <summary>How much larger than its natural size an SVG is rasterized, so it stays crisp on high-density screens.</summary>
	public const double SvgScale = 3;

	public static RenderImage? Decode(Stream stream)
	{
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		return Decode(memory.ToArray());
	}

	/// <summary>Like <see cref="Decode(byte[])"/>, and with the host's asynchronous decoder when its codec can't read the data.</summary>
	public static async Task<RenderImage?> DecodeAsync(byte[] bytes)
	{
		if (LooksLikeSvg(bytes))
			return DecodeSvg(bytes);
		var bitmap = await ImpellerImaging.DecodeAsync(bytes);
		return bitmap is null ? null : RenderImage.FromBitmap(bitmap);
	}

	public static RenderImage? Decode(byte[] bytes)
	{
		if (LooksLikeSvg(bytes))
			return DecodeSvg(bytes);
		return RenderImage.FromEncodedData(bytes);
	}

	static bool LooksLikeSvg(byte[] bytes)
	{
		var head = System.Text.Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 512)).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
		return head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)
			|| (head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) && head.Contains("<svg", StringComparison.OrdinalIgnoreCase))
			|| head.StartsWith("<!DOCTYPE svg", StringComparison.OrdinalIgnoreCase);
	}

	static RenderImage? DecodeSvg(byte[] bytes)
	{
		using var stream = new MemoryStream(bytes);
		var picture = Svg.ImpellerSvg.Load(stream);
		if (picture is null)
			return null;
		// Drawn as vectors: the size only sets the image's pixel units (natural size × SvgScale, as before).
		var size = picture.CullRect;
		return RenderImage.FromPicture(picture, (int)Math.Ceiling(size.Width * SvgScale), (int)Math.Ceiling(size.Height * SvgScale));
	}

	/// <summary>The scale an image was decoded at: SVGs are rasterized larger than their natural size.</summary>
	public static double ScaleOf(byte[] bytes) => LooksLikeSvg(bytes) ? SvgScale : 1;

	/// <summary>Draws a FontImageSource glyph at twice its size, for crisp drawing on high-density screens.</summary>
	static RenderImage? RenderGlyph(IFontImageSource source)
	{
		if (string.IsNullOrEmpty(source.Glyph))
			return null;
		const float scale = 2;
		var size = (float)(source.Font.Size > 0 ? source.Font.Size : 24);
		var typeface = ImpellerFonts.Resolve(source.Font.Family, (int)source.Font.Weight, source.Font.Slant != FontSlant.Default);
		var font = new TextFont(typeface, size * scale);
		var (glyphs, positions, advance) = font.ShapeLine(source.Glyph);
		var width = Math.Max(1, (int)Math.Ceiling(advance));
		font.GetFontMetrics(out var metrics);
		var height = Math.Max(1, (int)Math.Ceiling(metrics.Descent - metrics.Ascent));
		var side = Math.Max(width, height);
		var paint = new RenderPaint { IsAntialias = true, Color = source.Color.ToRender(ImpellerTheme.Current.OnSurface) };
		using var canvas = new ImpellerCanvas(RenderRect.Create(side, side));
		canvas.DrawGlyphs(font, glyphs, positions, (side - width) / 2f, (side - height) / 2f - metrics.Ascent, paint);
		return RenderImage.FromPicture(canvas.EndRecording(), side, side);
	}
}
