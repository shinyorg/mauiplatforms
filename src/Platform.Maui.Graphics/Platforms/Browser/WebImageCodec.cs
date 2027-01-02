using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.Maui.Platform.MauiGraphics.Web.Interop;

namespace Microsoft.Maui.Platform.MauiGraphics.Web;

/// <summary>
/// Images decoded by the browser (createImageBitmap: PNG, JPEG, GIF, WebP, AVIF... with EXIF orientation applied),
/// which only decodes asynchronously: <see cref="Decode"/> returns null and the backend uses <see cref="DecodeAsync"/>.
/// PNGs are encoded by the backend itself.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed class WebImageCodec : IMgImageCodec
{
	public RenderBitmap? Decode(ReadOnlySpan<byte> data, bool applyOrientation, out int orientation)
	{
		orientation = 1;
		return null;
	}

	public async Task<RenderBitmap?> DecodeAsync(byte[] data)
	{
		using var result = await MgWebJs.DecodeImage(data);
		if (result is null)
			return null;
		var width = result.GetPropertyAsInt32("width");
		var height = result.GetPropertyAsInt32("height");
		var pixels = result.GetPropertyAsByteArray("data");
		if (pixels is null || width <= 0 || height <= 0 || pixels.Length < width * height * 4)
			return null;
		RenderBitmap.Premultiply(pixels);
		return new RenderBitmap(width, height, pixels);
	}

	public byte[]? Encode(RenderBitmap bitmap, RenderImageFormat format, int quality) => format == RenderImageFormat.Png ? bitmap.EncodePng() : null;
}
