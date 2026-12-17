using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace YAPA.Avalonia.Platform;

/// <summary>
/// "Launch at login" through the XDG autostart spec: a desktop entry in
/// ~/.config/autostart. The file itself is the setting, so it stays in sync
/// with GNOME Tweaks and similar tools that edit the same directory.
/// On macOS the same idea with launchd: a LaunchAgent in ~/Library/LaunchAgents,
/// which is also what System Settings → General → Login Items lists and can switch off.
/// </summary>
public static class Autostart
{
    public const string LaunchAgentLabel = "io.github.yapa2";

    private static string LaunchAgentPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents", LaunchAgentLabel + ".plist");

    private static string EntryPath => Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x && Path.IsPathRooted(x)
            ? x
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"),
        "autostart", "yapa2.desktop");

    public static bool IsSupported => (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) && !AppPaths.IsIsolated;

    public static bool IsEnabled => IsSupported && File.Exists(OperatingSystem.IsMacOS() ? LaunchAgentPath : EntryPath);

    public static void SetEnabled(bool enabled, bool startHidden)
    {
        if (!IsSupported) return;
        if (OperatingSystem.IsMacOS())
        {
            SetLaunchAgent(enabled, startHidden);
            return;
        }
        try
        {
            if (!enabled)
            {
                File.Delete(EntryPath);
                return;
            }

            // Prefer the installed launcher so the entry survives reinstalls to a new location.
            var exec = LauncherPath() ?? Environment.ProcessPath ?? "yapa2";
            Directory.CreateDirectory(Path.GetDirectoryName(EntryPath)!);
            AtomicFile.WriteAllText(EntryPath, $"""
                [Desktop Entry]
                Type=Application
                Name=YAPA 2
                Comment=Pomodoro timer
                Exec="{exec}"{(startHidden ? " --hide" : "")}
                Icon=yapa2
                X-GNOME-Autostart-enabled=true
                X-GNOME-Autostart-Delay=3
                NoDisplay=true
                """.Replace("\r", "") + "\n");
        }
        catch (Exception e)
        {
            Trace.WriteLine($"[autostart] {(enabled ? "enable" : "disable")} failed: {e.Message}");
        }
    }

    private static string? LauncherPath()
    {
        foreach (var candidate in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "yapa2"),
                     "/usr/local/bin/yapa2",
                     "/usr/bin/yapa2",
                 })
        {
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    /// <summary>
    /// The agent opens the app through LaunchServices (<c>open -g -a</c>), so at login YAPA starts as the app it
    /// is, not as a child of launchd, and in the background without taking focus. It isn't loaded now: launchd
    /// reads it at the next login, as GNOME reads an autostart entry, and loading it would start a second copy.
    /// </summary>
    private static void SetLaunchAgent(bool enabled, bool startHidden)
    {
        try
        {
            if (!enabled)
            {
                File.Delete(LaunchAgentPath);
                return;
            }
            var arguments = new System.Collections.Generic.List<string>();
            if (BundlePath() is { } bundle) arguments.AddRange(["/usr/bin/open", "-g", "-a", bundle, "--args"]);
            else arguments.Add(Environment.ProcessPath ?? LauncherPath() ?? "yapa2");
            if (startHidden) arguments.Add("--hide");
            var items = string.Concat(arguments.Select(a => $"\n        <string>{System.Security.SecurityElement.Escape(a)}</string>"));
            Directory.CreateDirectory(Path.GetDirectoryName(LaunchAgentPath)!);
            AtomicFile.WriteAllText(LaunchAgentPath, $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0">
                <dict>
                    <key>Label</key>
                    <string>{LaunchAgentLabel}</string>
                    <key>ProgramArguments</key>
                    <array>{items}
                    </array>
                    <key>RunAtLoad</key>
                    <true/>
                    <key>ProcessType</key>
                    <string>Interactive</string>
                </dict>
                </plist>
                """.Replace("\r", "") + "\n");
        }
        catch (Exception e)
        {
            Trace.WriteLine($"[autostart] {(enabled ? "enable" : "disable")} failed: {e.Message}");
        }
    }

    /// <summary>The .app this process runs from (…/YAPA 2.app/Contents/MacOS/YAPA.Avalonia), if any.</summary>
    internal static string? BundlePath()
    {
        var exe = Environment.ProcessPath;
        if (exe == null) return null;
        var macos = Path.GetDirectoryName(exe);
        var contents = macos == null ? null : Path.GetDirectoryName(macos);
        var bundle = contents == null ? null : Path.GetDirectoryName(contents);
        return bundle != null && bundle.EndsWith(".app", StringComparison.Ordinal) && Path.GetFileName(macos) == "MacOS" ? bundle : null;
    }
}
