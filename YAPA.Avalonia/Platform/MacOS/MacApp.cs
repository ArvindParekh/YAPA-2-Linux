using System;
using System.Runtime.Versioning;

namespace YAPA.Avalonia.Platform.MacOS;

[SupportedOSPlatform("macos")]
internal static class MacApp
{
    // NSActivityUserInitiatedAllowingIdleSystemSleep: the user asked for this work, the Mac may still sleep.
    private const nint UserInitiatedAllowingIdleSleep = 0x00FFFFFF & ~(1 << 20);
    private static IntPtr _activity;

    /// <summary>
    /// Keeps App Nap off. A timer that's out of sight (hidden to the menu bar, behind full-screen apps) is
    /// exactly what App Nap throttles: its timers coalesce by seconds, so an interval would end late and the
    /// ticking would stutter. Held for the life of the process; idle system sleep is still allowed.
    /// </summary>
    public static void PreventAppNap()
    {
        if (_activity != IntPtr.Zero) return;
        using var pool = ObjC.Pool.Push();
        var info = ObjC.Send(ObjC.Class("NSProcessInfo"), "processInfo");
        var token = ObjC.SendInt(info, "beginActivityWithOptions:reason:", UserInitiatedAllowingIdleSleep, ObjC.NSString("A pomodoro timer"));
        _activity = ObjC.Send(token, "retain");
    }
}
