using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.Authentication;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;

namespace SampleGallery;

/// <summary>
/// A verification hook for the desktop heads: calls every MAUI Essentials facade that needs no user interaction and
/// writes one line per call to a report (the window's screenshot and the current page's capture as PNGs next to it),
/// so a head can be checked headlessly. Features the device lacks must answer as .NET MAUI does on unsupported
/// hardware (IsSupported false, FeatureNotSupportedException), never NotImplementedInReferenceAssemblyException.
/// Dialogs (file and media pickers, share, web authentication) are left out: nothing could answer them.
/// </summary>
public static class EssentialsCheck
{
	public static async Task RunAsync(string reportPath)
	{
		var folder = Path.GetDirectoryName(Path.GetFullPath(reportPath)) ?? ".";
		Directory.CreateDirectory(folder);
		// The Share check shares the report file itself, so it has to exist before the report is written.
		await File.WriteAllTextAsync(reportPath, string.Empty);
		var lines = new List<string>();
		async Task Check(string name, Func<Task<string>> call)
		{
			string line;
			try
			{
				// A call waiting on a prompt nobody can answer (a headless run) mustn't hold up the rest.
				var task = call();
				line = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(20))) == task
					? $"{name}: {await task}"
					: $"{name}: no answer within 20 s (waiting on a prompt?)";
			}
			catch (Exception ex)
			{
				line = $"{name}: threw {Kind(ex)}: {ex.Message}";
			}
			lines.Add(line);
			Console.WriteLine("[essentials] " + line);
		}

		await Check("Screenshot", async () =>
		{
			var result = await Screenshot.Default.CaptureAsync();
			var path = Path.Combine(folder, "essentials-screenshot.png");
			await using (var file = File.Create(path))
				await result.CopyToAsync(file, ScreenshotFormat.Png);
			await using var jpeg = await result.OpenReadAsync(ScreenshotFormat.Jpeg, 80);
			return $"{result.Width}x{result.Height}, PNG {new FileInfo(path).Length:N0} bytes, JPEG {jpeg.Length:N0} bytes";
		});
		await Check("VisualElement.CaptureAsync", async () =>
		{
			var page = Application.Current?.Windows.FirstOrDefault()?.Page;
			if (page is null)
				return "no page";
			var result = await page.CaptureAsync();
			if (result is null)
				return "null";
			var path = Path.Combine(folder, "essentials-page.png");
			await using (var file = File.Create(path))
				await result.CopyToAsync(file);
			return $"{result.Width}x{result.Height}";
		});

		await Sensor("Accelerometer", Accelerometer.Default.IsSupported, h => Accelerometer.Default.ReadingChanged += (_, _) => h(), () => Accelerometer.Default.Start(SensorSpeed.UI), Accelerometer.Default.Stop);
		await Sensor("Gyroscope", Gyroscope.Default.IsSupported, h => Gyroscope.Default.ReadingChanged += (_, _) => h(), () => Gyroscope.Default.Start(SensorSpeed.UI), Gyroscope.Default.Stop);
		await Sensor("Magnetometer", Magnetometer.Default.IsSupported, h => Magnetometer.Default.ReadingChanged += (_, _) => h(), () => Magnetometer.Default.Start(SensorSpeed.UI), Magnetometer.Default.Stop);
		await Sensor("Compass", Compass.Default.IsSupported, h => Compass.Default.ReadingChanged += (_, _) => h(), () => Compass.Default.Start(SensorSpeed.UI, true), Compass.Default.Stop);
		await Sensor("Barometer", Barometer.Default.IsSupported, h => Barometer.Default.ReadingChanged += (_, _) => h(), () => Barometer.Default.Start(SensorSpeed.UI), Barometer.Default.Stop);
		await Sensor("OrientationSensor", OrientationSensor.Default.IsSupported, h => OrientationSensor.Default.ReadingChanged += (_, _) => h(), () => OrientationSensor.Default.Start(SensorSpeed.UI), OrientationSensor.Default.Stop);

		await Check("MediaPicker.IsCaptureSupported", () => Task.FromResult(MediaPicker.Default.IsCaptureSupported.ToString()));
		await Check("MediaPicker.CapturePhotoAsync", async () => (await MediaPicker.Default.CapturePhotoAsync())?.FileName ?? "null");
		await Check("FilePicker", () => Task.FromResult(FilePicker.Default is null ? "missing" : "registered"));
		await Check("TextToSpeech.GetLocalesAsync", async () =>
		{
			var locales = (await TextToSpeech.Default.GetLocalesAsync()).ToList();
			return $"{locales.Count}: {string.Join(", ", locales.Select(l => $"{l.Name} ({l.Language}-{l.Country})"))}";
		});
		await Check("TextToSpeech.SpeakAsync", async () =>
		{
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
			await TextToSpeech.Default.SpeakAsync("Essentials check", new SpeechOptions { Volume = 0.2f, Rate = 1.5f }, timeout.Token);
			return "spoken";
		});
		await Check("Geolocation.IsEnabled", () => Task.FromResult(Geolocation.Default.IsEnabled.ToString()));
		await Check("Permissions.LocationWhenInUse", async () => (await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>()).ToString());
		await Check("Permissions.Camera", async () => (await Permissions.CheckStatusAsync<Permissions.Camera>()).ToString());
		await Check("Geolocation.GetLastKnownLocationAsync", async () => (await Geolocation.Default.GetLastKnownLocationAsync())?.ToString() ?? "null");
		await Check("Geolocation.GetLocationAsync", async () => (await Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10))))?.ToString() ?? "null");
		await Check("Geocoding", async () => (await Geocoding.Default.GetLocationsAsync("Lisbon")).Count().ToString());
		await Check("Contacts", async () => (await Microsoft.Maui.ApplicationModel.Communication.Contacts.Default.GetAllAsync()).Count().ToString());
		await Check("Flashlight.IsSupportedAsync", async () => (await Flashlight.Default.IsSupportedAsync()).ToString());
		await Check("Flashlight.TurnOnAsync", async () => { await Flashlight.Default.TurnOnAsync(); return "on"; });
		await Check("AppActions.IsSupported", () => Task.FromResult(AppActions.Current.IsSupported.ToString()));
		await Check("Passkeys.IsSupported", () => Task.FromResult(Passkeys.Default.IsSupported.ToString()));
		await Check("Share (files)", async () => { await Share.Default.RequestAsync(new ShareFileRequest("check", new ShareFile(reportPath))); return "shared"; });
		await Check("Vibration.IsSupported", () => Task.FromResult(Vibration.Default.IsSupported.ToString()));

		await File.WriteAllLinesAsync(reportPath, lines);

		async Task Sensor(string name, bool supported, Action<Action> subscribe, Action start, Action stop)
		{
			await Check(name, async () =>
			{
				if (!supported)
				{
					try
					{
						start();
						return "IsSupported false, but Start didn't throw";
					}
					catch (FeatureNotSupportedException)
					{
						return "IsSupported false; Start throws FeatureNotSupportedException";
					}
				}
				var readings = 0;
				subscribe(() => readings++);
				start();
				await Task.Delay(1500);
				stop();
				return $"IsSupported true; {readings} readings in 1.5 s";
			});
		}
	}

	// Named by pattern, not reflection (the samples hold to the backends' zero-reflection rule).
	static string Kind(Exception ex) => ex switch
	{
		NotImplementedException => "NotImplementedException (MAUI's portable stub)",
		FeatureNotSupportedException => "FeatureNotSupportedException",
		FeatureNotEnabledException => "FeatureNotEnabledException",
		Microsoft.Maui.ApplicationModel.PermissionException => "PermissionException",
		OperationCanceledException => "OperationCanceledException",
		NotSupportedException => "NotSupportedException",
		InvalidOperationException => "InvalidOperationException",
		_ => "Exception",
	};
}
