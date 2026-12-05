using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;

namespace YAPA.Avalonia.Platform;

public static class WindowPlacement
{
    /// <summary>How much of the window must be on a screen for a saved position to count as usable.</summary>
    private static readonly PixelSize MinimumVisible = new(48, 24);
    private const int DefaultMargin = 24;

    /// <summary>
    /// Picks where to put the timer at startup: the saved position if it is still
    /// meaningfully on screen (monitors get unplugged), otherwise the top-right
    /// corner of the primary work area. Top-right because that corner is rarely
    /// claimed by docks and keeps the timer near the clock.
    /// </summary>
    public static PixelPoint Restore(PixelPoint? saved, PixelSize size, IReadOnlyList<PixelRect> workAreas, PixelRect? primaryWorkArea)
    {
        if (saved is { } p)
        {
            var rect = new PixelRect(p, size);
            if (workAreas.Any(area => IsMeaningfullyVisible(rect, area)))
                return p;
        }

        var target = primaryWorkArea ?? workAreas.FirstOrDefault();
        if (target.Width == 0) return new PixelPoint(DefaultMargin, DefaultMargin);

        return new PixelPoint(
            target.Right - size.Width - DefaultMargin,
            target.Y + DefaultMargin);
    }

    /// <summary>
    /// Where a timer of a new size goes so it stays put to the eye: on the same corner of what's
    /// drawn as before. A timer in the right half keeps its right edge, one in the bottom half its
    /// bottom edge, so a timer in the bottom-right corner stays there whether the next theme is
    /// taller, shorter, wider or narrower. Insets are the transparent margins around what's drawn
    /// (a card's shadow room); the result is clamped to the work area.
    /// </summary>
    /// <param name="previous">The old window's bounds.</param>
    /// <param name="previousInset">The old window's transparent margin, in pixels.</param>
    public static PixelPoint Anchored(PixelRect previous, int previousInset, PixelSize size, int inset, PixelRect workArea)
    {
        var drawn = new PixelRect(previous.X + previousInset, previous.Y + previousInset,
            Math.Max(0, previous.Width - 2 * previousInset), Math.Max(0, previous.Height - 2 * previousInset));
        var right = drawn.Center.X > workArea.Center.X;
        var bottom = drawn.Center.Y > workArea.Center.Y;
        var x = (right ? drawn.Right + inset - size.Width : drawn.X - inset);
        var y = (bottom ? drawn.Bottom + inset - size.Height : drawn.Y - inset);
        if (workArea.Width > 0)
        {
            // Within the work area, give or take the new margin (it may hang over the edge: it's transparent).
            x = Math.Clamp(x, workArea.X - inset, Math.Max(workArea.X - inset, workArea.Right + inset - size.Width));
            y = Math.Clamp(y, workArea.Y - inset, Math.Max(workArea.Y - inset, workArea.Bottom + inset - size.Height));
        }
        return new PixelPoint(x, y);
    }

    private static bool IsMeaningfullyVisible(PixelRect window, PixelRect area)
    {
        var overlap = window.Intersect(area);
        return overlap.Width >= Math.Min(MinimumVisible.Width, window.Width)
            && overlap.Height >= Math.Min(MinimumVisible.Height, window.Height);
    }
}
