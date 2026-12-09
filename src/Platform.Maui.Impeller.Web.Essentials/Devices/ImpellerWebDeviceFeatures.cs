using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Essentials.Impeller.Web.Interop;

namespace Microsoft.Maui.Essentials.Impeller.Web.Devices;

/// <summary>
/// Battery Status API (Chromium only). Until the async API answers, and where it is missing,
/// the battery reads as full with an unknown state rather than guessing.
/// </summary>
public class ImpellerWebBattery : IBattery
{
	EventHandler<BatteryInfoChangedEventArgs>? _changed;
	bool _started;
	double _level = 1;
	BatteryState _state = BatteryState.Unknown;
	BatteryPowerSource _source = BatteryPowerSource.Unknown;

	// The browser's battery is read on first use, not when the app starts.
	public double ChargeLevel { get { EnsureStarted(); return _level; } }

	public BatteryState State { get { EnsureStarted(); return _state; } }

	public BatteryPowerSource PowerSource { get { EnsureStarted(); return _source; } }

	public EnergySaverStatus EnergySaverStatus => EnergySaverStatus.Unknown;

	public event EventHandler<BatteryInfoChangedEventArgs> BatteryInfoChanged
	{
		add { EnsureStarted(); _changed += value; }
		remove => _changed -= value;
	}

	// Browsers expose no power-saver signal.
	public event EventHandler<EnergySaverStatusChangedEventArgs> EnergySaverStatusChanged
	{
		add { }
		remove { }
	}

	void EnsureStarted()
	{
		if (_started)
			return;
		_started = true;
		EssentialsJs.WhenLoaded(() => _ = EssentialsJs.StartBattery(OnBattery));
	}

	void OnBattery(double level, bool charging, double chargingTime)
	{
		_level = level;
		_state = charging ? (level >= 1 || chargingTime == 0 ? BatteryState.Full : BatteryState.Charging) : BatteryState.Discharging;
		_source = charging ? BatteryPowerSource.AC : BatteryPowerSource.Battery;
		_changed?.Invoke(this, new BatteryInfoChangedEventArgs(_level, _state, _source));
	}
}

public class ImpellerWebVibration : IVibration
{
	public bool IsSupported => BrowserJs.Has(BrowserJs.Global("navigator"), "vibrate");

	public void Vibrate() => Vibrate(TimeSpan.FromMilliseconds(500));

	public void Vibrate(TimeSpan duration)
	{
		if (!IsSupported)
			throw new FeatureNotSupportedException("This browser does not support vibration.");
		var ms = (int)Math.Clamp(duration.TotalMilliseconds, 1, 5000);
		EssentialsJs.WhenLoaded(() => EssentialsJs.Vibrate(ms));
	}

	public void Cancel()
	{
		if (IsSupported)
			EssentialsJs.WhenLoaded(() => EssentialsJs.Vibrate(0));
	}
}

public class ImpellerWebHapticFeedback : IHapticFeedback
{
	public bool IsSupported => BrowserJs.Has(BrowserJs.Global("navigator"), "vibrate");

	public void Perform(HapticFeedbackType type)
	{
		if (!IsSupported)
			throw new FeatureNotSupportedException("This browser does not support haptic feedback.");
		var ms = type == HapticFeedbackType.LongPress ? 50 : 10;
		EssentialsJs.WhenLoaded(() => EssentialsJs.Vibrate(ms));
	}
}

/// <summary>Browsers cannot drive the camera torch outside a live MediaStream.</summary>
public class ImpellerWebFlashlight : IFlashlight
{
	public Task<bool> IsSupportedAsync() => Task.FromResult(false);

	public Task TurnOnAsync() => throw new FeatureNotSupportedException("The flashlight is not available in the browser.");

	public Task TurnOffAsync() => throw new FeatureNotSupportedException("The flashlight is not available in the browser.");
}
