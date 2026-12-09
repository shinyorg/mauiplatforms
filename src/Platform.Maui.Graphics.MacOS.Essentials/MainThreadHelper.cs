// Adapted from dotnet/maui-labs (platforms/MacOS/src/MacOS.Essentials), MIT License,
// Copyright (c) .NET Foundation and Contributors.

using Foundation;
using CoreFoundation;
using Microsoft.Maui.ApplicationModel;

namespace Microsoft.Maui.Essentials.MauiGraphics.MacOS;

/// <summary>
/// Main-thread helper that uses MAUI's dispatcher bridge and retains a fallback for
/// applications running against older MAUI 10 packages.
/// </summary>
static class MainThreadHelper
{
    public static bool IsMainThread
    {
        get
        {
            return MainThread.IsMainThread;
        }
    }

    public static void BeginInvokeOnMainThread(Action action)
    {
        MainThread.BeginInvokeOnMainThread(action);
    }
}
