// Adapted from dotnet/maui-labs (platforms/MacOS/src/MacOS.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using Microsoft.Maui.Devices;

namespace Microsoft.Maui.Essentials.MauiGraphics.MacOS;

class FlashlightImplementation : IFlashlight
{
	public bool IsSupported => false;

	public Task<bool> IsSupportedAsync() => Task.FromResult(false);

	public Task TurnOnAsync()
		=> throw new NotSupportedException("Flashlight is not available on macOS.");

	public Task TurnOffAsync()
		=> throw new NotSupportedException("Flashlight is not available on macOS.");
}
