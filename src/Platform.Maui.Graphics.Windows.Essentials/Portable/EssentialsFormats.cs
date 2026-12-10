using System.Globalization;
using System.Security;
using System.Text;
using Microsoft.Maui.Devices.Sensors;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>
/// The platform-neutral pieces of the Win32 Essentials: report intervals, common file dialog filters and results,
/// content types by extension and SAPI speech markup. Kept apart from the Win32 calls so they are unit tested on any OS.
/// </summary>
static class EssentialsFormats
{
	/// <summary>The report interval in milliseconds for a sensor speed, as .NET MAUI's Windows sensors use.</summary>
	public static uint ReportInterval(SensorSpeed speed) => speed switch
	{
		SensorSpeed.Fastest => 5,
		SensorSpeed.Game => 20,
		SensorSpeed.UI => 60,
		_ => 200,
	};

	/// <summary>The compass's report interval in milliseconds (.NET MAUI's Windows compass has its own table).</summary>
	public static uint CompassReportInterval(SensorSpeed speed) => speed switch
	{
		SensorSpeed.Fastest => 8,
		SensorSpeed.Game => 22,
		_ => 33,
	};

	/// <summary>Whether readings at this speed are raised on the UI thread (as on .NET MAUI's platforms).</summary>
	public static bool RaisesOnUiThread(SensorSpeed speed) => speed is SensorSpeed.Default or SensorSpeed.UI;

	public static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".heif", ".tif", ".tiff", ".ico"];

	public static readonly string[] VideoExtensions = [".mp4", ".m4v", ".mov", ".avi", ".wmv", ".mkv", ".webm", ".3gp", ".3g2", ".mpg", ".mpeg"];

	/// <summary>
	/// A GetOpenFileName filter ("label\0*.a;*.b\0...\0\0") from file types as apps give them on Windows (".jpg",
	/// "jpg", "*.jpg"), or MIME types where they mean images or video; null when there's nothing to filter by.
	/// </summary>
	public static string? DialogFilter(string label, IEnumerable<string>? types)
	{
		var patterns = (types ?? [])
			.Select(t => t?.Trim() ?? string.Empty)
			.Where(t => t.Length > 0)
			.SelectMany(Patterns)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
		if (patterns.Count == 0)
			return null;
		var joined = string.Join(";", patterns);
		return $"{label} ({joined})\0{joined}\0All files (*.*)\0*.*\0\0";
	}

	static IEnumerable<string> Patterns(string type)
	{
		if (type.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
			return type.EndsWith("/*", StringComparison.Ordinal) ? ImageExtensions.Select(e => "*" + e) : Extension(type);
		if (type.StartsWith("video/", StringComparison.OrdinalIgnoreCase))
			return type.EndsWith("/*", StringComparison.Ordinal) ? VideoExtensions.Select(e => "*" + e) : Extension(type);
		if (type.Contains('/'))
			return [];
		if (type.StartsWith("*.", StringComparison.Ordinal))
			return [type];
		return [type.StartsWith('.') ? "*" + type : "*." + type];
	}

	// "image/png" → "*.png"; "video/quicktime" → "*.mov".
	static IEnumerable<string> Extension(string mime)
	{
		var subtype = mime[(mime.IndexOf('/') + 1)..].ToLowerInvariant();
		return subtype switch
		{
			"jpeg" => ["*.jpg", "*.jpeg"],
			"quicktime" => ["*.mov"],
			"x-msvideo" => ["*.avi"],
			"x-ms-wmv" => ["*.wmv"],
			"x-matroska" => ["*.mkv"],
			_ => ["*." + subtype],
		};
	}

	/// <summary>
	/// The paths a GetOpenFileName buffer holds: one full path, or (multiple selection) the folder followed by the file
	/// names, each ended by a NUL and the list by a second NUL.
	/// </summary>
	public static List<string> DialogResult(ReadOnlySpan<char> buffer)
	{
		var parts = new List<string>();
		var start = 0;
		var end = buffer.IndexOf('\0');
		while (end > 0)
		{
			parts.Add(buffer.Slice(start, end).ToString());
			start += end + 1;
			end = start < buffer.Length ? buffer[start..].IndexOf('\0') : -1;
		}
		if (parts.Count <= 1)
			return parts;
		var folder = parts[0];
		return parts.Skip(1).Select(name => Path.Combine(folder, name)).ToList();
	}

	/// <summary>The MIME type for a file extension (".png"), for the files this host's pickers return.</summary>
	public static string? ContentType(string extension) => extension.ToLowerInvariant() switch
	{
		".jpg" or ".jpeg" => "image/jpeg",
		".png" => "image/png",
		".gif" => "image/gif",
		".bmp" => "image/bmp",
		".webp" => "image/webp",
		".heic" => "image/heic",
		".heif" => "image/heif",
		".tif" or ".tiff" => "image/tiff",
		".ico" => "image/x-icon",
		".svg" => "image/svg+xml",
		".mp4" => "video/mp4",
		".m4v" => "video/x-m4v",
		".mov" => "video/quicktime",
		".avi" => "video/x-msvideo",
		".wmv" => "video/x-ms-wmv",
		".mkv" => "video/x-matroska",
		".webm" => "video/webm",
		".3gp" => "video/3gpp",
		".3g2" => "video/3gpp2",
		".mpg" or ".mpeg" => "video/mpeg",
		".mp3" => "audio/mpeg",
		".wav" => "audio/wav",
		".pdf" => "application/pdf",
		".txt" => "text/plain",
		".json" => "application/json",
		".xml" => "application/xml",
		".zip" => "application/zip",
		_ => null,
	};

	/// <summary>
	/// SAPI 5 markup for <paramref name="text"/> with .NET MAUI's speech options: pitch 0–2 (1 normal) and rate 0.1–2
	/// (1 normal) as SAPI's -10..10 steps, volume 0–1 as 0–100, and the voice by name when one is given.
	/// </summary>
	public static string SpeechMarkup(string text, string? voiceName, float? pitch, float? rate, float? volume)
	{
		var markup = new StringBuilder();
		var closers = new Stack<string>();
		if (!string.IsNullOrEmpty(voiceName))
		{
			markup.Append("<voice required=\"Name=").Append(SecurityElement.Escape(voiceName)).Append("\">");
			closers.Push("</voice>");
		}
		if (volume is { } v)
		{
			markup.Append(CultureInfo.InvariantCulture, $"<volume level=\"{Math.Clamp((int)Math.Round(v * 100), 0, 100)}\">");
			closers.Push("</volume>");
		}
		if (rate is { } r)
		{
			markup.Append(CultureInfo.InvariantCulture, $"<rate absspeed=\"{Steps(r, 0.1f, 2f)}\">");
			closers.Push("</rate>");
		}
		if (pitch is { } p)
		{
			markup.Append(CultureInfo.InvariantCulture, $"<pitch absmiddle=\"{Steps(p, 0f, 2f)}\">");
			closers.Push("</pitch>");
		}
		markup.Append(SecurityElement.Escape(text));
		while (closers.Count > 0)
			markup.Append(closers.Pop());
		return markup.ToString();

		// 1 is SAPI's 0; the range's ends are -10 and 10.
		static int Steps(float value, float min, float max)
		{
			var clamped = Math.Clamp(value, min, max);
			var steps = clamped < 1 ? (clamped - 1) / (1 - min) * 10 : (clamped - 1) / (max - 1) * 10;
			return Math.Clamp((int)Math.Round(steps), -10, 10);
		}
	}

	/// <summary>A SAPI voice's language attribute (hex LCIDs, "409;9") as a culture.</summary>
	public static CultureInfo? VoiceCulture(string? languages)
	{
		var first = languages?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
		if (first is null || !int.TryParse(first, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var lcid))
			return null;
		try
		{
			return CultureInfo.GetCultureInfo(lcid);
		}
		catch (CultureNotFoundException)
		{
			return null;
		}
	}

	/// <summary>A Windows.Foundation.DateTime (100 ns ticks since 1601, UTC) as a DateTimeOffset.</summary>
	public static DateTimeOffset FromWindowsTime(long universalTime)
		=> universalTime <= 0 ? DateTimeOffset.UtcNow : new DateTimeOffset(DateTime.FromFileTimeUtc(universalTime));
}
