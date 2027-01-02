using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using Microsoft.Maui.Platform.Web.WebOS.Interop;

namespace Microsoft.Maui.Platform.Web.WebOS;

/// <summary>The LG remote's keys beyond the arrows, OK and Back (which move focus, press and go back by themselves).</summary>
public enum WebOSKey
{
	/// <summary>The red colour key.</summary>
	Red,
	/// <summary>The green colour key.</summary>
	Green,
	/// <summary>The yellow colour key.</summary>
	Yellow,
	/// <summary>The blue colour key.</summary>
	Blue,
	/// <summary>Play.</summary>
	Play,
	/// <summary>Pause.</summary>
	Pause,
	/// <summary>Play/pause (one key for both, on remotes that have it).</summary>
	PlayPause,
	/// <summary>Stop.</summary>
	Stop,
	/// <summary>Rewind.</summary>
	Rewind,
	/// <summary>Fast forward.</summary>
	FastForward,
	/// <summary>Channel up.</summary>
	ChannelUp,
	/// <summary>Channel down.</summary>
	ChannelDown,
	/// <summary>Info.</summary>
	Info,
}

/// <summary>A remote key press; set <see cref="Handled"/> to keep the TV's own handling of it (if any) from running.</summary>
public sealed class WebOSKeyEventArgs(WebOSKey key) : EventArgs
{
	/// <summary>The key.</summary>
	public WebOSKey Key { get; } = key;

	/// <summary>Whether the app handled the key.</summary>
	public bool Handled { get; set; }
}

/// <summary>
/// An LG webOS TV app's remote and lifecycle. Referencing Platform.Maui.Web.WebOS is all the remote needs: arrows move
/// focus, OK presses the focused view and Back goes back (closing a dialog or popup first, leaving the app from its
/// first page). This class adds the colour and media keys, and leaving the app from code.
/// </summary>
public static class WebOSRemote
{
	static EventHandler<WebOSKeyEventArgs>? _keyPressed;
	static bool _listening;

	/// <summary>True when the app runs on a webOS TV (or the webOS TV simulator), false in other browsers.</summary>
	public static bool IsWebOS
		=> OperatingSystem.IsBrowser()
			&& (JSHost.GlobalThis.HasProperty("PalmSystem")
				|| JSHost.GlobalThis.GetPropertyAsJSObject("navigator")?.GetPropertyAsString("userAgent") is { } agent
					&& (agent.Contains("Web0S", StringComparison.Ordinal) || agent.Contains("webOS", StringComparison.Ordinal)));

	/// <summary>A colour or media key was pressed (on the UI thread).</summary>
	public static event EventHandler<WebOSKeyEventArgs>? KeyPressed
	{
		add
		{
			_keyPressed += value;
			if (!_listening && OperatingSystem.IsBrowser())
			{
				_listening = true;
				_ = ListenAsync();
			}
		}
		remove => _keyPressed -= value;
	}

	/// <summary>
	/// Styles the ring the focused view gets: its colour and width in pixels, or no ring with a null colour (for an app that
	/// shows focus itself, with VisualStateManager's Focused state). The default is a 4px blue ring.
	/// </summary>
	public static async Task SetFocusRingAsync(Color? color, double width = 4)
	{
		if (!OperatingSystem.IsBrowser())
			return;
		await WebOSJs.EnsureLoadedAsync();
		WebOSJs.SetFocusRing(color is null ? "" : Css(color), width);
	}

	static string Css(Color color)
		=> string.Create(CultureInfo.InvariantCulture,
			$"rgba({Math.Round(color.Red * 255)}, {Math.Round(color.Green * 255)}, {Math.Round(color.Blue * 255)}, {color.Alpha})");

	/// <summary>Leaves the app for the TV's home screen, as Back does from the app's first page.</summary>
	public static async Task ExitAsync()
	{
		if (!OperatingSystem.IsBrowser())
			return;
		await WebOSJs.EnsureLoadedAsync();
		WebOSJs.Exit();
	}

	static async Task ListenAsync()
	{
		await WebOSJs.EnsureLoadedAsync();
		WebOSJs.SetKeyListener(OnKey);
	}

	static bool OnKey(string name)
	{
		WebOSKey? key = name switch
		{
			"Red" => WebOSKey.Red,
			"Green" => WebOSKey.Green,
			"Yellow" => WebOSKey.Yellow,
			"Blue" => WebOSKey.Blue,
			"Play" => WebOSKey.Play,
			"Pause" => WebOSKey.Pause,
			"PlayPause" => WebOSKey.PlayPause,
			"Stop" => WebOSKey.Stop,
			"Rewind" => WebOSKey.Rewind,
			"FastForward" => WebOSKey.FastForward,
			"ChannelUp" => WebOSKey.ChannelUp,
			"ChannelDown" => WebOSKey.ChannelDown,
			"Info" => WebOSKey.Info,
			_ => null,
		};
		if (key is not { } pressed || _keyPressed is not { } handlers)
			return false;
		var args = new WebOSKeyEventArgs(pressed);
		handlers(null, args);
		return args.Handled;
	}
}
