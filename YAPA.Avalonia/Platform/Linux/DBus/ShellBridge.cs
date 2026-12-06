using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Tmds.DBus.Protocol;
using YAPA.Avalonia.Platform.Linux.X11;

namespace YAPA.Avalonia.Platform.Linux.DBus;

/// <summary>
/// The app's side of YAPA's GNOME Shell extension (packaging/gnome-shell-extension), for what a Wayland
/// session keeps from an X11 client: the window in front (Your day's recording), where the pointer is and
/// whether a button is down (the companion's eyes, closing the command bar on a click elsewhere) and where
/// the shell's own clickable chrome is (keeping the timer out of the dock). Idle time comes from Mutter's
/// own IdleMonitor, which needs no extension. Everything answers null or empty when the extension isn't
/// there, so callers degrade the way they do off Linux.
/// </summary>
public sealed class ShellBridge : IDisposable
{
    public const string BusName = "io.github.yapa2.Shell";
    private const string Path = "/io/github/yapa2/Shell";
    private const string Interface = "io.github.yapa2.Shell1";
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(400);

    private readonly ReconnectingBus? _bus;

    private ShellBridge(string address) => _bus = new ReconnectingBus("session", address, _ => Task.CompletedTask, DBusPolicy.Default);

    private static readonly Lazy<ShellBridge?> SharedInstance = new(() =>
        IsWaylandSession && DBusAddress.Session is { Length: > 0 } address ? new ShellBridge(address) : null);

    /// <summary>One for the app on a Wayland session; null on X11 (the X11 code does it all there).</summary>
    public static ShellBridge? Shared => SharedInstance.Value;

    public static bool IsWaylandSession => OperatingSystem.IsLinux() && !X11Session.IsX11Desktop
        && (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))
            || string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the extension is running (its name has an owner on the session bus).</summary>
    public async Task<bool> IsAvailableAsync()
    {
        if (await Connection().ConfigureAwait(false) is not { } c) return false;
        try
        {
            return await c.CallMethodAsync(Message(c, "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameHasOwner", BusName),
                static (m, _) => m.GetBodyReader().ReadBool()).WaitAsync(Timeout).ConfigureAwait(false);
        }
        catch (Exception e) when (e is DBusErrorReplyException or TimeoutException or DBusConnectionClosedException)
        {
            return false;
        }
    }

    /// <summary>Says in the log whether the extension answers, and what it sees: for "why isn't X working on Wayland".</summary>
    public async Task LogStatusAsync()
    {
        if (!await IsAvailableAsync().ConfigureAwait(false))
        {
            System.Diagnostics.Trace.WriteLine("[wayland] YAPA's GNOME Shell extension isn't running: no window recording, dock avoidance or outside clicks until it's enabled (log out and in once after installing)");
            return;
        }
        var focus = await FocusAsync().ConfigureAwait(false);
        var pointer = await PointerAsync().ConfigureAwait(false);
        var chrome = await ChromeAsync().ConfigureAwait(false);
        var idle = await IdleAsync().ConfigureAwait(false);
        System.Diagnostics.Trace.WriteLine($"[wayland] shell extension answers: focus {(focus == null ? "none" : $"'{focus.Class}'")}, pointer {(pointer is { } p ? p.At.ToString() : "?")}, {chrome.Count} chrome areas, idle {(idle is { } i ? $"{i.TotalSeconds:0} s" : "?")}");
    }

    /// <summary>The window in front, as the recorder knows windows; null for the shell, the desktop or none.</summary>
    public async Task<ActiveWindow?> FocusAsync()
    {
        var reply = await CallAsync("GetFocus", static (m, _) =>
        {
            var r = m.GetBodyReader();
            var wmClass = r.ReadString();
            var appId = r.ReadString();
            var title = r.ReadString();
            var pid = r.ReadUInt32();
            var desktop = r.ReadBool();
            return (wmClass, appId, title, pid, desktop);
        }).ConfigureAwait(false);
        var w = reply.Value;
        if (!reply.Ok || w.desktop || (w.wmClass.Length == 0 && w.appId.Length == 0)) return null;
        // Wayland windows have no WM_CLASS instance: the app id stands in for both halves.
        var name = w.wmClass.Length > 0 ? w.wmClass : w.appId;
        return new ActiveWindow(name, w.appId.Length > 0 ? w.appId : name, w.title, (int)w.pid);
    }

    /// <summary>The pointer in screen pixels, and whether any of the first three buttons is down.</summary>
    public async Task<(PixelPoint At, bool Pressed)?> PointerAsync()
    {
        var reply = await CallAsync("GetPointer", static (m, _) =>
        {
            var r = m.GetBodyReader();
            return (r.ReadInt32(), r.ReadInt32(), r.ReadUInt32());
        }).ConfigureAwait(false);
        return reply.Ok ? (new PixelPoint(reply.Value.Item1, reply.Value.Item2), (reply.Value.Item3 & 0x700) != 0) : null;
    }

    /// <summary>Where the shell takes clicks for itself (the top bar, the dock), in screen pixels.</summary>
    public async Task<IReadOnlyList<PixelRect>> ChromeAsync()
    {
        var reply = await CallAsync("GetChrome", static (m, _) =>
        {
            var r = m.GetBodyReader();
            var rects = new List<PixelRect>();
            var end = r.ReadArrayStart(DBusType.Struct);
            while (r.HasNext(end))
            {
                r.AlignStruct();
                rects.Add(new PixelRect(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32()));
            }
            return rects;
        }).ConfigureAwait(false);
        return reply.Ok ? reply.Value : Array.Empty<PixelRect>();
    }

    /// <summary>How long since the last input anywhere in the session (Mutter's IdleMonitor; no extension needed).</summary>
    public async Task<TimeSpan?> IdleAsync()
    {
        if (await Connection().ConfigureAwait(false) is not { } c) return null;
        try
        {
            var ms = await c.CallMethodAsync(Message(c, "org.gnome.Mutter.IdleMonitor", "/org/gnome/Mutter/IdleMonitor/Core", "org.gnome.Mutter.IdleMonitor", "GetIdletime"),
                static (m, _) => m.GetBodyReader().ReadUInt64()).WaitAsync(Timeout).ConfigureAwait(false);
            return TimeSpan.FromMilliseconds(ms);
        }
        catch (Exception e) when (e is DBusErrorReplyException or TimeoutException or DBusConnectionClosedException)
        {
            return null;
        }
    }

    /// <summary>A method of the extension's; Ok is false when it couldn't answer.</summary>
    private async Task<(bool Ok, T Value)> CallAsync<T>(string member, MessageValueReader<T> read)
    {
        if (await Connection().ConfigureAwait(false) is not { } c) return default;
        try
        {
            return (true, await c.CallMethodAsync(Message(c, BusName, Path, Interface, member), read).WaitAsync(Timeout).ConfigureAwait(false));
        }
        catch (Exception e) when (e is DBusErrorReplyException or TimeoutException or DBusConnectionClosedException)
        {
            // Not installed, not enabled yet (it needs one log-in), or refused us: as if there were nothing to know.
            return default;
        }
    }

    private async Task<DBusConnection?> Connection() => _bus == null ? null : await _bus.GetAsync().ConfigureAwait(false);

    private static MessageBuffer Message(DBusConnection connection, string service, string path, string iface, string member, string? argument = null)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(service, path, iface, member, argument is null ? null : "s");
        if (argument != null) writer.WriteString(argument);
        return writer.CreateMessage();
    }

    public void Dispose() => _bus?.Dispose();
}
