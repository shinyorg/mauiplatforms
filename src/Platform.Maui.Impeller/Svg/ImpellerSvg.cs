#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Microsoft.Maui.Platform.Impeller.Svg;

/// <summary>
/// A small, reflection-free SVG renderer that records an SVG document into an <see cref="RenderPicture"/>.
/// It covers the static subset of SVG that app images, icons and splash screens use: shapes, paths,
/// groups, use/symbol, transforms, presentation attributes, style attributes and simple style sheets,
/// solid colours, linear and radial gradients, clip paths, group opacity and basic text.
/// </summary>
public static class ImpellerSvg
{
	const string XLinkNamespace = "http://www.w3.org/1999/xlink";

	/// <summary>
	/// Parses an SVG document from a stream. Returns null when the stream is not well formed XML
	/// or its root element is not &lt;svg&gt;. The picture's CullRect is the SVG viewport size.
	/// </summary>
	public static RenderPicture? Load(Stream stream)
	{
		if (stream is null)
			return null;

		using var reader = XmlReader.Create(stream, CreateReaderSettings());
		return LoadCore(reader);
	}

	/// <summary>
	/// Parses an SVG document from its text. Returns null when the text is not well formed XML
	/// or its root element is not &lt;svg&gt;. The picture's CullRect is the SVG viewport size.
	/// </summary>
	public static RenderPicture? Load(string svgText)
	{
		if (string.IsNullOrWhiteSpace(svgText))
			return null;

		using var text = new StringReader(svgText);
		using var reader = XmlReader.Create(text, CreateReaderSettings());
		return LoadCore(reader);
	}

	/// <summary>
	/// Draws a picture scaled so its CullRect fills <paramref name="dest"/> exactly (SVG images draw as vectors, at
	/// any size, instead of being rasterized).
	/// </summary>
	public static void Draw(ImpellerCanvas canvas, RenderPicture picture, RenderRect dest, RenderPaint? paint = null)
	{
		var cull = picture.CullRect;
		if (cull.Width <= 0 || cull.Height <= 0 || dest.Width <= 0 || dest.Height <= 0)
			return;
		var save = canvas.Save();
		canvas.ClipRect(dest);
		canvas.Translate(dest.Left, dest.Top);
		canvas.Scale(dest.Width / cull.Width, dest.Height / cull.Height);
		canvas.Translate(-cull.Left, -cull.Top);
		canvas.DrawPicture(picture, paint);
		canvas.RestoreToCount(save);
	}

	static XmlReaderSettings CreateReaderSettings() => new()
	{
		DtdProcessing = DtdProcessing.Ignore,
		XmlResolver = null,
		IgnoreComments = true,
		IgnoreProcessingInstructions = true,
	};

	static RenderPicture? LoadCore(XmlReader reader)
	{
		XDocument document;
		try
		{
			document = XDocument.Load(reader, LoadOptions.None);
		}
		catch (XmlException)
		{
			return null;
		}

		var root = document.Root;
		if (root is null || root.Name.LocalName != "svg")
			return null;

		try
		{
			var renderer = new SvgRenderer(root);
			return renderer.Record();
		}
		catch (Exception)
		{
			// An image decoder must never take the app down; anything unexpected yields "no image".
			return null;
		}
	}

	// ------------------------------------------------------------------------------------------
	// Renderer
	// ------------------------------------------------------------------------------------------

	sealed class SvgRenderer
	{
		const int MaxDepth = 128;
		const int MaxUseDepth = 16;

		readonly XElement root;
		readonly Dictionary<string, XElement> ids = new(StringComparer.Ordinal);
		readonly List<CssRule> rules;
		readonly Dictionary<XElement, Dictionary<string, string>> propertyCache = new();

		float viewportWidth = 100;
		float viewportHeight = 100;
		int depth;
		int useDepth;

		public SvgRenderer(XElement root)
		{
			this.root = root;
			var parsedRules = new List<CssRule>();

			foreach (var element in root.DescendantsAndSelf())
			{
				var id = (string?)element.Attribute("id");
				if (!string.IsNullOrEmpty(id))
					ids.TryAdd(id, element);

				if (element.Name.LocalName == "style")
					Css.Parse(element.Value, parsedRules);
			}

			rules = parsedRules
				.OrderBy(r => r.Specificity)
				.ThenBy(r => r.Order)
				.ToList();
		}

		float ViewportDiagonal => MathF.Sqrt((viewportWidth * viewportWidth + viewportHeight * viewportHeight) / 2f);

		public RenderPicture Record()
		{
			var viewBox = ParseViewBox(Attr(root, "viewBox"));
			var size = ResolveRootSize(viewBox);

			viewportWidth = viewBox?.Width ?? size.Width;
			viewportHeight = viewBox?.Height ?? size.Height;

			var bounds = new RenderRect(0, 0, size.Width, size.Height);
			using var canvas = new ImpellerCanvas(bounds);
			canvas.ClipRect(bounds, RenderClipOperation.Intersect, false);

			if (viewBox is RenderRect vb)
			{
				var matrix = ViewBoxTransform(vb, size.Width, size.Height, Attr(root, "preserveAspectRatio"));
				canvas.Concat(matrix);
			}

			RenderElement(canvas, root, SvgState.CreateDefault(), true);
			return canvas.EndRecording();
		}

		RenderSize ResolveRootSize(RenderRect? viewBox)
		{
			var width = ParseAbsoluteLength(Attr(root, "width"));
			var height = ParseAbsoluteLength(Attr(root, "height"));
			var hasViewBox = viewBox is RenderRect box && box.Width > 0 && box.Height > 0;
			var vb = viewBox ?? RenderRect.Empty;

			if (width is null && height is null)
				return hasViewBox ? new RenderSize(vb.Width, vb.Height) : new RenderSize(100, 100);

			if (width is null)
				return new RenderSize(hasViewBox ? height!.Value * vb.Width / vb.Height : 100, height!.Value);

			if (height is null)
				return new RenderSize(width.Value, hasViewBox ? width.Value * vb.Height / vb.Width : 100);

			return new RenderSize(width.Value, height.Value);
		}

		// A root width/height that is absent, a percentage, invalid or non-positive gives null.
		static float? ParseAbsoluteLength(string? text)
		{
			if (string.IsNullOrWhiteSpace(text) || text.Trim().EndsWith('%'))
				return null;

			return TryParseLength(text, 0, 16, out var value) && value > 0 ? value : null;
		}

		// --------------------------------------------------------------------------------------
		// Element dispatch
		// --------------------------------------------------------------------------------------

		static bool IsRendered(string name) => name switch
		{
			"svg" or "g" or "a" or "switch" or "use" or "text" => true,
			"path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" => true,
			_ => false,
		};

		static bool IsShape(string name) => name switch
		{
			"path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" => true,
			_ => false,
		};

		void RenderElement(ImpellerCanvas canvas, XElement element, SvgState parentState, bool isRoot)
		{
			var name = element.Name.LocalName;
			if (!IsRendered(name) || depth > MaxDepth)
				return;

			var props = GetProperties(element);
			if (Prop(props, "display") == "none")
				return;

			var opacity = ParseOpacity(Prop(props, "opacity"), 1f);
			if (opacity <= 0)
				return;

			var state = parentState.Derive(props, this);
			var restoreTo = canvas.Save();
			depth++;

			try
			{
				var transform = ParseTransform(Attr(element, "transform"));
				if (!transform.IsIdentity)
					canvas.Concat(transform);

				if (name == "use")
				{
					var x = Length(Attr(element, "x"), viewportWidth, state.FontSize, 0);
					var y = Length(Attr(element, "y"), viewportHeight, state.FontSize, 0);
					canvas.Translate(x, y);
				}

				ApplyClipPath(canvas, element, props, parentState);

				if (opacity < 1f)
				{
					var layerPaint = new RenderPaint { Color = RenderColors.Black.WithAlpha(ToByte(opacity)) };
					canvas.SaveLayer(layerPaint);
				}

				if (IsShape(name))
					DrawShape(canvas, element, state);
				else if (name == "text")
					DrawText(canvas, element, state);
				else if (name == "use")
					RenderUse(canvas, element, state);
				else if (name == "svg" && !isRoot)
					RenderNestedSvg(canvas, element, state);
				else if (name == "switch")
					RenderSwitch(canvas, element, state);
				else
					RenderChildren(canvas, element, state);
			}
			finally
			{
				depth--;
				canvas.RestoreToCount(restoreTo);
			}
		}

		void RenderChildren(ImpellerCanvas canvas, XElement element, SvgState state)
		{
			foreach (var child in element.Elements())
				RenderElement(canvas, child, state, false);
		}

		void RenderSwitch(ImpellerCanvas canvas, XElement element, SvgState state)
		{
			var first = element.Elements().FirstOrDefault(e => IsRendered(e.Name.LocalName));
			if (first is not null)
				RenderElement(canvas, first, state, false);
		}

		void RenderNestedSvg(ImpellerCanvas canvas, XElement element, SvgState state)
		{
			var x = Length(Attr(element, "x"), viewportWidth, state.FontSize, 0);
			var y = Length(Attr(element, "y"), viewportHeight, state.FontSize, 0);
			var width = Length(Attr(element, "width"), viewportWidth, state.FontSize, viewportWidth);
			var height = Length(Attr(element, "height"), viewportHeight, state.FontSize, viewportHeight);
			if (width <= 0 || height <= 0)
				return;

			canvas.Translate(x, y);
			canvas.ClipRect(new RenderRect(0, 0, width, height), RenderClipOperation.Intersect, true);

			var viewBox = ParseViewBox(Attr(element, "viewBox"));
			if (viewBox is RenderRect vb)
			{
				var matrix = ViewBoxTransform(vb, width, height, Attr(element, "preserveAspectRatio"));
				canvas.Concat(matrix);
			}

			RenderChildren(canvas, element, state);
		}

		void RenderUse(ImpellerCanvas canvas, XElement element, SvgState state)
		{
			var target = ResolveHref(element);
			if (target is null || useDepth >= MaxUseDepth || IsAncestorOrSelf(target, element))
				return;

			useDepth++;
			try
			{
				if (target.Name.LocalName == "symbol")
					RenderSymbol(canvas, element, target, state);
				else
					RenderElement(canvas, target, state, false);
			}
			finally
			{
				useDepth--;
			}
		}

		void RenderSymbol(ImpellerCanvas canvas, XElement use, XElement symbol, SvgState useState)
		{
			var props = GetProperties(symbol);
			if (Prop(props, "display") == "none")
				return;

			var state = useState.Derive(props, this);
			var opacity = ParseOpacity(Prop(props, "opacity"), 1f);
			var restoreTo = canvas.Save();

			var width = Length(Attr(use, "width") ?? Attr(symbol, "width"), viewportWidth, state.FontSize, viewportWidth);
			var height = Length(Attr(use, "height") ?? Attr(symbol, "height"), viewportHeight, state.FontSize, viewportHeight);
			var viewBox = ParseViewBox(Attr(symbol, "viewBox"));

			if (viewBox is RenderRect vb && width > 0 && height > 0)
			{
				canvas.ClipRect(new RenderRect(0, 0, width, height), RenderClipOperation.Intersect, true);
				var matrix = ViewBoxTransform(vb, width, height, Attr(symbol, "preserveAspectRatio"));
				canvas.Concat(matrix);
			}

			if (opacity < 1f)
			{
				var layerPaint = new RenderPaint { Color = RenderColors.Black.WithAlpha(ToByte(opacity)) };
				canvas.SaveLayer(layerPaint);
			}

			if (opacity > 0)
				RenderChildren(canvas, symbol, state);

			canvas.RestoreToCount(restoreTo);
		}

		XElement? ResolveHref(XElement element)
		{
			var href = (string?)element.Attribute("href") ?? (string?)element.Attribute(XName.Get("href", XLinkNamespace));
			if (string.IsNullOrWhiteSpace(href))
				return null;

			var id = href.Trim();
			var hash = id.IndexOf('#');
			if (hash < 0)
				return null;

			id = id[(hash + 1)..];
			return ids.TryGetValue(id, out var target) ? target : null;
		}

		static bool IsAncestorOrSelf(XElement candidate, XElement element)
			=> element.AncestorsAndSelf().Any(a => ReferenceEquals(a, candidate));

		// --------------------------------------------------------------------------------------
		// Shapes
		// --------------------------------------------------------------------------------------

		void DrawShape(ImpellerCanvas canvas, XElement element, SvgState state)
		{
			if (!state.Visible)
				return;

			var path = BuildShapePath(element, state);
			if (path is null)
				return;

			path.FillType = state.FillRule;
			var bounds = path.Bounds;

			// A lone line has no interior, so it is never filled.
			if (element.Name.LocalName != "line")
			{
				var fill = CreateFillPaint(state, bounds);
				if (fill is not null)
					canvas.DrawPath(path, fill);
			}

			var stroke = CreateStrokePaint(state, bounds);
			if (stroke is not null)
				canvas.DrawPath(path, stroke);
		}

		RenderPath? BuildShapePath(XElement element, SvgState state)
		{
			var fontSize = state.FontSize;
			switch (element.Name.LocalName)
			{
				case "path":
				{
					var data = Attr(element, "d");
					if (string.IsNullOrWhiteSpace(data))
						return null;
					return RenderPath.ParseSvgPathData(data);
				}
				case "rect":
				{
					var x = Length(Attr(element, "x"), viewportWidth, fontSize, 0);
					var y = Length(Attr(element, "y"), viewportHeight, fontSize, 0);
					var width = Length(Attr(element, "width"), viewportWidth, fontSize, 0);
					var height = Length(Attr(element, "height"), viewportHeight, fontSize, 0);
					if (width <= 0 || height <= 0)
						return null;

					var rxText = Attr(element, "rx");
					var ryText = Attr(element, "ry");
					var hasRx = TryParseLength(rxText, viewportWidth, fontSize, out var rx) && rx >= 0;
					var hasRy = TryParseLength(ryText, viewportHeight, fontSize, out var ry) && ry >= 0;
					if (hasRx && !hasRy)
						ry = rx;
					else if (hasRy && !hasRx)
						rx = ry;
					else if (!hasRx && !hasRy)
					{
						rx = 0;
						ry = 0;
					}

					rx = Math.Min(rx, width / 2);
					ry = Math.Min(ry, height / 2);

					var builder = new RenderPath();
					var rect = new RenderRect(x, y, x + width, y + height);
					if (rx > 0 && ry > 0)
						builder.AddRoundRect(rect, rx, ry, RenderPathDirection.Clockwise);
					else
						builder.AddRect(rect, RenderPathDirection.Clockwise);
					return builder;
				}
				case "circle":
				{
					var cx = Length(Attr(element, "cx"), viewportWidth, fontSize, 0);
					var cy = Length(Attr(element, "cy"), viewportHeight, fontSize, 0);
					var r = Length(Attr(element, "r"), ViewportDiagonal, fontSize, 0);
					if (r <= 0)
						return null;

					var builder = new RenderPath();
					builder.AddCircle(cx, cy, r, RenderPathDirection.Clockwise);
					return builder;
				}
				case "ellipse":
				{
					var cx = Length(Attr(element, "cx"), viewportWidth, fontSize, 0);
					var cy = Length(Attr(element, "cy"), viewportHeight, fontSize, 0);
					var rxText = Attr(element, "rx");
					var ryText = Attr(element, "ry");
					var hasRx = TryParseLength(rxText, viewportWidth, fontSize, out var rx);
					var hasRy = TryParseLength(ryText, viewportHeight, fontSize, out var ry);
					if (hasRx && !hasRy)
						ry = rx;
					else if (hasRy && !hasRx)
						rx = ry;
					if (rx <= 0 || ry <= 0)
						return null;

					var builder = new RenderPath();
					builder.AddOval(new RenderRect(cx - rx, cy - ry, cx + rx, cy + ry), RenderPathDirection.Clockwise);
					return builder;
				}
				case "line":
				{
					var x1 = Length(Attr(element, "x1"), viewportWidth, fontSize, 0);
					var y1 = Length(Attr(element, "y1"), viewportHeight, fontSize, 0);
					var x2 = Length(Attr(element, "x2"), viewportWidth, fontSize, 0);
					var y2 = Length(Attr(element, "y2"), viewportHeight, fontSize, 0);

					var builder = new RenderPath();
					builder.MoveTo(x1, y1);
					builder.LineTo(x2, y2);
					return builder;
				}
				case "polyline":
				case "polygon":
				{
					var numbers = ParseNumbers(Attr(element, "points"));
					var count = numbers.Count / 2;
					if (count < 2)
						return null;

					var points = new RenderPoint[count];
					for (var i = 0; i < count; i++)
						points[i] = new RenderPoint(numbers[i * 2], numbers[i * 2 + 1]);

					var builder = new RenderPath();
					builder.AddPoly(points, element.Name.LocalName == "polygon");
					return builder;
				}
				default:
					return null;
			}
		}

		// --------------------------------------------------------------------------------------
		// Text
		// --------------------------------------------------------------------------------------

		void DrawText(ImpellerCanvas canvas, XElement element, SvgState state)
		{
			if (!state.Visible)
				return;

			var text = CollectText(element);
			if (text.Length == 0)
				return;

			var x = FirstLength(Attr(element, "x"), viewportWidth, state.FontSize);
			var y = FirstLength(Attr(element, "y"), viewportHeight, state.FontSize);
			x += FirstLength(Attr(element, "dx"), viewportWidth, state.FontSize);
			y += FirstLength(Attr(element, "dy"), viewportHeight, state.FontSize);

			var font = CreateFont(state);
			var (glyphs, positions, advance) = font.ShapeLine(text);
			var left = state.TextAnchor switch
			{
				"middle" => x - advance / 2,
				"end" => x - advance,
				_ => x,
			};
			var metrics = font.GetFontMetrics();
			var bounds = new RenderRect(left, y + metrics.Ascent, left + advance, y + metrics.Descent);

			var fill = CreateFillPaint(state, bounds);
			if (fill is not null)
				canvas.DrawGlyphs(font, glyphs, positions, left, y, fill);

			var stroke = CreateStrokePaint(state, bounds);
			if (stroke is not null)
				canvas.DrawGlyphs(font, glyphs, positions, left, y, stroke);
		}

		static string CollectText(XElement element)
		{
			var raw = string.Concat(element.DescendantNodes().OfType<XText>().Select(t => t.Value));
			var builder = new StringBuilder(raw.Length);
			var lastWasSpace = false;
			foreach (var c in raw)
			{
				var isSpace = char.IsWhiteSpace(c);
				if (!isSpace)
					builder.Append(c);
				else if (!lastWasSpace)
					builder.Append(' ');
				lastWasSpace = isSpace;
			}
			return builder.ToString().Trim();
		}

		static float FirstLength(string? text, float percentBase, float fontSize)
		{
			if (string.IsNullOrWhiteSpace(text))
				return 0;

			var first = text.Split(new[] { ' ', ',', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
			return Length(first, percentBase, fontSize, 0);
		}

		static TextFont CreateFont(SvgState state)
		{
			var italic = state.FontSlant != TypefaceSlant.Upright;
			var typeface = ResolveTypeface(state.FontFamily, state.FontWeight, italic);
			var font = new TextFont(typeface, state.FontSize);
			if (italic && typeface.FontSlant == TypefaceSlant.Upright)
				font.SkewX = -0.2f;
			return font;
		}

		static Typeface ResolveTypeface(string familyList, int weight, bool italic)
		{
			var families = familyList
				.Split(',', StringSplitOptions.RemoveEmptyEntries)
				.Select(f => MapGenericFamily(f.Trim().Trim('\'', '"').Trim()))
				.Where(f => f.Length > 0)
				.ToList();

			var match = families
				.Select(f => ImpellerFonts.Provider?.MatchFamily(f, weight, italic))
				.FirstOrDefault(t => t is not null);

			return match ?? ImpellerFonts.Resolve(null, weight, italic);
		}

		static string MapGenericFamily(string family) => family.ToLowerInvariant() switch
		{
			"sans-serif" or "system-ui" or "ui-sans-serif" => "Helvetica",
			"serif" or "ui-serif" => "Times New Roman",
			"monospace" or "ui-monospace" => "Courier New",
			_ => family,
		};

		// --------------------------------------------------------------------------------------
		// Paints
		// --------------------------------------------------------------------------------------

		RenderPaint? CreateFillPaint(SvgState state, RenderRect bounds)
		{
			var paint = CreatePaint(state.Fill, state.FillOpacity, state, bounds);
			if (paint is not null)
				paint.Style = RenderPaintStyle.Fill;
			return paint;
		}

		RenderPaint? CreateStrokePaint(SvgState state, RenderRect bounds)
		{
			if (state.StrokeWidth <= 0)
				return null;

			var paint = CreatePaint(state.Stroke, state.StrokeOpacity, state, bounds);
			if (paint is null)
				return null;

			paint.Style = RenderPaintStyle.Stroke;
			paint.StrokeWidth = state.StrokeWidth;
			paint.StrokeCap = state.LineCap;
			paint.StrokeJoin = state.LineJoin;
			paint.StrokeMiter = state.MiterLimit;
			if (state.DashArray is float[] dashes)
				paint.PathEffect = RenderPathEffect.CreateDash(dashes, state.DashOffset);
			return paint;
		}

		RenderPaint? CreatePaint(string spec, float opacity, SvgState state, RenderRect bounds)
		{
			var value = spec.Trim();
			if (opacity <= 0 || value.Length == 0 || value == "none")
				return null;

			if (value.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
				return CreateReferencePaint(value, opacity, state, bounds);

			return TryResolveColor(value, state, out var color) ? CreateSolidPaint(color, opacity) : null;
		}

		RenderPaint? CreateReferencePaint(string value, float opacity, SvgState state, RenderRect bounds)
		{
			var close = value.IndexOf(')');
			if (close < 0)
				return null;

			var id = value[4..close].Trim().Trim('\'', '"').TrimStart('#');
			var fallback = value[(close + 1)..].Trim();

			var outcome = ResolveGradient(id, bounds, out var shader, out var solid);
			switch (outcome)
			{
				case GradientOutcome.Shader:
					return new RenderPaint
					{
						IsAntialias = true,
						Shader = shader,
						Color = RenderColors.Black.WithAlpha(ToByte(opacity)),
					};
				case GradientOutcome.Solid:
					return CreateSolidPaint(solid, opacity);
				case GradientOutcome.Nothing:
					return null;
				default:
					var hasFallback = fallback.Length > 0 && fallback != "none";
					return hasFallback && TryResolveColor(fallback, state, out var color) ? CreateSolidPaint(color, opacity) : null;
			}
		}

		static bool TryResolveColor(string value, SvgState state, out RenderColor color)
		{
			if (value.Equals("currentColor", StringComparison.OrdinalIgnoreCase))
			{
				color = state.Color;
				return true;
			}
			return SvgColors.TryParse(value, out color);
		}

		static RenderPaint? CreateSolidPaint(RenderColor color, float opacity)
		{
			var alpha = ToByte(color.Alpha / 255f * opacity);
			if (alpha == 0)
				return null;
			return new RenderPaint { IsAntialias = true, Color = color.WithAlpha(alpha) };
		}

		// --------------------------------------------------------------------------------------
		// Gradients
		// --------------------------------------------------------------------------------------

		enum GradientOutcome
		{
			Missing,
			Nothing,
			Solid,
			Shader,
		}

		GradientOutcome ResolveGradient(string id, RenderRect bounds, out RenderShader? shader, out RenderColor solid)
		{
			shader = null;
			solid = RenderColors.Transparent;

			if (!ids.TryGetValue(id, out var element))
				return GradientOutcome.Missing;

			var kind = element.Name.LocalName;
			if (kind != "linearGradient" && kind != "radialGradient")
				return GradientOutcome.Missing;

			var chain = GetHrefChain(element);
			string? Get(string name) => chain.Select(e => Attr(e, name)).FirstOrDefault(v => v is not null);

			var stopOwner = chain.FirstOrDefault(e => e.Elements().Any(s => s.Name.LocalName == "stop"));
			var stops = stopOwner is null ? new List<(float Offset, RenderColor Color)>() : ReadStops(stopOwner);
			if (stops.Count == 0)
				return GradientOutcome.Nothing;

			if (stops.Count == 1)
			{
				solid = stops[0].Color;
				return GradientOutcome.Solid;
			}

			var userSpace = Get("gradientUnits") == "userSpaceOnUse";
			if (!userSpace && (bounds.Width <= 0 || bounds.Height <= 0))
				return GradientOutcome.Nothing;

			var gradientTransform = ParseTransform(Get("gradientTransform"));
			var localMatrix = userSpace
				? gradientTransform
				: RenderMatrix.CreateScaleTranslation(bounds.Width, bounds.Height, bounds.Left, bounds.Top).PreConcat(gradientTransform);

			var tileMode = Get("spreadMethod") switch
			{
				"reflect" => RenderShaderTileMode.Mirror,
				"repeat" => RenderShaderTileMode.Repeat,
				_ => RenderShaderTileMode.Clamp,
			};

			var colors = stops.Select(s => s.Color).ToArray();
			var offsets = stops.Select(s => s.Offset).ToArray();

			if (kind == "linearGradient")
			{
				var x1 = GradientCoordinate(Get("x1"), userSpace, viewportWidth, 0f);
				var y1 = GradientCoordinate(Get("y1"), userSpace, viewportHeight, 0f);
				var x2 = GradientCoordinate(Get("x2"), userSpace, viewportWidth, userSpace ? viewportWidth : 1f);
				var y2 = GradientCoordinate(Get("y2"), userSpace, viewportHeight, 0f);

				if (x1 == x2 && y1 == y2)
				{
					solid = colors[^1];
					return GradientOutcome.Solid;
				}

				shader = RenderShader.CreateLinearGradient(new RenderPoint(x1, y1), new RenderPoint(x2, y2), colors, offsets, tileMode, localMatrix);
				return GradientOutcome.Shader;
			}

			var cx = GradientCoordinate(Get("cx"), userSpace, viewportWidth, userSpace ? viewportWidth / 2 : 0.5f);
			var cy = GradientCoordinate(Get("cy"), userSpace, viewportHeight, userSpace ? viewportHeight / 2 : 0.5f);
			var r = GradientCoordinate(Get("r"), userSpace, ViewportDiagonal, userSpace ? ViewportDiagonal / 2 : 0.5f);
			var fx = GradientCoordinate(Get("fx"), userSpace, viewportWidth, cx);
			var fy = GradientCoordinate(Get("fy"), userSpace, viewportHeight, cy);

			if (r <= 0)
			{
				solid = colors[^1];
				return GradientOutcome.Solid;
			}

			var center = new RenderPoint(cx, cy);
			shader = fx == cx && fy == cy
				? RenderShader.CreateRadialGradient(center, r, colors, offsets, tileMode, localMatrix)
				: RenderShader.CreateTwoPointConicalGradient(new RenderPoint(fx, fy), 0, center, r, colors, offsets, tileMode, localMatrix);
			return GradientOutcome.Shader;
		}

		List<XElement> GetHrefChain(XElement element)
		{
			var chain = new List<XElement>();
			var current = element;
			while (current is not null && chain.Count < 16 && !chain.Contains(current))
			{
				chain.Add(current);
				current = ResolveHref(current);
			}
			return chain;
		}

		List<(float Offset, RenderColor Color)> ReadStops(XElement gradient)
		{
			var stops = new List<(float Offset, RenderColor Color)>();
			var previous = 0f;

			foreach (var stop in gradient.Elements().Where(e => e.Name.LocalName == "stop"))
			{
				var props = GetProperties(stop);
				var offset = ParseOpacity(Attr(stop, "offset") ?? Prop(props, "offset"), 0f);
				offset = Math.Max(previous, offset);
				previous = offset;

				var colorText = Prop(props, "stop-color") ?? "black";
				var baseColor = RenderColors.Black;
				if (colorText.Equals("currentColor", StringComparison.OrdinalIgnoreCase))
					SvgColors.TryParse(Prop(props, "color") ?? "black", out baseColor);
				else if (!SvgColors.TryParse(colorText, out baseColor))
					baseColor = RenderColors.Black;

				var stopOpacity = ParseOpacity(Prop(props, "stop-opacity"), 1f);
				stops.Add((offset, baseColor.WithAlpha(ToByte(baseColor.Alpha / 255f * stopOpacity))));
			}

			return stops;
		}

		static float GradientCoordinate(string? text, bool userSpace, float percentBase, float fallback)
		{
			if (string.IsNullOrWhiteSpace(text))
				return fallback;

			if (userSpace)
				return Length(text, percentBase, 16, fallback);

			var trimmed = text.Trim();
			if (trimmed.EndsWith('%'))
				return TryParseFloat(trimmed[..^1], out var percent) ? percent / 100f : fallback;

			return TryParseFloat(trimmed, out var value) ? value : fallback;
		}

		// --------------------------------------------------------------------------------------
		// Clipping
		// --------------------------------------------------------------------------------------

		void ApplyClipPath(ImpellerCanvas canvas, XElement element, Dictionary<string, string> props, SvgState parentState)
		{
			var reference = Prop(props, "clip-path");
			if (reference is null || !reference.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
				return;

			var close = reference.IndexOf(')');
			if (close < 0)
				return;

			var id = reference[4..close].Trim().Trim('\'', '"').TrimStart('#');
			if (!ids.TryGetValue(id, out var clipElement) || clipElement.Name.LocalName != "clipPath")
				return;

			var state = parentState.Derive(props, this);
			var clip = BuildClipPath(clipElement, element, state);
			canvas.ClipPath(clip, RenderClipOperation.Intersect, true);
		}

		RenderPath BuildClipPath(XElement clipElement, XElement target, SvgState state)
		{
			var clipState = state.Derive(GetProperties(clipElement), this);
			var childPaths = clipElement.Elements()
				.Select(child => BuildClipChildPath(child, clipState))
				.Where(p => p is not null)
				.Select(p => p!)
				.ToList();

			var result = new RenderPath();
			foreach (var childPath in childPaths)
			{
				var combined = result.IsEmpty ? null : result.Op(childPath, RenderPathOp.Union);
				if (result.IsEmpty)
				{
					result = childPath;
				}
				else
				{
					if (combined is not null)
					{
						result = combined;
					}
				}
			}

			var transform = ParseTransform(Attr(clipElement, "transform"));
			if (Attr(clipElement, "clipPathUnits") == "objectBoundingBox")
			{
				var box = GetBounds(target, state);
				transform = RenderMatrix.CreateScaleTranslation(box.Width, box.Height, box.Left, box.Top).PreConcat(transform);
			}

			if (!transform.IsIdentity)
				result.Transform(transform);

			return result;
		}

		RenderPath? BuildClipChildPath(XElement child, SvgState clipState)
		{
			var name = child.Name.LocalName;
			var props = GetProperties(child);
			if (Prop(props, "display") == "none")
				return null;

			var state = clipState.Derive(props, this);
			if (!state.Visible)
				return null;

			var transform = ParseTransform(Attr(child, "transform"));
			RenderPath? path = null;

			if (IsShape(name))
				path = BuildShapePath(child, state);
			else if (name == "use")
			{
				var target = ResolveHref(child);
				var targetIsShape = target is not null && IsShape(target.Name.LocalName);
				if (targetIsShape)
				{
					var targetState = state.Derive(GetProperties(target!), this);
					path = BuildShapePath(target!, targetState);
					var x = Length(Attr(child, "x"), viewportWidth, state.FontSize, 0);
					var y = Length(Attr(child, "y"), viewportHeight, state.FontSize, 0);
					var targetTransform = ParseTransform(Attr(target!, "transform"));
					transform = transform.PreConcat(RenderMatrix.CreateTranslation(x, y)).PreConcat(targetTransform);
					state = targetState;
				}
			}

			if (path is null)
				return null;

			path.FillType = state.ClipRule;
			if (!transform.IsIdentity)
				path.Transform(transform);
			return path;
		}

		// Bounding box of an element in its own user space (before its transform), used for
		// objectBoundingBox clip paths.
		RenderRect GetBounds(XElement element, SvgState state)
		{
			var name = element.Name.LocalName;
			if (IsShape(name))
			{
				var path = BuildShapePath(element, state);
				return path?.Bounds ?? RenderRect.Empty;
			}

			if (name == "text")
			{
				var font = CreateFont(state);
				var x = FirstLength(Attr(element, "x"), viewportWidth, state.FontSize);
				var y = FirstLength(Attr(element, "y"), viewportHeight, state.FontSize);
				var (_, _, advance) = font.ShapeLine(CollectText(element));
				var left = state.TextAnchor == "middle" ? x - advance / 2 : state.TextAnchor == "end" ? x - advance : x;
				var metrics = font.GetFontMetrics();
				return new RenderRect(left, y + metrics.Ascent, left + advance, y + metrics.Descent);
			}

			if (name == "use")
			{
				var target = ResolveHref(element);
				if (target is null || useDepth >= MaxUseDepth || IsAncestorOrSelf(target, element))
					return RenderRect.Empty;

				useDepth++;
				var inner = TransformedChildBounds(target, state);
				useDepth--;
				var x = Length(Attr(element, "x"), viewportWidth, state.FontSize, 0);
				var y = Length(Attr(element, "y"), viewportHeight, state.FontSize, 0);
				inner.Offset(x, y);
				return inner;
			}

			if (name is "g" or "svg" or "a" or "switch" or "symbol")
			{
				if (depth > MaxDepth)
					return RenderRect.Empty;

				depth++;
				var union = RenderRect.Empty;
				foreach (var child in element.Elements().Where(e => IsRendered(e.Name.LocalName)))
					union = Union(union, TransformedChildBounds(child, state));
				depth--;
				return union;
			}

			return RenderRect.Empty;
		}

		RenderRect TransformedChildBounds(XElement child, SvgState parentState)
		{
			var state = parentState.Derive(GetProperties(child), this);
			var box = GetBounds(child, state);
			var transform = ParseTransform(Attr(child, "transform"));
			return transform.IsIdentity || box.IsEmpty ? box : transform.MapRect(box);
		}

		static RenderRect Union(RenderRect a, RenderRect b)
		{
			if (a.IsEmpty)
				return b;
			if (b.IsEmpty)
				return a;
			return RenderRect.Union(a, b);
		}

		// --------------------------------------------------------------------------------------
		// Properties: presentation attributes < style sheet rules < style attribute
		// --------------------------------------------------------------------------------------

		public float ViewportWidth => viewportWidth;
		public float ViewportHeight => viewportHeight;
		public float Diagonal => ViewportDiagonal;

		Dictionary<string, string> GetProperties(XElement element)
		{
			if (propertyCache.TryGetValue(element, out var cached))
				return cached;

			var props = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (var attribute in element.Attributes().Where(a => a.Name.NamespaceName.Length == 0))
				props[attribute.Name.LocalName] = attribute.Value;

			foreach (var rule in rules.Where(r => r.Matches(element)))
			{
				foreach (var declaration in rule.Declarations)
					props[declaration.Key] = declaration.Value;
			}

			var style = Attr(element, "style");
			if (!string.IsNullOrWhiteSpace(style))
			{
				foreach (var declaration in Css.ParseDeclarations(style))
					props[declaration.Key] = declaration.Value;
			}

			propertyCache[element] = props;
			return props;
		}
	}

	// ------------------------------------------------------------------------------------------
	// Inherited state
	// ------------------------------------------------------------------------------------------

	sealed class SvgState
	{
		public string Fill = "black";
		public string Stroke = "none";
		public float FillOpacity = 1;
		public float StrokeOpacity = 1;
		public float StrokeWidth = 1;
		public RenderStrokeCap LineCap = RenderStrokeCap.Butt;
		public RenderStrokeJoin LineJoin = RenderStrokeJoin.Miter;
		public float MiterLimit = 4;
		public float[]? DashArray;
		public float DashOffset;
		public RenderPathFillType FillRule = RenderPathFillType.Winding;
		public RenderPathFillType ClipRule = RenderPathFillType.Winding;
		public bool Visible = true;
		public RenderColor Color = RenderColors.Black;
		public float FontSize = 16;
		public string FontFamily = "sans-serif";
		public int FontWeight = 400;
		public TypefaceSlant FontSlant = TypefaceSlant.Upright;
		public string TextAnchor = "start";

		public static SvgState CreateDefault() => new();

		SvgState Clone() => new()
		{
			Fill = Fill,
			Stroke = Stroke,
			FillOpacity = FillOpacity,
			StrokeOpacity = StrokeOpacity,
			StrokeWidth = StrokeWidth,
			LineCap = LineCap,
			LineJoin = LineJoin,
			MiterLimit = MiterLimit,
			DashArray = DashArray,
			DashOffset = DashOffset,
			FillRule = FillRule,
			ClipRule = ClipRule,
			Visible = Visible,
			Color = Color,
			FontSize = FontSize,
			FontFamily = FontFamily,
			FontWeight = FontWeight,
			FontSlant = FontSlant,
			TextAnchor = TextAnchor,
		};

		public SvgState Derive(Dictionary<string, string> props, SvgRenderer renderer)
		{
			var s = Clone();

			var color = Prop(props, "color");
			if (color is not null && SvgColors.TryParse(color, out var parsedColor))
				s.Color = parsedColor;

			var fontSize = Prop(props, "font-size");
			if (fontSize is not null)
				s.FontSize = ParseFontSize(fontSize, FontSize);

			var fill = Prop(props, "fill");
			if (fill is not null && IsValidPaint(fill))
				s.Fill = fill;

			var stroke = Prop(props, "stroke");
			if (stroke is not null && IsValidPaint(stroke))
				s.Stroke = stroke;

			s.FillOpacity = ParseOpacity(Prop(props, "fill-opacity"), FillOpacity);
			s.StrokeOpacity = ParseOpacity(Prop(props, "stroke-opacity"), StrokeOpacity);

			var strokeWidth = Prop(props, "stroke-width");
			if (strokeWidth is not null && TryParseLength(strokeWidth, renderer.Diagonal, s.FontSize, out var width) && width >= 0)
				s.StrokeWidth = width;

			s.LineCap = Prop(props, "stroke-linecap") switch
			{
				"butt" => RenderStrokeCap.Butt,
				"round" => RenderStrokeCap.Round,
				"square" => RenderStrokeCap.Square,
				_ => LineCap,
			};

			s.LineJoin = Prop(props, "stroke-linejoin") switch
			{
				"miter" or "miter-clip" or "arcs" => RenderStrokeJoin.Miter,
				"round" => RenderStrokeJoin.Round,
				"bevel" => RenderStrokeJoin.Bevel,
				_ => LineJoin,
			};

			if (TryParseFloat(Prop(props, "stroke-miterlimit"), out var miter) && miter >= 1)
				s.MiterLimit = miter;

			var dashArray = Prop(props, "stroke-dasharray");
			if (dashArray is not null)
				s.DashArray = ParseDashArray(dashArray, renderer.Diagonal, s.FontSize);

			var dashOffset = Prop(props, "stroke-dashoffset");
			if (dashOffset is not null && TryParseLength(dashOffset, renderer.Diagonal, s.FontSize, out var offset))
				s.DashOffset = offset;

			s.FillRule = ParseFillRule(Prop(props, "fill-rule"), FillRule);
			s.ClipRule = ParseFillRule(Prop(props, "clip-rule"), ClipRule);

			s.Visible = Prop(props, "visibility") switch
			{
				"hidden" or "collapse" => false,
				"visible" => true,
				_ => Visible,
			};

			var family = Prop(props, "font-family");
			if (family is not null)
				s.FontFamily = family;

			s.FontWeight = ParseFontWeight(Prop(props, "font-weight"), FontWeight);

			s.FontSlant = Prop(props, "font-style") switch
			{
				"italic" => TypefaceSlant.Italic,
				"oblique" => TypefaceSlant.Oblique,
				"normal" => TypefaceSlant.Upright,
				_ => FontSlant,
			};

			s.TextAnchor = Prop(props, "text-anchor") switch
			{
				"start" => "start",
				"middle" => "middle",
				"end" => "end",
				_ => TextAnchor,
			};

			// The font shorthand is common in style sheets; take its size and family best effort.
			var font = Prop(props, "font");
			if (font is not null)
				ApplyFontShorthand(s, font);

			return s;
		}

		static void ApplyFontShorthand(SvgState s, string font)
		{
			var tokens = font.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			var sizeIndex = Array.FindIndex(tokens, t => t.Length > 0 && (char.IsAsciiDigit(t[0]) || t[0] == '.'));
			var sizeText = sizeIndex >= 0 ? tokens[sizeIndex].Split('/')[0] : null;
			var size = Length(sizeText, s.FontSize, s.FontSize, -1);
			if (size <= 0)
				return;

			s.FontSize = size;
			s.FontWeight = tokens.Take(sizeIndex).Select(t => ParseFontWeight(t, -1)).Where(w => w > 0).DefaultIfEmpty(s.FontWeight).Last();
			if (tokens.Take(sizeIndex).Contains("italic"))
				s.FontSlant = TypefaceSlant.Italic;

			var family = string.Join(' ', tokens.Skip(sizeIndex + 1));
			if (family.Length > 0)
				s.FontFamily = family;
		}

		static bool IsValidPaint(string value)
		{
			var v = value.Trim();
			return v == "none"
				|| v.StartsWith("url(", StringComparison.OrdinalIgnoreCase)
				|| v.Equals("currentColor", StringComparison.OrdinalIgnoreCase)
				|| SvgColors.TryParse(v, out _);
		}

		static RenderPathFillType ParseFillRule(string? value, RenderPathFillType fallback) => value switch
		{
			"evenodd" => RenderPathFillType.EvenOdd,
			"nonzero" => RenderPathFillType.Winding,
			_ => fallback,
		};

		static float ParseFontSize(string value, float parentSize)
		{
			var keyword = value switch
			{
				"xx-small" => 9f,
				"x-small" => 10f,
				"small" => 13f,
				"medium" => 16f,
				"large" => 18f,
				"x-large" => 24f,
				"xx-large" => 32f,
				"xxx-large" => 48f,
				"smaller" => parentSize / 1.2f,
				"larger" => parentSize * 1.2f,
				_ => -1f,
			};
			if (keyword > 0)
				return keyword;

			return TryParseLength(value, parentSize, parentSize, out var size) && size > 0 ? size : parentSize;
		}

		static int ParseFontWeight(string? value, int parentWeight)
		{
			switch (value)
			{
				case null:
					return parentWeight;
				case "normal":
					return 400;
				case "bold":
					return 700;
				case "bolder":
					return Math.Min(900, Math.Max(parentWeight, 400) + 300);
				case "lighter":
					return Math.Max(100, parentWeight - 300);
			}

			return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var weight) && weight >= 1 && weight <= 1000
				? weight
				: parentWeight;
		}

		static float[]? ParseDashArray(string value, float diagonal, float fontSize)
		{
			if (value.Trim() == "none")
				return null;

			var parts = value.Split(new[] { ',', ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
			var lengths = new List<float>();
			var valid = parts.Length > 0;
			foreach (var part in parts)
			{
				var ok = TryParseLength(part, diagonal, fontSize, out var length) && length >= 0;
				valid &= ok;
				lengths.Add(length);
			}

			if (!valid || lengths.Sum() <= 0)
				return null;

			if (lengths.Count % 2 == 1)
				lengths.AddRange(lengths.ToList());

			return lengths.ToArray();
		}
	}

	// ------------------------------------------------------------------------------------------
	// CSS: a tiny subset (type, .class, #id, *, compound and descendant selectors)
	// ------------------------------------------------------------------------------------------

	sealed class CssCompound
	{
		public string? Tag;
		public string? Id;
		public List<string> Classes = new();

		public bool Matches(XElement element)
		{
			if (Tag is not null && Tag != "*" && element.Name.LocalName != Tag)
				return false;

			if (Id is not null && (string?)element.Attribute("id") != Id)
				return false;

			if (Classes.Count == 0)
				return true;

			var classAttribute = (string?)element.Attribute("class") ?? string.Empty;
			var classes = classAttribute.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
			return Classes.All(c => classes.Contains(c, StringComparer.Ordinal));
		}
	}

	sealed class CssRule
	{
		public List<CssCompound> Parts = new();
		public int Specificity;
		public int Order;
		public List<KeyValuePair<string, string>> Declarations = new();

		public bool Matches(XElement element)
		{
			if (Parts.Count == 0 || !Parts[^1].Matches(element))
				return false;

			var index = Parts.Count - 2;
			var ancestor = element.Parent;
			while (index >= 0 && ancestor is not null)
			{
				if (Parts[index].Matches(ancestor))
					index--;
				ancestor = ancestor.Parent;
			}
			return index < 0;
		}
	}

	static class Css
	{
		public static void Parse(string css, List<CssRule> rules)
		{
			var text = StripComments(css);
			var position = 0;
			var open = text.IndexOf('{', position);

			while (open >= 0)
			{
				var close = FindBlockEnd(text, open);
				var selectorText = text[position..open].Trim();
				var body = text[(open + 1)..Math.Max(open + 1, close)];

				// At-rules (@media, @font-face, @import...) are not supported and skipped whole.
				if (!selectorText.StartsWith('@'))
					AddRules(selectorText, body, rules);

				position = Math.Min(text.Length, close + 1);
				open = position < text.Length ? text.IndexOf('{', position) : -1;
			}
		}

		static void AddRules(string selectorText, string body, List<CssRule> rules)
		{
			var declarations = ParseDeclarations(body).ToList();
			if (declarations.Count == 0)
				return;

			var selectors = selectorText
				.Split(',', StringSplitOptions.RemoveEmptyEntries)
				.Select(s => ParseSelector(s.Trim()))
				.Where(s => s is not null)
				.Select(s => s!);

			foreach (var rule in selectors)
			{
				rule.Order = rules.Count;
				rule.Declarations = declarations;
				rules.Add(rule);
			}
		}

		static CssRule? ParseSelector(string selector)
		{
			if (selector.Length == 0)
				return null;

			var rule = new CssRule();
			var compounds = selector
				.Replace(">", " ")
				.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);

			foreach (var compoundText in compounds)
			{
				var compound = ParseCompound(compoundText);
				if (compound is null)
					return null;

				rule.Parts.Add(compound);
				rule.Specificity += (compound.Id is null ? 0 : 10000)
					+ compound.Classes.Count * 100
					+ (compound.Tag is null || compound.Tag == "*" ? 0 : 1);
			}

			return rule.Parts.Count == 0 ? null : rule;
		}

		static CssCompound? ParseCompound(string text)
		{
			var compound = new CssCompound();
			var i = 0;
			while (i < text.Length)
			{
				var c = text[i];
				if (c == '[' || c == ':' || c == '+' || c == '~')
					return null;

				var kind = c == '.' || c == '#' ? c : '\0';
				var start = kind == '\0' ? i : i + 1;
				var end = start;
				while (end < text.Length && text[end] != '.' && text[end] != '#' && text[end] != '[' && text[end] != ':')
					end++;

				var token = text[start..end];
				if (token.Length == 0)
					return null;

				if (kind == '.')
					compound.Classes.Add(token);
				else if (kind == '#')
					compound.Id = token;
				else
					compound.Tag = token;

				i = end;
			}
			return compound;
		}

		public static IEnumerable<KeyValuePair<string, string>> ParseDeclarations(string body)
		{
			return body
				.Split(';', StringSplitOptions.RemoveEmptyEntries)
				.Select(d => d.Split(':', 2))
				.Where(p => p.Length == 2)
				.Select(p => new KeyValuePair<string, string>(p[0].Trim().ToLowerInvariant(), CleanValue(p[1])))
				.Where(p => p.Key.Length > 0 && p.Value.Length > 0);
		}

		static string CleanValue(string value)
		{
			var v = value.Trim();
			var important = v.IndexOf("!important", StringComparison.OrdinalIgnoreCase);
			return important >= 0 ? v[..important].Trim() : v;
		}

		static int FindBlockEnd(string text, int open)
		{
			var level = 0;
			for (var i = open; i < text.Length; i++)
			{
				if (text[i] == '{')
					level++;
				else if (text[i] == '}')
					level--;

				if (level == 0)
					return i;
			}
			return text.Length;
		}

		static string StripComments(string css)
		{
			var builder = new StringBuilder(css.Length);
			var i = 0;
			while (i < css.Length)
			{
				var isCommentStart = css[i] == '/' && i + 1 < css.Length && css[i + 1] == '*';
				if (isCommentStart)
				{
					var end = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
					i = end < 0 ? css.Length : end + 2;
				}
				else
				{
					builder.Append(css[i]);
					i++;
				}
			}
			return builder.ToString();
		}
	}

	// ------------------------------------------------------------------------------------------
	// Colours
	// ------------------------------------------------------------------------------------------

	static class SvgColors
	{
		public static bool TryParse(string? text, out RenderColor color)
		{
			color = RenderColors.Black;
			if (string.IsNullOrWhiteSpace(text))
				return false;

			var value = text.Trim();
			if (value[0] == '#')
				return TryParseHex(value.AsSpan(1), out color);

			var paren = value.IndexOf('(');
			if (paren > 0 && value.EndsWith(')'))
			{
				var function = value[..paren].Trim().ToLowerInvariant();
				var args = value[(paren + 1)..^1];
				return function switch
				{
					"rgb" or "rgba" => TryParseRgb(args, out color),
					"hsl" or "hsla" => TryParseHsl(args, out color),
					_ => false,
				};
			}

			if (Named.TryGetValue(value, out var rgb))
			{
				color = value.Equals("transparent", StringComparison.OrdinalIgnoreCase)
					? RenderColors.Transparent
					: new RenderColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
				return true;
			}

			return false;
		}

		static bool TryParseHex(ReadOnlySpan<char> hex, out RenderColor color)
		{
			color = RenderColors.Black;
			var digits = new int[hex.Length];
			for (var i = 0; i < hex.Length; i++)
			{
				digits[i] = HexValue(hex[i]);
				if (digits[i] < 0)
					return false;
			}

			switch (hex.Length)
			{
				case 3:
				case 4:
				{
					var a = hex.Length == 4 ? digits[3] * 17 : 255;
					color = new RenderColor((byte)(digits[0] * 17), (byte)(digits[1] * 17), (byte)(digits[2] * 17), (byte)a);
					return true;
				}
				case 6:
				case 8:
				{
					var a = hex.Length == 8 ? digits[6] * 16 + digits[7] : 255;
					color = new RenderColor(
						(byte)(digits[0] * 16 + digits[1]),
						(byte)(digits[2] * 16 + digits[3]),
						(byte)(digits[4] * 16 + digits[5]),
						(byte)a);
					return true;
				}
				default:
					return false;
			}
		}

		static int HexValue(char c) => c switch
		{
			>= '0' and <= '9' => c - '0',
			>= 'a' and <= 'f' => c - 'a' + 10,
			>= 'A' and <= 'F' => c - 'A' + 10,
			_ => -1,
		};

		static string[] SplitArgs(string args)
			=> args.Split(new[] { ',', ' ', '/', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);

		static bool TryParseRgb(string args, out RenderColor color)
		{
			color = RenderColors.Black;
			var parts = SplitArgs(args);
			if (parts.Length < 3 || parts.Length > 4)
				return false;

			var ok = TryChannel(parts[0], out var r) & TryChannel(parts[1], out var g) & TryChannel(parts[2], out var b);
			var a = 1f;
			if (parts.Length == 4)
				ok &= TryAlpha(parts[3], out a);

			if (!ok)
				return false;

			color = new RenderColor(r, g, b, ToByte(a));
			return true;
		}

		static bool TryParseHsl(string args, out RenderColor color)
		{
			color = RenderColors.Black;
			var parts = SplitArgs(args);
			if (parts.Length < 3 || parts.Length > 4)
				return false;

			var ok = TryHue(parts[0], out var h) & TryPercent(parts[1], out var s) & TryPercent(parts[2], out var l);
			var a = 1f;
			if (parts.Length == 4)
				ok &= TryAlpha(parts[3], out a);

			if (!ok)
				return false;

			s = Math.Clamp(s, 0, 1);
			l = Math.Clamp(l, 0, 1);
			h = ((h % 360) + 360) % 360 / 360f;

			var q = l < 0.5f ? l * (1 + s) : l + s - l * s;
			var p = 2 * l - q;
			var r = HueToRgb(p, q, h + 1f / 3);
			var g = HueToRgb(p, q, h);
			var b = HueToRgb(p, q, h - 1f / 3);
			color = new RenderColor(ToByte(r), ToByte(g), ToByte(b), ToByte(a));
			return true;
		}

		static float HueToRgb(float p, float q, float t)
		{
			if (t < 0)
				t += 1;
			if (t > 1)
				t -= 1;
			if (t < 1f / 6)
				return p + (q - p) * 6 * t;
			if (t < 1f / 2)
				return q;
			if (t < 2f / 3)
				return p + (q - p) * (2f / 3 - t) * 6;
			return p;
		}

		static bool TryChannel(string text, out byte value)
		{
			value = 0;
			var isPercent = text.EndsWith('%');
			if (!TryParseFloat(isPercent ? text[..^1] : text, out var number))
				return false;

			var scaled = isPercent ? number * 255f / 100f : number;
			value = (byte)Math.Clamp(MathF.Round(scaled), 0, 255);
			return true;
		}

		static bool TryAlpha(string text, out float value)
		{
			var isPercent = text.EndsWith('%');
			var ok = TryParseFloat(isPercent ? text[..^1] : text, out value);
			if (isPercent)
				value /= 100f;
			value = Math.Clamp(value, 0, 1);
			return ok;
		}

		static bool TryPercent(string text, out float value)
		{
			var ok = TryParseFloat(text.TrimEnd('%'), out value);
			value /= 100f;
			return ok;
		}

		static bool TryHue(string text, out float degrees)
		{
			var t = text.ToLowerInvariant();
			var (number, factor) = t switch
			{
				_ when t.EndsWith("deg") => (t[..^3], 1f),
				_ when t.EndsWith("grad") => (t[..^4], 0.9f),
				_ when t.EndsWith("rad") => (t[..^3], 180f / MathF.PI),
				_ when t.EndsWith("turn") => (t[..^4], 360f),
				_ => (t, 1f),
			};
			var ok = TryParseFloat(number, out degrees);
			degrees *= factor;
			return ok;
		}

		static readonly Dictionary<string, uint> Named = new(StringComparer.OrdinalIgnoreCase)
		{
			["aliceblue"] = 0xF0F8FF, ["antiquewhite"] = 0xFAEBD7, ["aqua"] = 0x00FFFF, ["aquamarine"] = 0x7FFFD4,
			["azure"] = 0xF0FFFF, ["beige"] = 0xF5F5DC, ["bisque"] = 0xFFE4C4, ["black"] = 0x000000,
			["blanchedalmond"] = 0xFFEBCD, ["blue"] = 0x0000FF, ["blueviolet"] = 0x8A2BE2, ["brown"] = 0xA52A2A,
			["burlywood"] = 0xDEB887, ["cadetblue"] = 0x5F9EA0, ["chartreuse"] = 0x7FFF00, ["chocolate"] = 0xD2691E,
			["coral"] = 0xFF7F50, ["cornflowerblue"] = 0x6495ED, ["cornsilk"] = 0xFFF8DC, ["crimson"] = 0xDC143C,
			["cyan"] = 0x00FFFF, ["darkblue"] = 0x00008B, ["darkcyan"] = 0x008B8B, ["darkgoldenrod"] = 0xB8860B,
			["darkgray"] = 0xA9A9A9, ["darkgreen"] = 0x006400, ["darkgrey"] = 0xA9A9A9, ["darkkhaki"] = 0xBDB76B,
			["darkmagenta"] = 0x8B008B, ["darkolivegreen"] = 0x556B2F, ["darkorange"] = 0xFF8C00, ["darkorchid"] = 0x9932CC,
			["darkred"] = 0x8B0000, ["darksalmon"] = 0xE9967A, ["darkseagreen"] = 0x8FBC8F, ["darkslateblue"] = 0x483D8B,
			["darkslategray"] = 0x2F4F4F, ["darkslategrey"] = 0x2F4F4F, ["darkturquoise"] = 0x00CED1, ["darkviolet"] = 0x9400D3,
			["deeppink"] = 0xFF1493, ["deepskyblue"] = 0x00BFFF, ["dimgray"] = 0x696969, ["dimgrey"] = 0x696969,
			["dodgerblue"] = 0x1E90FF, ["firebrick"] = 0xB22222, ["floralwhite"] = 0xFFFAF0, ["forestgreen"] = 0x228B22,
			["fuchsia"] = 0xFF00FF, ["gainsboro"] = 0xDCDCDC, ["ghostwhite"] = 0xF8F8FF, ["gold"] = 0xFFD700,
			["goldenrod"] = 0xDAA520, ["gray"] = 0x808080, ["grey"] = 0x808080, ["green"] = 0x008000,
			["greenyellow"] = 0xADFF2F, ["honeydew"] = 0xF0FFF0, ["hotpink"] = 0xFF69B4, ["indianred"] = 0xCD5C5C,
			["indigo"] = 0x4B0082, ["ivory"] = 0xFFFFF0, ["khaki"] = 0xF0E68C, ["lavender"] = 0xE6E6FA,
			["lavenderblush"] = 0xFFF0F5, ["lawngreen"] = 0x7CFC00, ["lemonchiffon"] = 0xFFFACD, ["lightblue"] = 0xADD8E6,
			["lightcoral"] = 0xF08080, ["lightcyan"] = 0xE0FFFF, ["lightgoldenrodyellow"] = 0xFAFAD2, ["lightgray"] = 0xD3D3D3,
			["lightgreen"] = 0x90EE90, ["lightgrey"] = 0xD3D3D3, ["lightpink"] = 0xFFB6C1, ["lightsalmon"] = 0xFFA07A,
			["lightseagreen"] = 0x20B2AA, ["lightskyblue"] = 0x87CEFA, ["lightslategray"] = 0x778899, ["lightslategrey"] = 0x778899,
			["lightsteelblue"] = 0xB0C4DE, ["lightyellow"] = 0xFFFFE0, ["lime"] = 0x00FF00, ["limegreen"] = 0x32CD32,
			["linen"] = 0xFAF0E6, ["magenta"] = 0xFF00FF, ["maroon"] = 0x800000, ["mediumaquamarine"] = 0x66CDAA,
			["mediumblue"] = 0x0000CD, ["mediumorchid"] = 0xBA55D3, ["mediumpurple"] = 0x9370DB, ["mediumseagreen"] = 0x3CB371,
			["mediumslateblue"] = 0x7B68EE, ["mediumspringgreen"] = 0x00FA9A, ["mediumturquoise"] = 0x48D1CC, ["mediumvioletred"] = 0xC71585,
			["midnightblue"] = 0x191970, ["mintcream"] = 0xF5FFFA, ["mistyrose"] = 0xFFE4E1, ["moccasin"] = 0xFFE4B5,
			["navajowhite"] = 0xFFDEAD, ["navy"] = 0x000080, ["oldlace"] = 0xFDF5E6, ["olive"] = 0x808000,
			["olivedrab"] = 0x6B8E23, ["orange"] = 0xFFA500, ["orangered"] = 0xFF4500, ["orchid"] = 0xDA70D6,
			["palegoldenrod"] = 0xEEE8AA, ["palegreen"] = 0x98FB98, ["paleturquoise"] = 0xAFEEEE, ["palevioletred"] = 0xDB7093,
			["papayawhip"] = 0xFFEFD5, ["peachpuff"] = 0xFFDAB9, ["peru"] = 0xCD853F, ["pink"] = 0xFFC0CB,
			["plum"] = 0xDDA0DD, ["powderblue"] = 0xB0E0E6, ["purple"] = 0x800080, ["rebeccapurple"] = 0x663399,
			["red"] = 0xFF0000, ["rosybrown"] = 0xBC8F8F, ["royalblue"] = 0x4169E1, ["saddlebrown"] = 0x8B4513,
			["salmon"] = 0xFA8072, ["sandybrown"] = 0xF4A460, ["seagreen"] = 0x2E8B57, ["seashell"] = 0xFFF5EE,
			["sienna"] = 0xA0522D, ["silver"] = 0xC0C0C0, ["skyblue"] = 0x87CEEB, ["slateblue"] = 0x6A5ACD,
			["slategray"] = 0x708090, ["slategrey"] = 0x708090, ["snow"] = 0xFFFAFA, ["springgreen"] = 0x00FF7F,
			["steelblue"] = 0x4682B4, ["tan"] = 0xD2B48C, ["teal"] = 0x008080, ["thistle"] = 0xD8BFD8,
			["tomato"] = 0xFF6347, ["turquoise"] = 0x40E0D0, ["violet"] = 0xEE82EE, ["wheat"] = 0xF5DEB3,
			["white"] = 0xFFFFFF, ["whitesmoke"] = 0xF5F5F5, ["yellow"] = 0xFFFF00, ["yellowgreen"] = 0x9ACD32,
			["transparent"] = 0x000000,
		};
	}

	// ------------------------------------------------------------------------------------------
	// Shared parsing helpers
	// ------------------------------------------------------------------------------------------

	static string? Attr(XElement element, string name) => (string?)element.Attribute(name);

	// A property value, or null when absent, empty or "inherit" (which just keeps the parent's value).
	static string? Prop(Dictionary<string, string> props, string name)
	{
		if (!props.TryGetValue(name, out var value))
			return null;

		var trimmed = value.Trim();
		return trimmed.Length == 0 || trimmed == "inherit" ? null : trimmed;
	}

	static byte ToByte(float unit) => (byte)Math.Clamp(MathF.Round(unit * 255f), 0, 255);

	static float ParseOpacity(string? text, float fallback)
	{
		if (string.IsNullOrWhiteSpace(text))
			return fallback;

		var trimmed = text.Trim();
		var isPercent = trimmed.EndsWith('%');
		if (!TryParseFloat(isPercent ? trimmed[..^1] : trimmed, out var value))
			return fallback;

		return Math.Clamp(isPercent ? value / 100f : value, 0f, 1f);
	}

	static bool TryParseFloat(string? text, out float value)
	{
		value = 0;
		if (string.IsNullOrWhiteSpace(text))
			return false;

		return float.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
	}

	static float Length(string? text, float percentBase, float fontSize, float fallback)
		=> TryParseLength(text, percentBase, fontSize, out var value) ? value : fallback;

	static bool TryParseLength(string? text, float percentBase, float fontSize, out float value)
	{
		value = 0;
		if (string.IsNullOrWhiteSpace(text))
			return false;

		var t = text.Trim();
		var (number, factor) = t switch
		{
			_ when t.EndsWith('%') => (t[..^1], percentBase / 100f),
			_ when t.EndsWith("px", StringComparison.OrdinalIgnoreCase) => (t[..^2], 1f),
			_ when t.EndsWith("pt", StringComparison.OrdinalIgnoreCase) => (t[..^2], 4f / 3f),
			_ when t.EndsWith("pc", StringComparison.OrdinalIgnoreCase) => (t[..^2], 16f),
			_ when t.EndsWith("mm", StringComparison.OrdinalIgnoreCase) => (t[..^2], 96f / 25.4f),
			_ when t.EndsWith("cm", StringComparison.OrdinalIgnoreCase) => (t[..^2], 96f / 2.54f),
			_ when t.EndsWith("in", StringComparison.OrdinalIgnoreCase) => (t[..^2], 96f),
			_ when t.EndsWith("rem", StringComparison.OrdinalIgnoreCase) => (t[..^3], 16f),
			_ when t.EndsWith("em", StringComparison.OrdinalIgnoreCase) => (t[..^2], fontSize),
			_ when t.EndsWith("ex", StringComparison.OrdinalIgnoreCase) => (t[..^2], fontSize / 2f),
			_ => (t, 1f),
		};

		if (!TryParseFloat(number, out var parsed))
			return false;

		value = parsed * factor;
		return true;
	}

	static List<float> ParseNumbers(string? text)
	{
		var numbers = new List<float>();
		if (string.IsNullOrEmpty(text))
			return numbers;

		var index = 0;
		while (TryReadNumber(text, ref index, out var value))
			numbers.Add(value);
		return numbers;
	}

	static bool TryReadNumber(string s, ref int i, out float value)
	{
		value = 0;
		while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == ','))
			i++;

		var start = i;
		if (i < s.Length && (s[i] == '+' || s[i] == '-'))
			i++;

		var digits = 0;
		while (i < s.Length && char.IsAsciiDigit(s[i]))
		{
			i++;
			digits++;
		}

		if (i < s.Length && s[i] == '.')
		{
			i++;
			while (i < s.Length && char.IsAsciiDigit(s[i]))
			{
				i++;
				digits++;
			}
		}

		if (digits == 0)
		{
			i = start;
			return false;
		}

		if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
		{
			var exponentStart = i;
			i++;
			if (i < s.Length && (s[i] == '+' || s[i] == '-'))
				i++;

			var exponentDigits = 0;
			while (i < s.Length && char.IsAsciiDigit(s[i]))
			{
				i++;
				exponentDigits++;
			}

			if (exponentDigits == 0)
				i = exponentStart;
		}

		return float.TryParse(s.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
			&& float.IsFinite(value);
	}

	static RenderRect? ParseViewBox(string? text)
	{
		var numbers = ParseNumbers(text);
		if (numbers.Count != 4 || numbers[2] <= 0 || numbers[3] <= 0)
			return null;

		return RenderRect.Create(numbers[0], numbers[1], numbers[2], numbers[3]);
	}

	static RenderMatrix ViewBoxTransform(RenderRect viewBox, float width, float height, string? preserveAspectRatio)
	{
		if (viewBox.Width <= 0 || viewBox.Height <= 0 || width <= 0 || height <= 0)
			return RenderMatrix.Identity;

		var tokens = (preserveAspectRatio ?? string.Empty)
			.Split(new[] { ' ', ',', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
			.Where(t => t != "defer")
			.ToArray();
		var align = tokens.Length > 0 ? tokens[0] : "xMidYMid";
		var slice = tokens.Length > 1 && tokens[1] == "slice";

		var sx = width / viewBox.Width;
		var sy = height / viewBox.Height;

		if (align == "none")
			return RenderMatrix.CreateScaleTranslation(sx, sy, -viewBox.Left * sx, -viewBox.Top * sy);

		var scale = slice ? Math.Max(sx, sy) : Math.Min(sx, sy);
		var tx = -viewBox.Left * scale;
		var ty = -viewBox.Top * scale;
		var dx = width - viewBox.Width * scale;
		var dy = height - viewBox.Height * scale;

		if (align.Contains("xMid", StringComparison.Ordinal))
			tx += dx / 2;
		else if (align.Contains("xMax", StringComparison.Ordinal))
			tx += dx;

		if (align.Contains("YMid", StringComparison.Ordinal))
			ty += dy / 2;
		else if (align.Contains("YMax", StringComparison.Ordinal))
			ty += dy;

		return RenderMatrix.CreateScaleTranslation(scale, scale, tx, ty);
	}

	static RenderMatrix ParseTransform(string? text)
	{
		var matrix = RenderMatrix.Identity;
		if (string.IsNullOrWhiteSpace(text))
			return matrix;

		var i = 0;
		var open = text.IndexOf('(');
		while (open > i)
		{
			var close = text.IndexOf(')', open);
			if (close < 0)
				return matrix;

			var name = text[i..open].Trim().Trim(',').Trim();
			var args = ParseNumbers(text[(open + 1)..close]);
			matrix = matrix.PreConcat(CreateTransform(name, args));

			i = close + 1;
			open = i < text.Length ? text.IndexOf('(', i) : -1;
		}

		return matrix;
	}

	static RenderMatrix CreateTransform(string name, List<float> a)
	{
		switch (name)
		{
			case "matrix" when a.Count >= 6:
				return new RenderMatrix(a[0], a[2], a[4], a[1], a[3], a[5], 0, 0, 1);
			case "translate" when a.Count >= 1:
				return RenderMatrix.CreateTranslation(a[0], a.Count >= 2 ? a[1] : 0);
			case "scale" when a.Count >= 1:
				return RenderMatrix.CreateScale(a[0], a.Count >= 2 ? a[1] : a[0]);
			case "rotate" when a.Count >= 3:
				return RenderMatrix.CreateRotationDegrees(a[0], a[1], a[2]);
			case "rotate" when a.Count >= 1:
				return RenderMatrix.CreateRotationDegrees(a[0]);
			case "skewX" when a.Count >= 1:
				return RenderMatrix.CreateSkew(MathF.Tan(a[0] * MathF.PI / 180f), 0);
			case "skewY" when a.Count >= 1:
				return RenderMatrix.CreateSkew(0, MathF.Tan(a[0] * MathF.PI / 180f));
			default:
				return RenderMatrix.Identity;
		}
	}
}
