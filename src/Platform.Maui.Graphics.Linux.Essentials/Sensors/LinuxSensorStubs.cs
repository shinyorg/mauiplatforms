// Adapted from dotnet/maui-labs (platforms/Linux.Gtk4/src/Linux.Gtk4.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using Microsoft.Maui.Devices.Sensors;

namespace Microsoft.Maui.Essentials.MauiGraphics.Linux.Sensors;

public class LinuxGeocoding : IGeocoding
{
	public Task<IEnumerable<Placemark>> GetPlacemarksAsync(double latitude, double longitude) =>
		throw new PlatformNotSupportedException("Geocoding is not available on Linux desktop.");

	public Task<IEnumerable<Location>> GetLocationsAsync(string address) =>
		throw new PlatformNotSupportedException("Geocoding is not available on Linux desktop.");
}
