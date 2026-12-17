using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Platform;
using YAPA.Avalonia.Platform.Linux.X11;
using YAPA.Avalonia.Platform.MacOS;

namespace YAPA.Avalonia.Platform;

/// <summary>
/// One door to the window manager for YAPA's windows, whichever OS is underneath: X11 by its window id,
/// AppKit by its NSWindow. Each call is a no-op on a window that has neither (not yet shown, or another
/// platform), so callers don't need to know which one they're on.
/// </summary>
public static class NativeWindow
{
    /// <summary>Clicks outside <paramref name="regions"/> (window pixels) go to whatever is underneath; null takes them all again.</summary>
    public static void SetInputRegion(Window window, IReadOnlyList<(int X, int Y, int Width, int Height)>? regions)
    {
        switch (window.TryGetPlatformHandle())
        {
            case { HandleDescriptor: "XID", Handle: var xid } when xid != IntPtr.Zero:
                if (regions == null) X11Window.SetInputRegion(xid, ((int X, int Y, int Width, int Height)?)null);
                else X11Window.SetInputRegion(xid, regions);
                break;
            case IMacOSTopLevelPlatformHandle mac when OperatingSystem.IsMacOS() && mac.NSWindow != IntPtr.Zero:
                MacWindow.SetInputRegion(window, mac.NSWindow, regions);
                break;
        }
    }

    public static void SetInputRegion(Window window, (int X, int Y, int Width, int Height) region)
        => SetInputRegion(window, [region]);

    /// <summary>
    /// Above others, out of the taskbar (or window cycling), on all workspaces if asked, without a
    /// compositor shadow: what every floating YAPA window wants before it maps.
    /// </summary>
    public static void ApplyFloating(Window window, bool onAllWorkspaces)
    {
        switch (window.TryGetPlatformHandle())
        {
            case { HandleDescriptor: "XID", Handle: var xid } when xid != IntPtr.Zero:
                X11Window.SuppressCompositorShadow(xid);
                X11Window.SetAbove(xid, true);
                X11Window.SetSkipTaskbar(xid, true);
                X11Window.SetOnAllWorkspaces(xid, onAllWorkspaces);
                break;
            case IMacOSTopLevelPlatformHandle mac when OperatingSystem.IsMacOS() && mac.NSWindow != IntPtr.Zero:
                MacWindow.SuppressShadow(mac.NSWindow);
                MacWindow.SetAbove(mac.NSWindow, true);
                MacWindow.SetSkipCycle(mac.NSWindow, true);
                MacWindow.SetOnAllSpaces(mac.NSWindow, onAllWorkspaces);
                MacWindow.SetStationary(mac.NSWindow, true);
                break;
        }
    }

    /// <summary>The AppKit window behind an Avalonia one, or zero (not shown yet, or not macOS).</summary>
    internal static IntPtr NSWindowOf(Window window)
        => window.TryGetPlatformHandle() is IMacOSTopLevelPlatformHandle mac ? mac.NSWindow : IntPtr.Zero;
}
