// Adapted from dotnet/maui-labs (platforms/MacOS/src/MacOS.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using Microsoft.Maui.Devices;

namespace Microsoft.Maui.Essentials.MauiGraphics.MacOS;

class VibrationImplementation : IVibration
{
	// macOS does not have a vibration motor on most hardware.
	// NSHapticFeedbackManager exists on some MacBooks with Force Touch trackpads
	// but it's not a general vibration API. We report as unsupported.
	public bool IsSupported => false;

	public void Vibrate() { }

	public void Vibrate(TimeSpan duration) { }

	public void Cancel() { }
}
