using Microsoft.Maui.Accessibility;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Platform.Impeller.Windows.Interop;
using Microsoft.Win32;

namespace Microsoft.Maui.Essentials.Impeller.Windows;

/// <summary>The PC's maker and model from the firmware (SMBIOS, as the registry mirrors it) and the Windows version.</summary>
sealed class DeviceInfoImplementation : IDeviceInfo
{
	static string? Bios(string name)
	{
		try
		{
			using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
			return key?.GetValue(name) as string is { Length: > 0 } value ? value.Trim() : null;
		}
		catch (Exception)
		{
			return null;
		}
	}

	public string Model => Bios("SystemProductName") ?? string.Empty;

	public string Manufacturer => Bios("SystemManufacturer") ?? string.Empty;

	public string Name => Environment.MachineName;

	public string VersionString => Environment.OSVersion.Version.ToString();

	public Version Version => Environment.OSVersion.Version;

	// MAUI's name for Windows (its Windows backend is WinUI); apps compare against it.
	public DevicePlatform Platform => DevicePlatform.WinUI;

	public DeviceIdiom Idiom => DeviceIdiom.Desktop;

	public DeviceType DeviceType => DeviceType.Physical;
}

/// <summary>The primary monitor, and keeping the display awake (SetThreadExecutionState on the UI thread).</summary>
sealed class DeviceDisplayImplementation : IDeviceDisplay
{
	bool _keepScreenOn;

	public bool KeepScreenOn
	{
		get => _keepScreenOn;
		set
		{
			_keepScreenOn = value;
			EssentialsInterop.SetThreadExecutionState(value
				? EssentialsInterop.ES_CONTINUOUS | EssentialsInterop.ES_DISPLAY_REQUIRED | EssentialsInterop.ES_SYSTEM_REQUIRED
				: EssentialsInterop.ES_CONTINUOUS);
		}
	}

	public DisplayInfo MainDisplayInfo
	{
		get
		{
			// The process is per-monitor DPI aware, so these are physical pixels.
			var width = User32.GetSystemMetrics(WinApi.SM_CXSCREEN);
			var height = User32.GetSystemMetrics(WinApi.SM_CYSCREEN);
			var density = User32.GetDpiForSystem() / 96.0;
			var screen = User32.GetDC(0);
			var refresh = screen != 0 ? EssentialsInterop.GetDeviceCaps(screen, EssentialsInterop.VREFRESH) : 0;
			if (screen != 0)
				User32.ReleaseDC(0, screen);
			var orientation = width >= height ? DisplayOrientation.Landscape : DisplayOrientation.Portrait;
			return new DisplayInfo(width, height, density <= 0 ? 1 : density, orientation, DisplayRotation.Rotation0, refresh > 1 ? refresh : 60);
		}
	}

	// Display changes aren't reported yet (WM_DISPLAYCHANGE would be the source).
	public event EventHandler<DisplayInfoChangedEventArgs> MainDisplayInfoChanged
	{
		add { }
		remove { }
	}
}

/// <summary>The battery from GetSystemPowerStatus, polled every few seconds while someone listens for changes.</summary>
sealed unsafe class BatteryImplementation : IBattery
{
	event EventHandler<BatteryInfoChangedEventArgs>? _changed;
	Timer? _timer;
	(double, BatteryState, BatteryPowerSource) _last;

	static SYSTEM_POWER_STATUS Status()
	{
		SYSTEM_POWER_STATUS status;
		return EssentialsInterop.GetSystemPowerStatus(&status) != 0 ? status : default;
	}

	public double ChargeLevel
	{
		get
		{
			var percent = Status().BatteryLifePercent;
			// 255: unknown (a desktop without a battery reports itself as always full).
			return percent > 100 ? 1.0 : percent / 100.0;
		}
	}

	public BatteryState State
	{
		get
		{
			var status = Status();
			// BatteryFlag: 8 charging, 128 no system battery, 255 unknown.
			if (status.BatteryFlag == 128)
				return BatteryState.NotPresent;
			if (status.BatteryFlag == 255)
				return BatteryState.Unknown;
			if ((status.BatteryFlag & 8) != 0)
				return BatteryState.Charging;
			if (status.ACLineStatus == 1)
				return status.BatteryLifePercent >= 100 ? BatteryState.Full : BatteryState.NotCharging;
			return BatteryState.Discharging;
		}
	}

	public BatteryPowerSource PowerSource => Status() switch
	{
		{ BatteryFlag: 128 } => BatteryPowerSource.AC,
		{ ACLineStatus: 1 } => BatteryPowerSource.AC,
		{ ACLineStatus: 0 } => BatteryPowerSource.Battery,
		_ => BatteryPowerSource.Unknown,
	};

	// SystemStatusFlag 1: battery saver is on.
	public EnergySaverStatus EnergySaverStatus => Status().SystemStatusFlag == 1 ? EnergySaverStatus.On : EnergySaverStatus.Off;

	public event EventHandler<BatteryInfoChangedEventArgs> BatteryInfoChanged
	{
		add
		{
			_changed += value;
			_last = (ChargeLevel, State, PowerSource);
			_timer ??= new Timer(_ => Poll(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
		}
		remove
		{
			_changed -= value;
			if (_changed is null)
			{
				_timer?.Dispose();
				_timer = null;
			}
		}
	}

	void Poll()
	{
		var now = (ChargeLevel, State, PowerSource);
		if (now == _last)
			return;
		_last = now;
		_changed?.Invoke(this, new BatteryInfoChangedEventArgs(now.Item1, now.Item2, now.Item3));
	}

	public event EventHandler<EnergySaverStatusChangedEventArgs> EnergySaverStatusChanged
	{
		add { }
		remove { }
	}
}

sealed class VibrationImplementation : IVibration
{
	public bool IsSupported => false;

	public void Vibrate()
	{
	}

	public void Vibrate(TimeSpan duration)
	{
	}

	public void Cancel()
	{
	}
}

sealed class HapticFeedbackImplementation : IHapticFeedback
{
	public bool IsSupported => false;

	public void Perform(HapticFeedbackType type)
	{
	}
}

/// <summary>
/// Announcements need the UI Automation bridge, which this host doesn't have yet; until then they are written to the
/// debug output so they're visible while developing.
/// </summary>
sealed class SemanticScreenReaderImplementation : ISemanticScreenReader
{
	public void Announce(string text) => System.Diagnostics.Debug.WriteLine("[maui-impeller] Announce: " + text);
}

/// <summary>
/// No media picker yet (IFileOpenDialog is to come): capture isn't supported and picking throws
/// <see cref="FeatureNotSupportedException"/>, which apps can catch, instead of .NET MAUI's portable implementation,
/// which throws even from <see cref="IsCaptureSupported"/>.
/// </summary>
sealed class MediaPickerImplementation : Microsoft.Maui.Media.IMediaPicker
{
	public bool IsCaptureSupported => false;

	static Task<T> NotSupported<T>() => Task.FromException<T>(new FeatureNotSupportedException("The media picker isn't implemented on the Impeller Windows host yet."));

	public Task<Microsoft.Maui.Storage.FileResult?> PickPhotoAsync(Microsoft.Maui.Media.MediaPickerOptions? options = null) => NotSupported<Microsoft.Maui.Storage.FileResult?>();

	public Task<List<Microsoft.Maui.Storage.FileResult>> PickPhotosAsync(Microsoft.Maui.Media.MediaPickerOptions? options = null) => NotSupported<List<Microsoft.Maui.Storage.FileResult>>();

	public Task<Microsoft.Maui.Storage.FileResult?> CapturePhotoAsync(Microsoft.Maui.Media.MediaPickerOptions? options = null) => NotSupported<Microsoft.Maui.Storage.FileResult?>();

	public Task<Microsoft.Maui.Storage.FileResult?> PickVideoAsync(Microsoft.Maui.Media.MediaPickerOptions? options = null) => NotSupported<Microsoft.Maui.Storage.FileResult?>();

	public Task<List<Microsoft.Maui.Storage.FileResult>> PickVideosAsync(Microsoft.Maui.Media.MediaPickerOptions? options = null) => NotSupported<List<Microsoft.Maui.Storage.FileResult>>();

	public Task<Microsoft.Maui.Storage.FileResult?> CaptureVideoAsync(Microsoft.Maui.Media.MediaPickerOptions? options = null) => NotSupported<Microsoft.Maui.Storage.FileResult?>();
}
