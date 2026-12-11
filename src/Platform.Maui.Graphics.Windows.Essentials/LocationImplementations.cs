using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Platform.MauiGraphics.Windows;

namespace Microsoft.Maui.Essentials.MauiGraphics.Windows;

/// <summary>
/// Windows.Devices.Geolocation.Geolocator (the API .NET MAUI's Windows geolocation uses) through the Windows Runtime
/// ABI. Windows asks the user the first time (Settings > Privacy > Location, "Let desktop apps access your location");
/// denied access is a <see cref="PermissionException"/>, location services turned off a
/// <see cref="FeatureNotEnabledException"/>. Listening asks for a position every MinimumTime (no PositionChanged
/// handler to implement) and reports it when it moved by MinimumDistance, on the UI thread.
/// </summary>
sealed class GeolocationImplementation : IGeolocation
{
	const string GeolocatorClass = "Windows.Devices.Geolocation.Geolocator";
	static readonly Guid IID_IGeolocator = new("A9C3BF62-4524-4989-8AA9-DE019D2E551F");
	static readonly Guid IID_IGeolocatorStatics = new("9A8E7571-2DF5-4591-9F87-EB5FD894E9B7");

	// PositionStatus
	const int StatusDisabled = 3;
	const int StatusNotAvailable = 5;

	CancellationTokenSource? _listening;

	public bool IsListeningForeground => _listening is not null;

	public bool IsEnabled
	{
		get
		{
			var status = Status();
			return status is not (StatusDisabled or StatusNotAvailable);
		}
	}

	public event EventHandler<GeolocationLocationChangedEventArgs>? LocationChanged;

	public event EventHandler<GeolocationListeningFailedEventArgs>? ListeningFailed;

	static int Status()
	{
		var locator = WinRT.ActivateInstance(GeolocatorClass, IID_IGeolocator);
		if (locator == 0)
			return StatusNotAvailable;
		try
		{
			// IGeolocator.LocationStatus.
			return WinRT.GetInt32(locator, 12);
		}
		finally
		{
			WinRT.Release(locator);
		}
	}

	public Task<Location?> GetLastKnownLocationAsync()
		// The newest position Windows has, however old, without waiting long for a new one.
		=> Task.Run(() => GetAsync(highAccuracy: false, maximumAge: TimeSpan.FromDays(1), timeout: TimeSpan.FromSeconds(5), CancellationToken.None, throwWhenDenied: false));

	public Task<Location?> GetLocationAsync(GeolocationRequest request, CancellationToken cancelToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var high = request.DesiredAccuracy is GeolocationAccuracy.High or GeolocationAccuracy.Best;
		return Task.Run(() => GetAsync(high, TimeSpan.Zero, request.Timeout, cancelToken, throwWhenDenied: true), cancelToken);
	}

	public async Task<bool> StartListeningForegroundAsync(GeolocationListeningRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (request.MinimumTime < TimeSpan.Zero)
			throw new ArgumentOutOfRangeException(nameof(request), "MinimumTime must be greater than or equal to TimeSpan.Zero.");
		if (request.MinimumDistance < 0)
			throw new ArgumentOutOfRangeException(nameof(request), "MinimumDistance must be greater than or equal to 0.");
		if (IsListeningForeground)
			throw new InvalidOperationException("Already listening to location updates.");

		await Task.Run(EnsureAccessAsync).ConfigureAwait(true);
		if (!IsEnabled)
			throw new FeatureNotEnabledException("Location services are not enabled on device.");

		var listening = new CancellationTokenSource();
		_listening = listening;
		var high = request.DesiredAccuracy is GeolocationAccuracy.High or GeolocationAccuracy.Best;
		var interval = request.MinimumTime > TimeSpan.FromSeconds(1) ? request.MinimumTime : TimeSpan.FromSeconds(1);
		_ = Task.Run(() => ListenAsync(high, interval, request.MinimumDistance, listening.Token));
		return true;
	}

	public void StopListeningForeground()
	{
		_listening?.Cancel();
		_listening = null;
	}

	async Task ListenAsync(bool high, TimeSpan interval, double minimumMeters, CancellationToken token)
	{
		Location? last = null;
		while (!token.IsCancellationRequested)
		{
			try
			{
				var location = await GetAsync(high, interval, TimeSpan.FromSeconds(30), token, throwWhenDenied: true).ConfigureAwait(false);
				if (location is not null && (last is null || Location.CalculateDistance(last, location, DistanceUnits.Kilometers) * 1000 >= minimumMeters))
				{
					last = location;
					var args = new GeolocationLocationChangedEventArgs(location);
					WindowsPlatform.Post(() =>
					{
						if (!token.IsCancellationRequested)
							LocationChanged?.Invoke(this, args);
					});
				}
				await Task.Delay(interval, token).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}
			catch (Exception ex)
			{
				var error = ex is PermissionException ? GeolocationError.Unauthorized : GeolocationError.PositionUnavailable;
				WindowsPlatform.Post(() =>
				{
					if (token.IsCancellationRequested)
						return;
					StopListeningForeground();
					ListeningFailed?.Invoke(this, new GeolocationListeningFailedEventArgs(error));
				});
				return;
			}
		}
	}

	/// <summary>
	/// Location access as the user set it: 1 allowed, 2 denied, 0 unspecified. Asked on the UI thread, as Windows
	/// requires (it may show its consent prompt for the app's window); the answer is awaited from anywhere.
	/// </summary>
	internal static async Task<int> RequestAccessAsync()
	{
		var operation = await AppWindows.OnUiThreadAsync(static () =>
		{
			var statics = WinRT.GetActivationFactory(GeolocatorClass, IID_IGeolocatorStatics);
			if (statics == 0)
				return 0;
			// IGeolocatorStatics.RequestAccessAsync → IAsyncOperation<GeolocationAccessStatus>.
			var started = WinRT.GetObject(statics, 6);
			WinRT.Release(statics);
			return started;
		}).ConfigureAwait(false);
		if (operation == 0)
			return 0;
		var completed = await WinRT.WaitAsync(operation, CancellationToken.None).ConfigureAwait(false);
		try
		{
			return GetEnumResult(completed);
		}
		finally
		{
			WinRT.Release(completed);
		}
	}

	static unsafe int GetEnumResult(nint operation)
	{
		int value = 0;
		// IAsyncOperation<T>.GetResults.
		((delegate* unmanaged[Stdcall]<nint, int*, int>)WinRT.Slot(operation, 8))(operation, &value);
		return value;
	}

	static async Task EnsureAccessAsync()
	{
		if (await RequestAccessAsync().ConfigureAwait(false) == 2)
			throw new PermissionException("Location access is turned off for desktop apps (Settings > Privacy & security > Location).");
	}

	static async Task<Location?> GetAsync(bool highAccuracy, TimeSpan maximumAge, TimeSpan timeout, CancellationToken cancelToken, bool throwWhenDenied)
	{
		var access = await RequestAccessAsync().ConfigureAwait(false);
		if (access == 2)
		{
			if (throwWhenDenied)
				throw new PermissionException("Location access is turned off for desktop apps (Settings > Privacy & security > Location).");
			return null;
		}
		var locator = WinRT.ActivateInstance(GeolocatorClass, IID_IGeolocator);
		if (locator == 0)
			throw new FeatureNotSupportedException("Windows' Geolocator isn't available.");
		try
		{
			var status = WinRT.GetInt32(locator, 12);
			if (status is StatusDisabled or StatusNotAvailable)
			{
				if (throwWhenDenied)
					throw new FeatureNotEnabledException("Location services are not enabled on device.");
				return null;
			}
			// IGeolocator.DesiredAccuracy: 0 Default, 1 High.
			WinRT.SetInt32(locator, 7, highAccuracy ? 1 : 0);
			var operation = StartGetPosition(locator, maximumAge, timeout);
			nint position;
			try
			{
				position = await WinRT.WaitAsync(operation, cancelToken).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				return null;
			}
			catch (UnauthorizedAccessException) when (throwWhenDenied)
			{
				throw new PermissionException("Location access is turned off for desktop apps (Settings > Privacy & security > Location).");
			}
			catch (UnauthorizedAccessException)
			{
				return null;
			}
			try
			{
				return ToLocation(position);
			}
			finally
			{
				WinRT.Release(position);
			}
		}
		finally
		{
			WinRT.Release(locator);
		}
	}

	static unsafe nint StartGetPosition(nint locator, TimeSpan maximumAge, TimeSpan timeout)
	{
		nint operation = 0;
		if (timeout > TimeSpan.Zero)
		{
			// IGeolocator.GetGeopositionAsync(maximumAge, timeout): TimeSpans are 100 ns ticks.
			((delegate* unmanaged[Stdcall]<nint, long, long, nint*, int>)WinRT.Slot(locator, 14))(locator, maximumAge.Ticks, timeout.Ticks, &operation);
		}
		else
		{
			((delegate* unmanaged[Stdcall]<nint, nint*, int>)WinRT.Slot(locator, 13))(locator, &operation);
		}
		return operation;
	}

	// operation: the completed IAsyncOperation<Geoposition>.
	static Location? ToLocation(nint operation)
	{
		var position = WinRT.GetObject(operation, 8);
		if (position == 0)
			return null;
		// IGeoposition.Coordinate → IGeocoordinate.
		var coordinate = WinRT.GetObject(position, 6);
		WinRT.Release(position);
		if (coordinate == 0)
			return null;
		try
		{
			return new Location(WinRT.GetDouble(coordinate, 6), WinRT.GetDouble(coordinate, 7), EssentialsFormats.FromWindowsTime(WinRT.GetInt64(coordinate, 13)))
			{
				Altitude = WinRT.GetNullableDouble(coordinate, 8),
				Accuracy = WinRT.GetDouble(coordinate, 9),
				VerticalAccuracy = WinRT.GetNullableDouble(coordinate, 10),
				Course = WinRT.GetNullableDouble(coordinate, 11) is { } heading && !double.IsNaN(heading) ? heading : null,
				Speed = WinRT.GetNullableDouble(coordinate, 12) is { } speed && !double.IsNaN(speed) ? speed : null,
			};
		}
		finally
		{
			WinRT.Release(coordinate);
		}
	}
}

/// <summary>
/// Geocoding needs an online map service (.NET MAUI's Windows geocoding needs a Bing Maps key), which this host doesn't
/// have: both lookups throw <see cref="FeatureNotSupportedException"/>.
/// </summary>
sealed class GeocodingImplementation : IGeocoding
{
	public Task<IEnumerable<Placemark>> GetPlacemarksAsync(double latitude, double longitude)
		=> Task.FromException<IEnumerable<Placemark>>(new FeatureNotSupportedException("Geocoding isn't available on this Windows host."));

	public Task<IEnumerable<Location>> GetLocationsAsync(string address)
		=> Task.FromException<IEnumerable<Location>>(new FeatureNotSupportedException("Geocoding isn't available on this Windows host."));
}

/// <summary>
/// Permissions as .NET MAUI's Windows implementation answers them for a desktop (unpackaged) app: granted, except
/// location, which is whatever the user set for desktop apps (Windows asks the first time). Nothing else has a prompt
/// to show, so there is never a rationale.
/// </summary>
sealed class PermissionsImplementation : IPermissions
{
	public Task<PermissionStatus> CheckStatusAsync<TPermission>() where TPermission : Permissions.BasePermission, new() => StatusAsync<TPermission>();

	public Task<PermissionStatus> RequestAsync<TPermission>() where TPermission : Permissions.BasePermission, new() => StatusAsync<TPermission>();

	public bool ShouldShowRationale<TPermission>() where TPermission : Permissions.BasePermission, new() => false;

	static async Task<PermissionStatus> StatusAsync<TPermission>() where TPermission : Permissions.BasePermission, new()
	{
		if (typeof(TPermission) != typeof(Permissions.LocationWhenInUse) && typeof(TPermission) != typeof(Permissions.LocationAlways))
			return PermissionStatus.Granted;
		var access = await Task.Run(GeolocationImplementation.RequestAccessAsync).ConfigureAwait(false);
		return access switch
		{
			1 => PermissionStatus.Granted,
			2 => PermissionStatus.Denied,
			_ => PermissionStatus.Unknown,
		};
	}
}
