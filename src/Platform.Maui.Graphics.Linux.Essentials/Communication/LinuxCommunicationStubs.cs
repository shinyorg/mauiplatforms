// Adapted from dotnet/maui-labs (platforms/Linux.Gtk4/src/Linux.Gtk4.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using Microsoft.Maui.ApplicationModel.Communication;

namespace Microsoft.Maui.Essentials.MauiGraphics.Linux.Communication;

public class LinuxContacts : IContacts
{
	public Task<Contact?> PickContactAsync() =>
		throw new PlatformNotSupportedException("Contacts are not available on Linux desktop.");

	public Task<IEnumerable<Contact>> GetAllAsync(CancellationToken cancellationToken = default) =>
		throw new PlatformNotSupportedException("Contacts are not available on Linux desktop.");
}
