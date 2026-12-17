using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Avalonia.Threading;

namespace YAPA.Avalonia.Platform.MacOS;

/// <summary>
/// What YAPA's windows ask of the window manager, said to AppKit: the macOS side of
/// <see cref="Linux.X11.X11Window"/>. Called on the UI thread (AppKit's main thread) only.
/// </summary>
[SupportedOSPlatform("macos")]
internal static class MacWindow
{
    // NSWindowCollectionBehavior
    private const nint CanJoinAllSpaces = 1 << 0;
    private const nint MoveToActiveSpace = 1 << 1;
    private const nint Stationary = 1 << 4;
    private const nint IgnoresCycle = 1 << 6;
    private const nint FullScreenAuxiliary = 1 << 8;

    // NSWindowLevel
    private const nint NormalLevel = 0;
    private const nint FloatingLevel = 3;

    // NSApplicationActivationPolicy
    private const nint Regular = 0;
    private const nint Accessory = 1;

    /// <summary>
    /// Above other apps' windows. Floating level, with full-screen auxiliary, so the timer also shows over
    /// an app in full screen (an accessory app's floating window may join a full-screen space).
    /// </summary>
    public static void SetAbove(IntPtr window, bool above)
    {
        ObjC.SendInt(window, "setLevel:", above ? FloatingLevel : NormalLevel);
        Behaviour(window, b => above ? b | FullScreenAuxiliary : b & ~FullScreenAuxiliary);
    }

    /// <summary>On every Space (GNOME's "on all workspaces"), instead of only the one it was opened on.</summary>
    public static void SetOnAllSpaces(IntPtr window, bool onAll)
        => Behaviour(window, b => onAll ? (b | CanJoinAllSpaces) & ~MoveToActiveSpace : b & ~CanJoinAllSpaces);

    /// <summary>
    /// Left where it is by Mission Control and Show Desktop: the macOS counterpart of the X11 desktop
    /// anchor that kept the timer through GNOME's Show Desktop.
    /// </summary>
    public static void SetStationary(IntPtr window, bool stationary)
        => Behaviour(window, b => stationary ? b | Stationary : b & ~Stationary);

    /// <summary>Out of Cmd+` window cycling: macOS has no per-window taskbar entry to drop.</summary>
    public static void SetSkipCycle(IntPtr window, bool skip)
        => Behaviour(window, b => skip ? b | IgnoresCycle : b & ~IgnoresCycle);

    /// <summary>YAPA draws its own shadows; AppKit's would outline the transparent margin.</summary>
    public static void SuppressShadow(IntPtr window) => ObjC.SendBool(window, "setHasShadow:", false);

    /// <summary>
    /// "Show the timer in the dock and Alt+Tab": on macOS the Dock icon and Cmd+Tab belong to the app,
    /// not a window, so this is the app's activation policy. The bundle starts as an accessory
    /// (LSUIElement), like the Linux timer that stays out of the taskbar by default.
    /// </summary>
    public static void SetShowInDock(bool show)
    {
        var app = ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication");
        if (app == IntPtr.Zero) return;
        var wanted = show ? Regular : Accessory;
        if (ObjC.GetInt(app, "activationPolicy") != wanted) ObjC.SendInt(app, "setActivationPolicy:", wanted);
    }

    private static void Behaviour(IntPtr window, Func<nint, nint> change)
    {
        var current = ObjC.GetInt(window, "collectionBehavior");
        var next = change(current);
        if (next != current) ObjC.SendInt(window, "setCollectionBehavior:", next);
    }

    /// <summary>
    /// Clicks outside the given areas go to whatever is underneath: X11's input shape, done the way
    /// AppKit allows. A window either takes the mouse or ignores it as a whole, so while the pointer is
    /// over this window's frame its position is checked against the areas and the window told to ignore
    /// the mouse outside them. Areas are in window pixels from the top left, as for X11.
    /// </summary>
    public static void SetInputRegion(global::Avalonia.Controls.Window owner, IntPtr window, IReadOnlyList<(int X, int Y, int Width, int Height)>? regions)
        => ClickThrough.Set(owner, window, regions);

    private static class ClickThrough
    {
        // Near a window: often enough that a click right after the pointer arrives lands where it should.
        private static readonly TimeSpan Close = TimeSpan.FromMilliseconds(30);
        // Nowhere near one: only to notice the pointer coming.
        private static readonly TimeSpan Far = TimeSpan.FromMilliseconds(250);
        private const double Margin = 48; // points around a frame that count as near

        private sealed class Shaped
        {
            public IntPtr NSWindow;
            public (int X, int Y, int Width, int Height)[] Regions = [];
            public bool? Ignoring;
        }

        // Keyed by the Avalonia window, which says when it closes: the NSWindow behind it is released then,
        // and must not be asked anything again.
        private static readonly Dictionary<global::Avalonia.Controls.Window, Shaped> Windows = new();
        private static DispatcherTimer? _timer;

        public static void Set(global::Avalonia.Controls.Window owner, IntPtr window, IReadOnlyList<(int X, int Y, int Width, int Height)>? regions)
        {
            if (regions == null || regions.Count == 0)
            {
                if (Windows.Remove(owner, out var gone) && gone.Ignoring == true) ObjC.SendBool(gone.NSWindow, "setIgnoresMouseEvents:", false);
                if (Windows.Count == 0) _timer?.Stop();
                return;
            }
            if (!Windows.TryGetValue(owner, out var shaped))
            {
                Windows[owner] = shaped = new Shaped();
                owner.Closed += (_, _) =>
                {
                    Windows.Remove(owner);
                    if (Windows.Count == 0) _timer?.Stop();
                };
            }
            if (shaped.NSWindow != window) shaped.Ignoring = null;
            shaped.NSWindow = window;
            shaped.Regions = [.. regions];
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = Far };
                _timer.Tick += (_, _) => Check();
            }
            _timer.Start();
            Check();
        }

        private static void Check()
        {
            using var pool = ObjC.Pool.Push();
            var mouse = ObjC.GetPoint(ObjC.Class("NSEvent"), "mouseLocation");
            var near = false;
            foreach (var shaped in Windows.Values)
            {
                var window = shaped.NSWindow;
                // A hidden window takes no clicks either way.
                if (!ObjC.GetBool(window, "isVisible")) continue;
                var frame = ObjC.GetRect(window, "frame");
                var scale = ObjC.GetDouble(window, "backingScaleFactor");
                if (scale <= 0) scale = 1;
                // AppKit's screen points run up from the bottom; the areas run down from the window's top.
                var x = (mouse.X - frame.X) * scale;
                var y = (frame.Y + frame.Height - mouse.Y) * scale;
                near |= mouse.X >= frame.X - Margin && mouse.X <= frame.X + frame.Width + Margin
                        && mouse.Y >= frame.Y - Margin && mouse.Y <= frame.Y + frame.Height + Margin;
                var inside = false;
                foreach (var r in shaped.Regions)
                    if (x >= r.X && x < r.X + r.Width && y >= r.Y && y < r.Y + r.Height) { inside = true; break; }
                var ignore = !inside;
                if (shaped.Ignoring != ignore)
                {
                    ObjC.SendBool(window, "setIgnoresMouseEvents:", ignore);
                    shaped.Ignoring = ignore;
                }
            }
            var interval = near ? Close : Far;
            if (_timer != null && _timer.Interval != interval) _timer.Interval = interval;
        }
    }
}
