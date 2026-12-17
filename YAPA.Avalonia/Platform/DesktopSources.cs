using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Threading;
using YAPA.Avalonia.Platform.Linux.DBus;
using YAPA.Avalonia.Platform.Linux.X11;

namespace YAPA.Avalonia.Platform;

/// <summary>The window in front and how long since the last input: what Your day's recording samples.</summary>
public interface IActiveWindowSource : IDisposable
{
    /// <summary>The window in front, or null (the desktop, the shell, nothing). Called off the UI thread.</summary>
    ActiveWindow? Current();

    /// <summary>Time since the last keyboard or mouse input; null when it can't be told.</summary>
    TimeSpan? Idle();
}

/// <summary>Notices a mouse press anywhere outside an area (a popover closing on a click elsewhere).</summary>
public interface IPointerWatch : IDisposable
{
    /// <param name="inside">Where presses are welcome, in screen pixels; asked at each press.</param>
    /// <param name="outside">Called (on the UI thread) for a press anywhere else.</param>
    void Start(Func<PixelRect> inside, Action outside);

    void Stop();
}

/// <summary>
/// Picks the way to see the desktop for the session: X11 directly on an X11 session; YAPA's GNOME Shell
/// extension (<see cref="ShellBridge"/>) on Wayland, where an X11 client sees only its own windows.
/// </summary>
public static class DesktopSources
{
    public static IActiveWindowSource? ActiveWindow()
    {
        if (OperatingSystem.IsMacOS()) return MacOS.MacActiveWindow.TryCreate();
        if (X11ActiveWindow.TryCreate() is { } x11) return x11;
        return ShellBridge.Shared is { } bridge ? new ShellWindowSource(bridge) : null;
    }

    /// <remarks>
    /// None on macOS: a press anywhere outside YAPA's window makes another window key, and the panels that
    /// ask for this already close when they stop being the key window.
    /// </remarks>
    public static IPointerWatch? PointerWatch()
    {
        if (X11Session.IsX11Desktop) return X11PointerWatch.TryCreate();
        return ShellBridge.Shared is { } bridge ? new ShellPointerWatch(bridge) : null;
    }

    private static PixelPoint? _pointer;
    private static long _pointerAsked;

    /// <summary>
    /// Where the pointer is on the screen, wherever it is. On Wayland the extension is asked in the
    /// background and the last answer returned, so a caller at frame rate never waits on the bus.
    /// </summary>
    public static PixelPoint? Pointer()
    {
        if (OperatingSystem.IsMacOS()) return MacOS.MacPointer.Read();
        if (ShellBridge.Shared is not { } bridge) return X11PointerLocator.Shared?.Read();
        var now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _pointerAsked) > 80)
        {
            Interlocked.Exchange(ref _pointerAsked, now);
            _ = Task.Run(async () =>
            {
                if (await bridge.PointerAsync().ConfigureAwait(false) is { } p) _pointer = p.At;
            });
        }
        return _pointer;
    }
}

/// <summary>The window in front and idle time on Wayland: the extension and Mutter's IdleMonitor.</summary>
internal sealed class ShellWindowSource(ShellBridge bridge) : IActiveWindowSource
{
    // The recorder samples on the thread pool, so waiting for the reply here holds up nobody.
    public ActiveWindow? Current() => bridge.FocusAsync().GetAwaiter().GetResult();

    public TimeSpan? Idle() => bridge.IdleAsync().GetAwaiter().GetResult();

    public void Dispose() { }
}

/// <summary>
/// A press outside an area on Wayland: the extension reports the pointer and its buttons, asked a few
/// times a second only while started (as the X11 watch reads XQueryPointer).
/// </summary>
internal sealed class ShellPointerWatch : IPointerWatch
{
    private readonly ShellBridge _bridge;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
    private Func<PixelRect>? _inside;
    private Action? _outside;
    private bool _wasPressed = true;
    private bool _asking;

    public ShellPointerWatch(ShellBridge bridge)
    {
        _bridge = bridge;
        _timer.Tick += async (_, _) =>
        {
            if (_asking) return;
            _asking = true;
            try
            {
                if (await _bridge.PointerAsync() is not { } p) return;
                if (p.Pressed && !_wasPressed && _inside is { } inside && !inside().Contains(p.At))
                {
                    _timer.Stop();
                    _outside?.Invoke();
                }
                _wasPressed = p.Pressed;
            }
            finally
            {
                _asking = false;
            }
        };
    }

    public void Start(Func<PixelRect> inside, Action outside)
    {
        _inside = inside;
        _outside = outside;
        // A button already down (the double-click that opened the panel) isn't a new press.
        _wasPressed = true;
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    public void Dispose() => _timer.Stop();
}

/// <summary>
/// Where GNOME Shell takes clicks for itself on Wayland (its top bar, the dock), from the extension,
/// looked at every couple of seconds: chrome moves rarely, and a change is noticed soon enough to step
/// the timer out of its way.
/// </summary>
internal sealed class ShellChromeMonitor(ShellBridge bridge) : IShellInputRegionMonitor
{
    private readonly CancellationTokenSource _stop = new();
    private IReadOnlyList<PixelRect> _current = [];
    private bool _started;

    public IReadOnlyList<PixelRect> Current => _current;

    public event Action? Changed;

    public void Start()
    {
        if (_started) return;
        _started = true;
        _ = Task.Run(async () =>
        {
            while (!_stop.IsCancellationRequested)
            {
                var rects = await bridge.ChromeAsync().ConfigureAwait(false);
                if (!rects.SequenceEqual(_current))
                {
                    _current = rects;
                    Changed?.Invoke();
                }
                try { await Task.Delay(TimeSpan.FromSeconds(2), _stop.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        });
    }

    public void Dispose() => _stop.Cancel();
}
