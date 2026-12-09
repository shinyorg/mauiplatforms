// Adapted from dotnet/maui-labs (platforms/MacOS/src/MacOS.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using Microsoft.Maui.ApplicationModel.Communication;

namespace Microsoft.Maui.Essentials.MauiGraphics.MacOS;

class SmsImplementation : ISms
{
	public bool IsComposeSupported => false;

	public Task ComposeAsync(SmsMessage? message)
		=> throw new NotSupportedException("SMS is not available on macOS.");
}
