// Adapted from dotnet/maui-labs (platforms/MacOS/src/MacOS.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using Microsoft.Maui.ApplicationModel.Communication;

namespace Microsoft.Maui.Essentials.MauiGraphics.MacOS;

class PhoneDialerImplementation : IPhoneDialer
{
	public bool IsSupported => false;

	public void Open(string number)
		=> throw new NotSupportedException("Phone dialer is not available on macOS.");
}
