// Adapted from dotnet/maui-labs (platforms/Linux.Gtk4/src/Linux.Gtk4.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using Microsoft.Maui.Networking;

namespace Microsoft.Maui.Essentials.MauiGraphics.Linux.Networking;

public class LinuxConnectivity : IConnectivity
{
	private EventHandler<ConnectivityChangedEventArgs>? _connectivityChanged;

	public IEnumerable<ConnectionProfile> ConnectionProfiles => GetConnectionProfiles();

	public NetworkAccess NetworkAccess => GetNetworkAccess();

	public event EventHandler<ConnectivityChangedEventArgs>? ConnectivityChanged
	{
		add => _connectivityChanged += value;
		remove => _connectivityChanged -= value;
	}

	private static NetworkAccess GetNetworkAccess()
	{
		try
		{
			// Check for default route via /proc/net/route
			if (!File.Exists("/proc/net/route"))
				return NetworkAccess.Unknown;

			var lines = File.ReadAllLines("/proc/net/route");
			foreach (var line in lines.Skip(1)) // skip header
			{
				var parts = line.Split('\t', StringSplitOptions.RemoveEmptyEntries);
				if (parts.Length >= 2 && parts[1] == "00000000")
					return NetworkAccess.Internet; // has default route
			}

			return NetworkAccess.Local;
		}
		catch { return NetworkAccess.Unknown; }
	}

	private static IEnumerable<ConnectionProfile> GetConnectionProfiles()
	{
		var profiles = new List<ConnectionProfile>();
		try
		{
			var netDir = "/sys/class/net";
			if (!Directory.Exists(netDir))
				return profiles;

			// Interfaces that are up (not the loopback) and report a hardware type.
			var up = Directory.GetDirectories(netDir)
				.Where(dir => Path.GetFileName(dir) != "lo")
				.Where(dir => File.Exists(Path.Combine(dir, "operstate")) && File.ReadAllText(Path.Combine(dir, "operstate")).Trim() == "up")
				.Where(dir => File.Exists(Path.Combine(dir, "type")));
			foreach (var dir in up)
			{
				var typeVal = File.ReadAllText(Path.Combine(dir, "type")).Trim();

				// Check if wireless (has /sys/class/net/<if>/wireless or /sys/class/net/<if>/phy80211)
				if (Directory.Exists(Path.Combine(dir, "wireless")) || Directory.Exists(Path.Combine(dir, "phy80211")))
					profiles.Add(ConnectionProfile.WiFi);
				else if (typeVal == "1") // Ethernet
					profiles.Add(ConnectionProfile.Ethernet);
				else
					profiles.Add(ConnectionProfile.Unknown);
			}
		}
		catch { }
		return profiles.Distinct();
	}
}
