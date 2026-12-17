using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using YAPA.Avalonia.Platform.Linux.X11;

namespace YAPA.Avalonia.Platform.MacOS;

/// <summary>
/// The window in front and the time since the last input, for Your day, read the way macOS allows:
/// the app from NSWorkspace, its focused window's title through the accessibility API (or, without
/// that permission, from the window list, which names windows when Screen Recording is allowed),
/// and idle time from the HID event source, which needs no permission at all.
/// </summary>
/// <remarks>
/// The fields mean what they mean on X11, so the journal's naming and skipping work unchanged:
/// <see cref="ActiveWindow.Class"/> is the app's name ("Zen", "Claude", "Google Chrome"),
/// <see cref="ActiveWindow.Instance"/> its bundle id and executable path (an agent's Playwright browser
/// runs from ms-playwright, which the journal recognises there).
/// </remarks>
[SupportedOSPlatform("macos")]
internal sealed class MacActiveWindow : IActiveWindowSource
{
    private static readonly IntPtr FocusedWindow = ObjC.CFStringConstant("AXFocusedWindow");
    private static readonly IntPtr TitleAttribute = ObjC.CFStringConstant("AXTitle");
    private static readonly IntPtr OwnerPid = ObjC.CFStringConstant("kCGWindowOwnerPID");
    private static readonly IntPtr Layer = ObjC.CFStringConstant("kCGWindowLayer");
    private static readonly IntPtr WindowName = ObjC.CFStringConstant("kCGWindowName");

    private const uint OnScreenOnly = 1 << 0;            // kCGWindowListOptionOnScreenOnly
    private const uint ExcludeDesktopElements = 1 << 4;  // kCGWindowListExcludeDesktopElements
    private const int HidSystemState = 1;                // kCGEventSourceStateHIDSystemState
    private const uint AnyInput = uint.MaxValue;         // kCGAnyInputEventType

    [DllImport(ObjC.ApplicationServices)] private static extern IntPtr AXUIElementCreateApplication(int pid);
    [DllImport(ObjC.ApplicationServices)] private static extern int AXUIElementCopyAttributeValue(IntPtr element, IntPtr attribute, out IntPtr value);
    [DllImport(ObjC.ApplicationServices)] private static extern int AXUIElementSetMessagingTimeout(IntPtr element, float seconds);
    [DllImport(ObjC.ApplicationServices)] private static extern byte AXIsProcessTrusted();
    [DllImport(ObjC.ApplicationServices)] private static extern byte AXIsProcessTrustedWithOptions(IntPtr options);
    [DllImport(ObjC.ApplicationServices)] private static extern IntPtr CGWindowListCopyWindowInfo(uint options, uint relativeToWindow);
    [DllImport(ObjC.ApplicationServices)] private static extern double CGEventSourceSecondsSinceLastEventType(int source, uint eventType);

    private static bool _asked;

    private MacActiveWindow() { }

    public static MacActiveWindow? TryCreate()
    {
        if (!OperatingSystem.IsMacOS()) return null;
        try
        {
            AskForAccessibilityOnce();
            return new MacActiveWindow();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            Trace.WriteLine($"[mac] active window unavailable: {e.Message}");
            return null;
        }
    }

    /// <summary>Whether YAPA may read other apps' window titles (System Settings → Privacy → Accessibility).</summary>
    public static bool CanReadTitles => OperatingSystem.IsMacOS() && AXIsProcessTrusted() != 0;

    /// <summary>
    /// macOS asks the person once, with a button to the right settings pane; asking again while the
    /// pane is still open would only stack dialogs, so once per launch.
    /// </summary>
    private static unsafe void AskForAccessibilityOnce()
    {
        if (_asked || AXIsProcessTrusted() != 0) return;
        _asked = true;
        var key = ObjC.CFStringConstant("AXTrustedCheckOptionPrompt");
        var yes = *(IntPtr*)ObjC.CfExport("kCFBooleanTrue");
        var options = ObjC.CFDictionaryCreate(IntPtr.Zero, &key, &yes, 1,
            ObjC.CfExport("kCFTypeDictionaryKeyCallBacks"), ObjC.CfExport("kCFTypeDictionaryValueCallBacks"));
        AXIsProcessTrustedWithOptions(options);
        ObjC.CFRelease(options);
        Trace.WriteLine("[journal] asked for Accessibility, to read window titles");
    }

    public ActiveWindow? Current()
    {
        using var pool = ObjC.Pool.Push();
        var workspace = ObjC.Send(ObjC.Class("NSWorkspace"), "sharedWorkspace");
        var app = ObjC.Send(workspace, "frontmostApplication");
        if (app == IntPtr.Zero) return null;
        var pid = (int)ObjC.GetInt(app, "processIdentifier");
        var name = ObjC.ToText(ObjC.Send(app, "localizedName")) ?? "";
        var bundleId = ObjC.ToText(ObjC.Send(app, "bundleIdentifier")) ?? "";
        var executable = ObjC.ToText(ObjC.Send(ObjC.Send(app, "executableURL"), "path")) ?? "";
        var title = AccessibilityTitle(pid) ?? WindowListTitle(pid) ?? "";
        return new ActiveWindow(name.Length > 0 ? name : bundleId, $"{bundleId} {executable}".Trim(), title, pid);
    }

    public TimeSpan? Idle()
    {
        var seconds = CGEventSourceSecondsSinceLastEventType(HidSystemState, AnyInput);
        return double.IsFinite(seconds) && seconds >= 0 ? TimeSpan.FromSeconds(seconds) : null;
    }

    private static string? AccessibilityTitle(int pid)
    {
        if (AXIsProcessTrusted() == 0) return null;
        var app = AXUIElementCreateApplication(pid);
        if (app == IntPtr.Zero) return null;
        try
        {
            // A hung app would otherwise hold the sample for AX's default six seconds.
            AXUIElementSetMessagingTimeout(app, 0.5f);
            if (AXUIElementCopyAttributeValue(app, FocusedWindow, out var window) != 0 || window == IntPtr.Zero) return null;
            try
            {
                if (AXUIElementCopyAttributeValue(window, TitleAttribute, out var title) != 0 || title == IntPtr.Zero) return null;
                try { return ObjC.ToText(title); }
                finally { ObjC.CFRelease(title); }
            }
            finally { ObjC.CFRelease(window); }
        }
        finally { ObjC.CFRelease(app); }
    }

    /// <summary>The frontmost normal-layer window of the app, front to back as the window server lists them.</summary>
    private static string? WindowListTitle(int pid)
    {
        var list = CGWindowListCopyWindowInfo(OnScreenOnly | ExcludeDesktopElements, 0);
        if (list == IntPtr.Zero) return null;
        try
        {
            var count = ObjC.CFArrayGetCount(list);
            for (nint i = 0; i < count; i++)
            {
                var info = ObjC.CFArrayGetValueAtIndex(list, i);
                if (ObjC.ToLong(ObjC.CFDictionaryGetValue(info, OwnerPid)) != pid) continue;
                if (ObjC.ToLong(ObjC.CFDictionaryGetValue(info, Layer)) != 0) continue;
                return ObjC.ToText(ObjC.CFDictionaryGetValue(info, WindowName));
            }
            return null;
        }
        finally { ObjC.CFRelease(list); }
    }

    public void Dispose() { }
}

/// <summary>Where the pointer is, in the same top-left screen space Avalonia gives positions in on macOS (points).</summary>
[SupportedOSPlatform("macos")]
internal static class MacPointer
{
    public static PixelPoint? Read()
    {
        using var pool = ObjC.Pool.Push();
        var mouse = ObjC.GetPoint(ObjC.Class("NSEvent"), "mouseLocation");
        var screens = ObjC.Send(ObjC.Class("NSScreen"), "screens");
        if (screens == IntPtr.Zero || ObjC.GetInt(screens, "count") == 0) return null;
        // AppKit's y runs up from the bottom of the first screen (the one with the menu bar); Avalonia's down from its top.
        var primary = ObjC.GetRect(ObjC.Send(screens, "firstObject"), "frame");
        return new PixelPoint((int)Math.Round(mouse.X), (int)Math.Round(primary.Height - mouse.Y));
    }
}
