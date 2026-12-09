using CoreLocation;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.ApplicationModel.Communication;
using Microsoft.Maui.Devices.Sensors;

namespace Microsoft.Maui.Essentials.MauiGraphics.MacOS;

// The services the maui-labs port leaves out, so every Essentials facade has a macOS implementation.

/// <summary>Forward and reverse geocoding with Core Location's CLGeocoder.</summary>
sealed class MacGeocoding : IGeocoding
{
	public async Task<IEnumerable<Placemark>> GetPlacemarksAsync(double latitude, double longitude)
	{
		using var geocoder = new CLGeocoder();
		var placemarks = await geocoder.ReverseGeocodeLocationAsync(new CLLocation(latitude, longitude));
		return placemarks?.Select(ToPlacemark).ToList() ?? [];
	}

	public async Task<IEnumerable<Location>> GetLocationsAsync(string address)
	{
		using var geocoder = new CLGeocoder();
		var placemarks = await geocoder.GeocodeAddressAsync(address);
		return placemarks?
			.Where(p => p.Location is not null)
			.Select(p => new Location(p.Location!.Coordinate.Latitude, p.Location.Coordinate.Longitude))
			.ToList() ?? [];
	}

	static Placemark ToPlacemark(CLPlacemark p) => new()
	{
		Location = p.Location is { } location ? new Location(location.Coordinate.Latitude, location.Coordinate.Longitude) : null,
		CountryCode = p.IsoCountryCode,
		CountryName = p.Country,
		FeatureName = p.Name,
		PostalCode = p.PostalCode,
		Locality = p.Locality,
		SubLocality = p.SubLocality,
		AdminArea = p.AdministrativeArea,
		SubAdminArea = p.SubAdministrativeArea,
		Thoroughfare = p.Thoroughfare,
		SubThoroughfare = p.SubThoroughfare,
	};
}

/// <summary>Home-screen style app actions: a desktop app has none.</summary>
sealed class MacAppActions : IAppActions
{
	public bool IsSupported => false;

	public Task<IEnumerable<AppAction>> GetAsync() => throw new FeatureNotSupportedException("App actions are not available on macOS.");

	public Task SetAsync(IEnumerable<AppAction> actions) => throw new FeatureNotSupportedException("App actions are not available on macOS.");

	public event EventHandler<AppActionEventArgs>? AppActionActivated { add { } remove { } }
}

/// <summary>Mac hardware has no orientation sensor.</summary>
sealed class MacOrientationSensor : IOrientationSensor
{
	public bool IsSupported => false;
	public bool IsMonitoring => false;
	public event EventHandler<OrientationSensorChangedEventArgs>? ReadingChanged { add { } remove { } }
	public void Start(SensorSpeed sensorSpeed) => throw new FeatureNotSupportedException("macOS has no orientation sensor.");
	public void Stop() { }
}

/// <summary>Contacts: not wired to the Contacts framework yet (needs the contacts entitlement and a picker UI).</summary>
sealed class MacContacts : IContacts
{
	public Task<Contact?> PickContactAsync() => throw new FeatureNotSupportedException("Picking contacts is not implemented on macOS yet.");

	public Task<IEnumerable<Contact>> GetAllAsync(CancellationToken cancellationToken = default)
		=> throw new FeatureNotSupportedException("Reading contacts is not implemented on macOS yet.");
}
