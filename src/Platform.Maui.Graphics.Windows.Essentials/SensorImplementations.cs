using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Platform.MauiGraphics.Windows;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>Where a Windows.Devices.Sensors class keeps what this host calls (the slots differ per sensor).</summary>
readonly record struct SensorAbi(string ClassName, Guid StaticsIid, string Name, int MinimumReportIntervalSlot = 7, int SetReportIntervalSlot = 8);

/// <summary>
/// A Windows.Devices.Sensors sensor, the API .NET MAUI's Windows sensors use, called through the Windows Runtime ABI.
/// Instead of a ReadingChanged handler (a COM object this host would have to implement) the reading is polled with
/// GetCurrentReading at the sensor's report interval, as Windows' own polling samples do, and a reading is raised when
/// its timestamp changes. Like .NET MAUI: <see cref="IsSupported"/> is whether the PC has the sensor, Start throws
/// <see cref="FeatureNotSupportedException"/> without one and <see cref="InvalidOperationException"/> when already
/// started, Stop throws without one, and readings at Default and UI speed arrive on the UI thread.
/// </summary>
abstract class WindowsSensor(SensorAbi abi)
{
	readonly object _lock = new();
	bool? _supported;
	Timer? _timer;
	nint _sensor;
	long _lastTimestamp;
	uint _interval;

	public bool IsSupported => _supported ??= Probe();

	public bool IsMonitoring { get; private set; }

	protected bool OnUiThread { get; private set; }

	bool Probe()
	{
		var statics = WinRT.GetActivationFactory(abi.ClassName, abi.StaticsIid);
		if (statics == 0)
			return false;
		// GetDefault: null when the PC has no such sensor.
		var sensor = WinRT.GetObject(statics, 6);
		WinRT.Release(statics);
		WinRT.Release(sensor);
		return sensor != 0;
	}

	protected void StartPolling(SensorSpeed speed, uint interval)
	{
		if (!IsSupported)
			throw new FeatureNotSupportedException($"This PC has no {abi.Name.ToLowerInvariant()}.");
		if (IsMonitoring)
			throw new InvalidOperationException($"{abi.Name} has already been started.");
		lock (_lock)
		{
			IsMonitoring = true;
			OnUiThread = EssentialsFormats.RaisesOnUiThread(speed);
			_interval = interval;
			_lastTimestamp = 0;
			_timer = new Timer(static state => ((WindowsSensor)state!).Poll(), this, 0, interval);
		}
	}

	public void Stop()
	{
		if (!IsSupported)
			throw new FeatureNotSupportedException($"This PC has no {abi.Name.ToLowerInvariant()}.");
		if (!IsMonitoring)
			return;
		lock (_lock)
		{
			IsMonitoring = false;
			_timer?.Dispose();
			_timer = null;
			var sensor = _sensor;
			_sensor = 0;
			// Released in the apartment it was made in, not on the (STA) UI thread.
			if (sensor != 0)
				ThreadPool.QueueUserWorkItem(static state => Release(state.Sensor, state.Slot), (Sensor: sensor, Slot: abi.SetReportIntervalSlot), preferLocal: false);
		}
	}

	static void Release(nint sensor, int setReportIntervalSlot)
	{
		WinRT.EnsureApartment();
		// A report interval of 0 hands the sensor back to its default (and lets it idle).
		WinRT.SetUInt32(sensor, setReportIntervalSlot, 0);
		WinRT.Release(sensor);
	}

	// On a thread-pool thread (the multithreaded apartment); a tick that finds the last one still running is skipped.
	void Poll()
	{
		if (!Monitor.TryEnter(_lock))
			return;
		try
		{
			if (IsMonitoring && EnsureSensor())
				ReadCurrent();
		}
		catch (Exception ex)
		{
			System.Diagnostics.Debug.WriteLine($"[essentials] {abi.Name} reading failed: {ex.Message}");
		}
		finally
		{
			Monitor.Exit(_lock);
		}
	}

	bool EnsureSensor()
	{
		if (_sensor != 0)
			return true;
		var statics = WinRT.GetActivationFactory(abi.ClassName, abi.StaticsIid);
		if (statics == 0)
			return false;
		_sensor = WinRT.GetObject(statics, 6);
		WinRT.Release(statics);
		if (_sensor == 0)
			return false;
		var minimum = WinRT.GetUInt32(_sensor, abi.MinimumReportIntervalSlot);
		WinRT.SetUInt32(_sensor, abi.SetReportIntervalSlot, Math.Max(minimum, _interval));
		return true;
	}

	void ReadCurrent()
	{
		// GetCurrentReading: null until the sensor has a first reading.
		var reading = WinRT.GetObject(_sensor, 6);
		if (reading == 0)
			return;
		try
		{
			// Every reading's Timestamp is its first property.
			var timestamp = WinRT.GetInt64(reading, 6);
			if (timestamp == _lastTimestamp)
				return;
			_lastTimestamp = timestamp;
			OnReading(reading);
		}
		finally
		{
			WinRT.Release(reading);
		}
	}

	/// <summary>Reads the sensor's reading interface (owned by the caller) and raises the change.</summary>
	protected abstract void OnReading(nint reading);

	protected void Raise(Action raise)
	{
		if (OnUiThread)
			WindowsPlatform.Post(raise);
		else
			raise();
	}
}

/// <summary>Windows.Devices.Sensors.Accelerometer, negated as .NET MAUI's Windows accelerometer does, with its shake detection.</summary>
sealed class AccelerometerImplementation() : WindowsSensor(new("Windows.Devices.Sensors.Accelerometer", new("A5E28B74-5A87-4A2D-BECC-0F906EA061DD"), "Accelerometer")), IAccelerometer
{
	readonly ShakeDetector _shake = new();

	public event EventHandler<AccelerometerChangedEventArgs>? ReadingChanged;

	public event EventHandler? ShakeDetected;

	public void Start(SensorSpeed sensorSpeed) => StartPolling(sensorSpeed, EssentialsFormats.ReportInterval(sensorSpeed));

	protected override void OnReading(nint reading)
	{
		// IAccelerometerReading: AccelerationX, Y, Z in g.
		var x = -WinRT.GetDouble(reading, 7);
		var y = -WinRT.GetDouble(reading, 8);
		var z = -WinRT.GetDouble(reading, 9);
		var args = new AccelerometerChangedEventArgs(new AccelerometerData(x, y, z));
		Raise(() => ReadingChanged?.Invoke(this, args));
		if (ShakeDetected is not null && _shake.Add(DateTime.UtcNow.Ticks * 100, x, y, z))
			Raise(() => ShakeDetected?.Invoke(this, EventArgs.Empty));
	}
}

/// <summary>Windows.Devices.Sensors.Gyrometer (.NET MAUI's Windows gyroscope passes its values through unchanged).</summary>
sealed class GyroscopeImplementation() : WindowsSensor(new("Windows.Devices.Sensors.Gyrometer", new("83B6E7C9-E49D-4B39-86E6-CD554BE4C5C1"), "Gyroscope")), IGyroscope
{
	public event EventHandler<GyroscopeChangedEventArgs>? ReadingChanged;

	public void Start(SensorSpeed sensorSpeed) => StartPolling(sensorSpeed, EssentialsFormats.ReportInterval(sensorSpeed));

	protected override void OnReading(nint reading)
	{
		// IGyrometerReading: AngularVelocityX, Y, Z.
		var args = new GyroscopeChangedEventArgs(new GyroscopeData(WinRT.GetDouble(reading, 7), WinRT.GetDouble(reading, 8), WinRT.GetDouble(reading, 9)));
		Raise(() => ReadingChanged?.Invoke(this, args));
	}
}

/// <summary>Windows.Devices.Sensors.Magnetometer, in microteslas.</summary>
sealed class MagnetometerImplementation() : WindowsSensor(new("Windows.Devices.Sensors.Magnetometer", new("853C64CC-0698-4DDA-A6DF-9CB9CC4AB40A"), "Magnetometer")), IMagnetometer
{
	public event EventHandler<MagnetometerChangedEventArgs>? ReadingChanged;

	public void Start(SensorSpeed sensorSpeed) => StartPolling(sensorSpeed, EssentialsFormats.ReportInterval(sensorSpeed));

	protected override void OnReading(nint reading)
	{
		// IMagnetometerReading: MagneticFieldX, Y, Z.
		var args = new MagnetometerChangedEventArgs(new MagnetometerData(WinRT.GetDouble(reading, 7), WinRT.GetDouble(reading, 8), WinRT.GetDouble(reading, 9)));
		Raise(() => ReadingChanged?.Invoke(this, args));
	}
}

/// <summary>
/// Windows.Devices.Sensors.Compass, heading to magnetic north. As in .NET MAUI's Windows compass, the low-pass
/// filter option is accepted and not applied (Windows filters the heading itself).
/// </summary>
sealed class CompassImplementation() : WindowsSensor(new("Windows.Devices.Sensors.Compass", new("9ABC97DF-56EC-4C25-B54D-40A68BB5B269"), "Compass")), ICompass
{
	public event EventHandler<CompassChangedEventArgs>? ReadingChanged;

	public void Start(SensorSpeed sensorSpeed) => Start(sensorSpeed, applyLowPassFilter: true);

	public void Start(SensorSpeed sensorSpeed, bool applyLowPassFilter) => StartPolling(sensorSpeed, EssentialsFormats.CompassReportInterval(sensorSpeed));

	protected override void OnReading(nint reading)
	{
		// ICompassReading: HeadingMagneticNorth.
		var args = new CompassChangedEventArgs(new CompassData(WinRT.GetDouble(reading, 7)));
		Raise(() => ReadingChanged?.Invoke(this, args));
	}
}

/// <summary>Windows.Devices.Sensors.Barometer, station pressure in hectopascals.</summary>
sealed class BarometerImplementation() : WindowsSensor(new("Windows.Devices.Sensors.Barometer", new("286B270A-02E3-4F86-84FC-FDD892B5940F"), "Barometer", MinimumReportIntervalSlot: 8, SetReportIntervalSlot: 9)), IBarometer
{
	public event EventHandler<BarometerChangedEventArgs>? ReadingChanged;

	public void Start(SensorSpeed sensorSpeed) => StartPolling(sensorSpeed, EssentialsFormats.ReportInterval(sensorSpeed));

	protected override void OnReading(nint reading)
	{
		// IBarometerReading: StationPressureInHectopascals.
		var args = new BarometerChangedEventArgs(new BarometerData(WinRT.GetDouble(reading, 7)));
		Raise(() => ReadingChanged?.Invoke(this, args));
	}
}

/// <summary>Windows.Devices.Sensors.OrientationSensor, the device's orientation as a quaternion.</summary>
sealed class OrientationSensorImplementation() : WindowsSensor(new("Windows.Devices.Sensors.OrientationSensor", new("10EF8712-FB4C-428A-898B-2765E409E669"), "Orientation sensor")), IOrientationSensor
{
	public event EventHandler<OrientationSensorChangedEventArgs>? ReadingChanged;

	public void Start(SensorSpeed sensorSpeed) => StartPolling(sensorSpeed, EssentialsFormats.ReportInterval(sensorSpeed));

	protected override void OnReading(nint reading)
	{
		// IOrientationSensorReading.Quaternion → ISensorQuaternion: W, X, Y, Z.
		var quaternion = WinRT.GetObject(reading, 8);
		if (quaternion == 0)
			return;
		var w = WinRT.GetSingle(quaternion, 6);
		var x = WinRT.GetSingle(quaternion, 7);
		var y = WinRT.GetSingle(quaternion, 8);
		var z = WinRT.GetSingle(quaternion, 9);
		WinRT.Release(quaternion);
		var args = new OrientationSensorChangedEventArgs(new OrientationSensorData(x, y, z, w));
		Raise(() => ReadingChanged?.Invoke(this, args));
	}
}
