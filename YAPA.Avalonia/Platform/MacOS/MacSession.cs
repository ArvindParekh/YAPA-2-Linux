using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

namespace YAPA.Avalonia.Platform.MacOS;

/// <summary>The login session's state: whether the screen is locked, and whether something holds the display awake.</summary>
[SupportedOSPlatform("macos")]
internal static class MacSession
{
    private const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";

    private static readonly IntPtr ScreenIsLocked = ObjC.CFStringConstant("CGSSessionScreenIsLocked");
    private static readonly IntPtr PreventDisplaySleep = ObjC.CFStringConstant("PreventUserIdleDisplaySleep");

    [DllImport(ObjC.ApplicationServices)] private static extern IntPtr CGSessionCopyCurrentDictionary();
    [DllImport(IOKit)] private static extern int IOPMCopyAssertionsStatus(out IntPtr status);

    /// <summary>The lock screen is up.</summary>
    public static bool IsScreenLocked()
    {
        var session = CGSessionCopyCurrentDictionary();
        // No dictionary: no window-server session to ask (a CI runner, ssh). Not a reason to pause anything.
        if (session == IntPtr.Zero) return false;
        try { return ObjC.ToBool(ObjC.CFDictionaryGetValue(session, ScreenIsLocked)); }
        finally { ObjC.CFRelease(session); }
    }

    /// <summary>
    /// Something keeps the display from sleeping for idleness: a playing video in any browser, a call, a
    /// presentation. macOS's counterpart of GNOME's idle inhibitor, which is what the journal asks on Linux.
    /// </summary>
    public static bool DisplayHeldAwake()
    {
        if (IOPMCopyAssertionsStatus(out var status) != 0 || status == IntPtr.Zero) return false;
        try { return ObjC.ToLong(ObjC.CFDictionaryGetValue(status, PreventDisplaySleep)) is > 0; }
        finally { ObjC.CFRelease(status); }
    }
}

/// <summary>
/// Screen lock for <see cref="ISessionMonitor"/>, looked at every couple of seconds: macOS posts the lock
/// as a distributed notification only to a running AppKit run loop, and a poll of one dictionary costs
/// nothing and can't miss a change. Sleep isn't reported: the engine's clock (mach_absolute_time) already
/// stops while the Mac sleeps, which is all the Linux sleep signal was for.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed class MacSessionMonitor : ISessionMonitor
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(2);
    private Timer? _timer;
    private bool? _locked;

    public Task StartAsync()
    {
        _timer ??= new Timer(_ => Check(), null, TimeSpan.Zero, Every);
        return Task.CompletedTask;
    }

    private void Check()
    {
        bool locked;
        try { locked = MacSession.IsScreenLocked(); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            Trace.WriteLine($"[mac] screen lock unavailable: {e.Message}");
            _timer?.Dispose();
            return;
        }
        if (_locked == locked) return;
        var first = _locked == null;
        _locked = locked;
        // The first look only sets the baseline, as the D-Bus monitor's initial read does.
        if (!first || locked) ScreenLockedChanged?.Invoke(locked);
    }

    public event Action<bool>? ScreenLockedChanged;

#pragma warning disable CS0067 // never raised: see the summary
    public event Action<bool>? SleepingChanged;
#pragma warning restore CS0067

    public void Dispose() => _timer?.Dispose();
}
