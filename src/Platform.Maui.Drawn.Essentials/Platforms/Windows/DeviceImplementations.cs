using Microsoft.Maui.Accessibility;
using Microsoft.Maui.Devices;
using Microsoft.Win32;

namespace Microsoft.Maui.Essentials.Drawn.Windows;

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
			var width = EssentialsInterop.GetSystemMetrics(EssentialsInterop.SM_CXSCREEN);
			var height = EssentialsInterop.GetSystemMetrics(EssentialsInterop.SM_CYSCREEN);
			var density = EssentialsInterop.GetDpiForSystem() / 96.0;
			var screen = EssentialsInterop.GetDC(0);
			var refresh = screen != 0 ? EssentialsInterop.GetDeviceCaps(screen, EssentialsInterop.VREFRESH) : 0;
			if (screen != 0)
				EssentialsInterop.ReleaseDC(0, screen);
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
/// The fallback for announcements: the window's UI Automation bridge raises them as notification events whenever a
/// client (Narrator, NVDA) is listening; with none, or before Windows 10 1709, they are written to the debug output so
/// they're visible while developing.
/// </summary>
sealed class SemanticScreenReaderImplementation : ISemanticScreenReader
{
	public void Announce(string text) => System.Diagnostics.Debug.WriteLine("[maui-drawn] Announce: " + text);
}

/// <summary>PCs have no camera flash this host can drive: not supported, and turning it on or off throws <see cref="FeatureNotSupportedException"/>.</summary>
sealed class FlashlightImplementation : IFlashlight
{
	public Task<bool> IsSupportedAsync() => Task.FromResult(false);

	public Task TurnOnAsync() => Task.FromException(new Microsoft.Maui.ApplicationModel.FeatureNotSupportedException("This PC has no flashlight."));

	public Task TurnOffAsync() => Task.FromException(new Microsoft.Maui.ApplicationModel.FeatureNotSupportedException("This PC has no flashlight."));
}
