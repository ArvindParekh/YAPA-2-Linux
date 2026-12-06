using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace YAPA.Avalonia.Platform.Linux;

/// <summary>
/// Steers Avalonia from IBus's D-Bus portal to XIM (IBus's own X input-method server).
/// </summary>
/// <remarks>
/// Avalonia gives every X11 window, popups and menus included, an input context from
/// <c>org.freedesktop.portal.IBus</c>, and closes it with <c>org.freedesktop.IBus.Service.Destroy</c>, which the
/// portal doesn't implement (IBus 1.5.29). So no context is ever closed: each one stays in ibus-portal and
/// ibus-daemon until YAPA quits, when they are all torn down at once, and every window that closes logs a
/// stack trace. XIM contexts belong to the window and go with it (<c>XDestroyIC</c>), and IBus serves XIM on X11
/// (<c>ibus-daemon --xim</c>), so dead keys, compose and CJK input keep working.
///
/// Avalonia reads its choice from the environment once, while the platform starts: <c>AVALONIA_IM_MODULE=xim</c>
/// asks for XIM, and <c>GTK_IM_MODULE=none</c> stops its detection from picking IBus first (it reads GTK's and
/// Qt's variables before XMODIFIERS). Both are put back once the platform is up, so programs YAPA starts
/// (a browser for a link) see the desktop's own settings.
/// </remarks>
internal static class InputMethodSetup
{
    private static readonly Dictionary<string, string?> Saved = new();

    /// <summary>Call before Avalonia starts. Does nothing unless IBus is the input method and XIM can stand in.</summary>
    public static void PreferXim()
    {
        if (!OperatingSystem.IsLinux()) return;
        // Someone chose for Avalonia explicitly; that wins.
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("AVALONIA_IM_MODULE"))) return;
        if (Resolve(Environment.GetEnvironmentVariable) != "ibus") return;
        // XIM is reached through XMODIFIERS; without "@im=" there is no XIM server to fall back to.
        if (Environment.GetEnvironmentVariable("XMODIFIERS")?.Contains("@im=") != true) return;

        Set("AVALONIA_IM_MODULE", "xim");
        Set("GTK_IM_MODULE", "none");
        Trace.WriteLine("[ime] IBus through XIM, not the IBus portal");
    }

    /// <summary>Puts back what <see cref="PreferXim"/> changed; call once the platform has started.</summary>
    public static void Restore()
    {
        foreach (var (name, value) in Saved)
            Environment.SetEnvironmentVariable(name, value);
        Saved.Clear();
    }

    /// <summary>
    /// The input method Avalonia would pick, in its order: its own variable, GTK's, Qt's, then XMODIFIERS'
    /// "@im=". "none" anywhere in the first three means none.
    /// </summary>
    internal static string? Resolve(Func<string, string?> env)
    {
        foreach (var name in new[] { "AVALONIA_IM_MODULE", "GTK_IM_MODULE", "QT_IM_MODULE" })
        {
            var value = env(name);
            if (value == "none") return null;
            if (value is "ibus" or "fcitx" or "fcitx5") return value;
        }
        var modifiers = env("XMODIFIERS");
        var at = modifiers?.IndexOf("@im=", StringComparison.Ordinal) ?? -1;
        if (at < 0) return null;
        var start = at + "@im=".Length;
        var end = modifiers!.IndexOf('@', start);
        return end < 0 ? modifiers[start..] : modifiers[start..end];
    }

    private static void Set(string name, string value)
    {
        Saved.TryAdd(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
    }
}
