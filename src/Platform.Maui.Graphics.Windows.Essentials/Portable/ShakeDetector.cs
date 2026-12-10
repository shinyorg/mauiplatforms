namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>
/// .NET MAUI's shake detection (its AccelerometerQueue), which the platform implementations share: a shake is a run
/// of at least a quarter of a second in which three in four samples accelerate by more than 13 m/s² (169 = 13²).
/// Platform-neutral, so it is unit tested on any OS.
/// </summary>
sealed class ShakeDetector
{
	const double Gravity = 9.81;
	const double ThresholdSquared = 169;
	const long MaxWindow = 500_000_000; // nanoseconds
	const long MinWindow = 250_000_000;
	const int MinQueueSize = 4;

	readonly Queue<(long Timestamp, bool Accelerating)> _samples = new();
	int _accelerating;

	/// <summary>Adds a reading in g at <paramref name="nanoseconds"/>; true when it completes a shake (which starts over).</summary>
	public bool Add(long nanoseconds, double x, double y, double z)
	{
		var ax = x * Gravity;
		var ay = y * Gravity;
		var az = z * Gravity;
		var accelerating = ax * ax + ay * ay + az * az > ThresholdSquared;

		Purge(nanoseconds - MaxWindow);
		_samples.Enqueue((nanoseconds, accelerating));
		if (accelerating)
			_accelerating++;

		if (!IsShaking(nanoseconds))
			return false;
		_samples.Clear();
		_accelerating = 0;
		return true;
	}

	bool IsShaking(long newest)
		=> _samples.Count > 0
			&& newest - _samples.Peek().Timestamp >= MinWindow
			&& _accelerating >= (_samples.Count >> 1) + (_samples.Count >> 2);

	void Purge(long cutoff)
	{
		while (_samples.Count >= MinQueueSize && cutoff - _samples.Peek().Timestamp > 0)
		{
			if (_samples.Dequeue().Accelerating)
				_accelerating--;
		}
	}
}
