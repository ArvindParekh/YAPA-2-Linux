using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace YAPA.Avalonia.Diagnostics;

/// <summary>
/// Quitting must end the process, whatever a disposal waits on (an audio thread, a D-Bus call,
/// a child process). Armed when the user quits: if the process is still there after the limit,
/// it says so in the log and leaves at once. By then the timer is saved and the windows are gone.
/// </summary>
public static class ShutdownWatchdog
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    private static int _armed;

    public static void Arm()
    {
        if (Interlocked.Exchange(ref _armed, 1) != 0) return;
        var thread = new Thread(() =>
        {
            Thread.Sleep(Limit);
            Trace.WriteLine($"[app] still shutting down after {Limit.TotalSeconds:0} s; leaving now");
            // Not Environment.Exit: that runs exit handlers, which may wait on whatever is stuck.
            if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) _exit(0);
            Environment.Exit(0);
        })
        {
            IsBackground = true, // a normal exit doesn't wait for it
            Name = "shutdown watchdog",
        };
        thread.Start();
    }

    [DllImport("libc", EntryPoint = "_exit")]
    private static extern void _exit(int status);
}
