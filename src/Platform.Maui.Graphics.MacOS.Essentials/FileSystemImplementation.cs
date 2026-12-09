// Adapted from dotnet/maui-labs (platforms/MacOS/src/MacOS.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using System.IO;
using Foundation;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Essentials.MauiGraphics.MacOS;

class FileSystemImplementation : IFileSystem
{
    public string CacheDirectory =>
        GetDirectory(NSSearchPathDirectory.CachesDirectory);

    public string AppDataDirectory =>
        GetDirectory(NSSearchPathDirectory.LibraryDirectory);

    public Task<Stream> OpenAppPackageFileAsync(string filename)
    {
        var file = GetFullAppPackageFilePath(filename);
        return Task.FromResult((Stream)File.OpenRead(file));
    }

    public Task<bool> AppPackageFileExistsAsync(string filename)
    {
        var file = GetFullAppPackageFilePath(filename);
        return Task.FromResult(File.Exists(file));
    }

    static string GetFullAppPackageFilePath(string filename)
    {
        ArgumentNullException.ThrowIfNull(filename);
        filename = filename.Replace('\\', '/');
        var root = Path.Combine(NSBundle.MainBundle.BundlePath, "Contents", "Resources");
        return Path.Combine(root, filename);
    }

    static string GetDirectory(NSSearchPathDirectory directory)
    {
        var dirs = NSSearchPath.GetDirectories(directory, NSSearchPathDomain.User);
        return dirs?.Length > 0 ? dirs[0] : string.Empty;
    }
}
