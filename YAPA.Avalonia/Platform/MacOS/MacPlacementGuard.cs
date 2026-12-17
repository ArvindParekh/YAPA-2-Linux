using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using YAPA.Avalonia.Platform.Linux.X11;

namespace YAPA.Avalonia.Platform.MacOS;

/// <summary>
/// Keeps the timer out from under the menu bar and the Dock, which sit above floating windows and take
/// every click there: what the X11 guard does for GNOME's top bar and dock. The blocked bands are each
/// screen's bounds less its working area (AppKit's visible frame), read from Avalonia so they're in the
/// same coordinates as the window, and handed to the same nudge the Linux guard uses.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed class MacPlacementGuard : IWindowPlacementGuard
{
#pragma warning disable CS0067 // never raised: the Dock and menu bar don't move under a placed window often enough to chase
    public event Action? ZonesChanged;
#pragma warning restore CS0067

    public PixelPoint? Resolve(PixelRect window, IReadOnlyList<PixelRect> monitors)
    {
        var zones = Zones();
        if (zones.Count == 0) return null;
        var nudge = DockAvoidance.ComputeNudge(window, zones, monitors);
        if (nudge is { } p) Trace.WriteLine($"[placement] {window} is under the menu bar or Dock; moving to {p}");
        return nudge;
    }

    public void Prime(IReadOnlyList<PixelRect> monitors) { }

    private static List<PixelRect> Zones()
    {
        var zones = new List<PixelRect>();
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop
            || desktop.Windows.FirstOrDefault() is not Window any) return zones;
        foreach (var screen in any.Screens.All)
        {
            var b = screen.Bounds;
            var w = screen.WorkingArea;
            if (w.Y > b.Y) zones.Add(new PixelRect(b.X, b.Y, b.Width, w.Y - b.Y));                       // menu bar
            if (w.Bottom < b.Bottom) zones.Add(new PixelRect(b.X, w.Bottom, b.Width, b.Bottom - w.Bottom)); // Dock at the bottom
            if (w.X > b.X) zones.Add(new PixelRect(b.X, b.Y, w.X - b.X, b.Height));                        // Dock on the left
            if (w.Right < b.Right) zones.Add(new PixelRect(w.Right, b.Y, b.Right - w.Right, b.Height));     // Dock on the right
        }
        return zones;
    }
}
