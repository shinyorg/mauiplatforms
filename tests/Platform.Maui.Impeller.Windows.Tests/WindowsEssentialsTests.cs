using System.Globalization;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Essentials.Impeller.Windows;

namespace Platform.Maui.Impeller.Windows.Tests;

public class WindowsEssentialsTests
{
	[Theory]
	[InlineData(SensorSpeed.Fastest, 5u)]
	[InlineData(SensorSpeed.Game, 20u)]
	[InlineData(SensorSpeed.UI, 60u)]
	[InlineData(SensorSpeed.Default, 200u)]
	public void ReportIntervalsMatchMaui(SensorSpeed speed, uint expected) => Assert.Equal(expected, EssentialsFormats.ReportInterval(speed));

	[Theory]
	[InlineData(SensorSpeed.Fastest, 8u)]
	[InlineData(SensorSpeed.Game, 22u)]
	[InlineData(SensorSpeed.UI, 33u)]
	[InlineData(SensorSpeed.Default, 33u)]
	public void CompassHasItsOwnIntervals(SensorSpeed speed, uint expected) => Assert.Equal(expected, EssentialsFormats.CompassReportInterval(speed));

	[Fact]
	public void OnlyDefaultAndUiSpeedsRaiseOnTheUiThread()
	{
		Assert.True(EssentialsFormats.RaisesOnUiThread(SensorSpeed.Default));
		Assert.True(EssentialsFormats.RaisesOnUiThread(SensorSpeed.UI));
		Assert.False(EssentialsFormats.RaisesOnUiThread(SensorSpeed.Game));
		Assert.False(EssentialsFormats.RaisesOnUiThread(SensorSpeed.Fastest));
	}

	[Fact]
	public void FilterTakesExtensionsInAnySpelling()
	{
		var filter = EssentialsFormats.DialogFilter("Files", [".pdf", "txt", "*.md", " .PDF "]);
		Assert.Equal("Files (*.pdf;*.txt;*.md)\0*.pdf;*.txt;*.md\0All files (*.*)\0*.*\0\0", filter);
	}

	[Fact]
	public void FilterMapsImageAndVideoMimeTypes()
	{
		var filter = EssentialsFormats.DialogFilter("Media", ["image/png", "image/jpeg", "video/quicktime", "application/pdf"])!;
		var patterns = filter.Split('\0')[1];
		Assert.Equal("*.png;*.jpg;*.jpeg;*.mov", patterns);

		var all = EssentialsFormats.DialogFilter("Images", ["image/*"])!.Split('\0')[1].Split(';');
		Assert.Contains("*.heic", all);
		Assert.Contains("*.webp", all);
	}

	[Fact]
	public void NoFilterWithoutUsableTypes()
	{
		Assert.Null(EssentialsFormats.DialogFilter("Files", null));
		Assert.Null(EssentialsFormats.DialogFilter("Files", ["", "  ", "application/pdf"]));
	}

	[Fact]
	public void DialogResultHoldsOnePath()
	{
		var paths = EssentialsFormats.DialogResult("C:\\Photos\\cat.jpg\0\0\0\0".AsSpan());
		Assert.Equal(["C:\\Photos\\cat.jpg"], paths);
	}

	[Fact]
	public void DialogResultHoldsAFolderAndNames()
	{
		var paths = EssentialsFormats.DialogResult("C:\\Photos\0cat.jpg\0dog.png\0\0\0".AsSpan());
		Assert.Equal([Path.Combine("C:\\Photos", "cat.jpg"), Path.Combine("C:\\Photos", "dog.png")], paths);
	}

	[Fact]
	public void CancelledDialogHasNoPaths() => Assert.Empty(EssentialsFormats.DialogResult(new char[16]));

	[Theory]
	[InlineData(".JPG", "image/jpeg")]
	[InlineData(".heic", "image/heic")]
	[InlineData(".mov", "video/quicktime")]
	[InlineData(".pdf", "application/pdf")]
	[InlineData(".unknown", null)]
	public void ContentTypes(string extension, string? expected) => Assert.Equal(expected, EssentialsFormats.ContentType(extension));

	[Fact]
	public void PlainSpeechIsEscapedText()
		=> Assert.Equal("Fish &amp; chips &lt;now&gt;", EssentialsFormats.SpeechMarkup("Fish & chips <now>", null, null, null, null));

	[Fact]
	public void SpeechOptionsBecomeSapiMarkup()
	{
		var markup = EssentialsFormats.SpeechMarkup("Hi", "Microsoft Zira Desktop", pitch: 2f, rate: 0.1f, volume: 0.5f);
		Assert.Equal("<voice required=\"Name=Microsoft Zira Desktop\"><volume level=\"50\"><rate absspeed=\"-10\"><pitch absmiddle=\"10\">Hi</pitch></rate></volume></voice>", markup);
	}

	[Theory]
	[InlineData(1f, 0)]
	[InlineData(1.5f, 5)]
	[InlineData(0.55f, -5)]
	[InlineData(5f, 10)]
	public void RateMapsOntoSapiSteps(float rate, int steps)
		=> Assert.Equal($"<rate absspeed=\"{steps}\">x</rate>", EssentialsFormats.SpeechMarkup("x", null, null, rate, null));

	[Fact]
	public void VoiceLanguageIsAHexLcid()
	{
		Assert.Equal("en-US", EssentialsFormats.VoiceCulture("409;9")?.Name);
		Assert.Equal("de-DE", EssentialsFormats.VoiceCulture("407")?.Name);
		Assert.Null(EssentialsFormats.VoiceCulture(null));
		Assert.Null(EssentialsFormats.VoiceCulture("nonsense"));
	}

	[Fact]
	public void WindowsTimeIsFileTime()
	{
		var time = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
		Assert.Equal(time, EssentialsFormats.FromWindowsTime(time.UtcDateTime.ToFileTimeUtc()));
	}

	[Fact]
	public void StillDeviceDoesNotShake()
	{
		var shake = new ShakeDetector();
		var shook = Enumerable.Range(0, 100).Any(i => shake.Add(i * 20_000_000L, 0, 0, -1));
		Assert.False(shook);
	}

	[Fact]
	public void SustainedHardAccelerationIsAShake()
	{
		var shake = new ShakeDetector();
		// 2 g every 20 ms: a shake once a quarter of a second has gone by.
		var first = Enumerable.Range(0, 30).First(i => shake.Add(i * 20_000_000L, 2, 0, 0));
		Assert.InRange(first, 12, 14);
	}

	[Fact]
	public void ShakeStartsOverAfterReporting()
	{
		var shake = new ShakeDetector();
		var shakes = Enumerable.Range(0, 60).Count(i => shake.Add(i * 20_000_000L, 2, 0, 0));
		Assert.InRange(shakes, 3, 5);
	}

	[Fact]
	public void InvariantCultureMarkup()
	{
		var previous = CultureInfo.CurrentCulture;
		CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
		try
		{
			Assert.Equal("<volume level=\"25\">x</volume>", EssentialsFormats.SpeechMarkup("x", null, null, null, 0.25f));
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}
}
