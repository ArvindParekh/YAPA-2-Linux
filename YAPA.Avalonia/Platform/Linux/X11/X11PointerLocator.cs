using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;

namespace YAPA.Avalonia.Platform.Linux.X11;

/// <summary>
/// Where the pointer is on the screen, wherever it is (the companion's eyes follow it). Avalonia only
/// reports the pointer while it's over one of our windows. One XQueryPointer per call on a display of
/// its own; null off X11.
/// </summary>
public sealed class X11PointerLocator : IDisposable
{
    private IntPtr _display;
    private readonly IntPtr _root;

    private X11PointerLocator(IntPtr display)
    {
        _display = display;
        _root = Xlib.XDefaultRootWindow(display);
    }

    private static readonly Lazy<X11PointerLocator?> SharedInstance = new(TryCreate);

    /// <summary>One for the whole app; null where there's no X display.</summary>
    public static X11PointerLocator? Shared => SharedInstance.Value;

    private static X11PointerLocator? TryCreate()
    {
        if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("DISPLAY") is not { Length: > 0 }) return null;
        try
        {
            var display = X11Session.TryOpen(_ => { });
            return display == IntPtr.Zero ? null : new X11PointerLocator(display);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            Trace.WriteLine($"[x11] pointer locator unavailable: {e.Message}");
            return null;
        }
    }

    /// <summary>The pointer in screen pixels, or null if it can't be read.</summary>
    public PixelPoint? Read()
    {
        if (_display == IntPtr.Zero) return null;
        try
        {
            return XQueryPointer(_display, _root, out _, out _, out var x, out var y, out _, out _, out _)
                ? new PixelPoint(x, y)
                : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            _display = IntPtr.Zero;
            return null;
        }
    }

    [DllImport("libX11.so.6")]
    private static extern bool XQueryPointer(IntPtr display, IntPtr window, out IntPtr root, out IntPtr child,
        out int rootX, out int rootY, out int winX, out int winY, out uint mask);

    public void Dispose()
    {
        if (_display == IntPtr.Zero) return;
        X11Session.Close(_display);
        _display = IntPtr.Zero;
    }
}
