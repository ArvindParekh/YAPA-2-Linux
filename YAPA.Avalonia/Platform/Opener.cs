using System;

namespace YAPA.Avalonia.Platform;

/// <summary>The desktop's "open this with its usual app" command: xdg-open on Linux, open on macOS.</summary>
public static class Opener
{
    public static string Command => OperatingSystem.IsMacOS() ? "/usr/bin/open" : "xdg-open";
}
