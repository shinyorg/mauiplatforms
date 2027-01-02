using Microsoft.Maui.Platform.Win32;
using System.Net.NetworkInformation;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Networking;

namespace Microsoft.Maui.Essentials.Drawn.Windows;

/// <summary>
/// Network state from the operating system's interfaces (System.Net.NetworkInformation). An interface that is up and
/// has a default gateway counts as Internet access (Windows' own connectivity probe isn't consulted); changes are
/// reported on the UI thread when an address changes.
/// </summary>
sealed class ConnectivityImplementation : IConnectivity
{
	event EventHandler<ConnectivityChangedEventArgs>? _changed;
	(NetworkAccess Access, string Profiles) _last;

	static IEnumerable<NetworkInterface> ActiveInterfaces()
	{
		try
		{
			return NetworkInterface.GetAllNetworkInterfaces()
				.Where(n => n.OperationalStatus == OperationalStatus.Up
					&& n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
				.ToList();
		}
		catch (NetworkInformationException)
		{
			return [];
		}
	}

	static bool HasGateway(NetworkInterface network)
	{
		try
		{
			return network.GetIPProperties().GatewayAddresses.Any(g => !g.Address.Equals(System.Net.IPAddress.Any) && !g.Address.Equals(System.Net.IPAddress.IPv6Any));
		}
		catch (NetworkInformationException)
		{
			return false;
		}
	}

	public NetworkAccess NetworkAccess
	{
		get
		{
			var active = ActiveInterfaces().ToList();
			if (active.Count == 0)
				return NetworkAccess.None;
			return active.Any(HasGateway) ? NetworkAccess.Internet : NetworkAccess.Local;
		}
	}

	public IEnumerable<ConnectionProfile> ConnectionProfiles => ActiveInterfaces()
		.Select(n => n.NetworkInterfaceType switch
		{
			NetworkInterfaceType.Wireless80211 => ConnectionProfile.WiFi,
			NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.Ethernet3Megabit => ConnectionProfile.Ethernet,
			NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => ConnectionProfile.Cellular,
			_ => ConnectionProfile.Unknown,
		})
		.Distinct()
		.ToList();

	public event EventHandler<ConnectivityChangedEventArgs> ConnectivityChanged
	{
		add
		{
			if (_changed is null)
			{
				_last = Snapshot();
				NetworkChange.NetworkAddressChanged += OnNetworkChanged;
				NetworkChange.NetworkAvailabilityChanged += OnAvailabilityChanged;
			}
			_changed += value;
		}
		remove
		{
			_changed -= value;
			if (_changed is null)
			{
				NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
				NetworkChange.NetworkAvailabilityChanged -= OnAvailabilityChanged;
			}
		}
	}

	(NetworkAccess, string) Snapshot() => (NetworkAccess, string.Join(",", ConnectionProfiles));

	void OnAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e) => OnNetworkChanged(sender, EventArgs.Empty);

	// NetworkChange raises on a thread-pool thread.
	void OnNetworkChanged(object? sender, EventArgs e)
	{
		var now = Snapshot();
		if (now == _last)
			return;
		_last = now;
		var args = new ConnectivityChangedEventArgs(now.Item1, ConnectionProfiles);
		AppWindows.Post(() => _changed?.Invoke(this, args));
	}
}

/// <summary>The system clipboard's text (CF_UNICODETEXT).</summary>
sealed class ClipboardImplementation : IClipboard
{
	event EventHandler<EventArgs>? _changed;

	public bool HasText => WindowsClipboardText.HasText;

	public Task<string?> GetTextAsync() => Task.FromResult(WindowsClipboardText.Get(AppWindows.Handle));

	public Task SetTextAsync(string? text)
	{
		WindowsClipboardText.Set(AppWindows.Handle, text);
		// Only this app's own changes are reported (AddClipboardFormatListener would add other apps').
		_changed?.Invoke(this, EventArgs.Empty);
		return Task.CompletedTask;
	}

	public event EventHandler<EventArgs> ClipboardContentChanged
	{
		add => _changed += value;
		remove => _changed -= value;
	}
}
