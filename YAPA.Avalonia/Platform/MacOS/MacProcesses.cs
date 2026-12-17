using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace YAPA.Avalonia.Platform.MacOS;

/// <summary>Every process's id and executable path through libproc, macOS's stand-in for walking /proc.</summary>
[SupportedOSPlatform("macos")]
internal static class MacProcesses
{
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";
    private const int MaxPath = 4096; // PROC_PIDPATHINFO_MAXSIZE

    [DllImport(LibSystem)] private static extern int proc_listallpids(int[]? buffer, int bufferSize);
    [DllImport(LibSystem)] private static extern int proc_pidpath(int pid, byte[] buffer, uint bufferSize);

    public static IEnumerable<string> Ids()
    {
        // The first call counts; the list can grow before the second, so leave room.
        var count = proc_listallpids(null, 0);
        if (count <= 0) return [];
        var pids = new int[count + 64];
        var found = proc_listallpids(pids, pids.Length * sizeof(int));
        if (found <= 0) return [];
        var ids = new List<string>(found);
        for (var i = 0; i < Math.Min(found, pids.Length); i++)
            if (pids[i] > 0) ids.Add(pids[i].ToString(CultureInfo.InvariantCulture));
        return ids;
    }

    /// <summary>The executable's full path; null when the process is gone or belongs to someone else.</summary>
    public static string? Program(string pid)
    {
        if (!int.TryParse(pid, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;
        var buffer = new byte[MaxPath];
        var length = proc_pidpath(id, buffer, (uint)buffer.Length);
        return length > 0 ? Encoding.UTF8.GetString(buffer, 0, length) : null;
    }
}
