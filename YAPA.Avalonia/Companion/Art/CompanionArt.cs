using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using YAPA.Shared.Companion;

namespace YAPA.Avalonia.Companion.Art;

/// <summary>
/// What a character takes from the timer it sits on: the timer's own text colour (Line draws with it),
/// the colour of the card under it (Eyes are lidded in it), and whether that's a light theme.
/// </summary>
/// <param name="Lid">The card's colour; null where there's no card (Classic, floating digits).</param>
public readonly record struct ArtColors(Color Ink, Color? Lid, bool Light)
{
    public static ArtColors From(IBrush? ink, Color? lid)
    {
        var inkColor = ink is ISolidColorBrush s ? s.Color : Colors.White;
        var light = lid is { } l ? Luminance(l) > 0.55 : Luminance(inkColor) < 0.35;
        return new ArtColors(inkColor, lid, light);
    }

    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255 * c.A / 255;
}

/// <summary>
/// A companion's look: how it draws each pose the brain hands it. Drawn around its own origin, x = 0 its
/// middle and y = <see cref="Seat"/> the timer's top edge it sits on; anything hanging over the edge goes
/// at most <see cref="CompanionView.Overhang"/> below. The view adds what every character shares: the stack
/// of the day's notebooks, the z's and the heart.
/// </summary>
public abstract class CompanionArt
{
    public const double Seat = 84;

    public abstract string Key { get; }
    public abstract string Name { get; }
    public abstract string Description { get; }

    /// <summary>What its growth looks like at <paramref name="stage"/> (0–4), for Settings; null if it doesn't grow.</summary>
    public virtual string? Growth(int stage) => null;

    /// <summary>Whether today's notebooks stack beside it (Eyes, nothing but eyes, has none).</summary>
    public virtual bool HasStack => true;

    /// <summary>Where its z's start when it sleeps, and where a poke's heart appears.</summary>
    public virtual Point ZedsAt => new(20, 40);
    public virtual Point HeartAt => new(17, 36);

    /// <summary>
    /// Whether something keeps moving in this activity without the brain moving it (the z's, steam, a
    /// wagging tail): the view then redraws a few times a second; otherwise only when the pose changes.
    /// </summary>
    public virtual bool Drifts(CompanionActivity activity) => activity is CompanionActivity.Asleep or CompanionActivity.Tea;

    public abstract void Draw(DrawingContext ctx, in CompanionPose p, in ArtColors colors);

    // ── Shared pieces ───────────────────────────────────────────────────────

    protected static ImmutableSolidColorBrush Brush(string hex) => new(Color.Parse(hex));

    /// <summary>A path from SVG path data, numbers written in the invariant culture whatever the locale.</summary>
    protected static Geometry G(FormattableString data) => Geometry.Parse(FormattableString.Invariant(data));

    protected static ImmutablePen Pen(IImmutableBrush brush, double width) =>
        new(brush, width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    protected static Matrix RotateAbout(double degrees, double x, double y) =>
        Matrix.CreateTranslation(-x, -y) * Matrix.CreateRotation(degrees * Math.PI / 180) * Matrix.CreateTranslation(x, y);

    private static readonly ImmutableSolidColorBrush Paper = Brush("#FFFDF6");
    private static readonly ImmutablePen PaperEdge = Pen(Brush("#8A5A3C"), 1.2);
    private static readonly ImmutablePen PaperFold = Pen(Brush("#8A5A3C"), 0.8);
    private static readonly ImmutablePen Writing = Pen(Brush("#8F8476"), 0.9);
    private static readonly ImmutableSolidColorBrush ShadesFill = Brush("#16120F");
    private static readonly ImmutablePen ShadesBridge = Pen(Brush("#16120F"), 1.3);
    private static readonly ImmutablePen Glint = Pen(new ImmutableSolidColorBrush(Colors.White, 0.55), 0.9);

    /// <summary>The notebook's lines: two pages of six, alternating lengths so the writing looks like words.</summary>
    protected static (double X, double Y, double Length) NotebookLine(int i)
    {
        var left = i < 6;
        var k = left ? i : i - 6;
        var length = left ? 14 - (i % 3) * 3 : 14 - (i % 2) * 4;
        return (left ? -20 : 3, 3.5 + k * 1.7, length);
    }

    /// <summary>An open notebook at <paramref name="top"/>, its lines filled as far as the pomodoro has gone.</summary>
    protected static void Notebook(DrawingContext ctx, in CompanionPose p, double top, double scale)
    {
        using (ctx.PushTransform(Matrix.CreateScale(scale, 1) * Matrix.CreateTranslation(0, top)))
        {
            ctx.DrawGeometry(Paper, PaperEdge, Page);
            ctx.DrawLine(PaperFold, new Point(0, 1), new Point(0, 17));
            for (var i = 0; i <= p.LinesDone; i++)
            {
                var (x, y, length) = NotebookLine(i);
                var written = i < p.LinesDone ? length : length * p.LineWritten;
                if (written > 0.3) ctx.DrawLine(Writing, new Point(x, y), new Point(x + written, y));
            }
        }
    }

    private static readonly Geometry Page = Geometry.Parse("M -24 0 Q -12 -2 0 1 Q 12 -2 24 0 L 24 16 Q 12 14 0 17 Q -12 14 -24 16 Z");

    /// <summary>Off the record: shades over the eyes at <paramref name="left"/> and <paramref name="right"/>. It keeps going; it just isn't looking.</summary>
    protected static void Shades(DrawingContext ctx, Point left, Point right, double width, double height)
    {
        foreach (var c in new[] { left, right })
        {
            ctx.DrawRectangle(ShadesFill, null, new Rect(c.X - width / 2, c.Y - height / 2, width, height), height / 2.4, height / 2.4);
            ctx.DrawLine(Glint, new Point(c.X - width / 2 + 2, c.Y - height / 2 + 2), new Point(c.X - width / 2 + 4.5, c.Y - height / 2 + 2));
        }
        ctx.DrawLine(ShadesBridge, new Point(left.X + width / 2, left.Y - 1), new Point(right.X - width / 2, right.Y - 1));
    }
}

public static class CompanionArts
{
    public static readonly IReadOnlyList<CompanionArt> All = [new LineArt(), new CatArt(), new DogArt(), new EyesArt(), new SproutArt()];

    public const string DefaultKey = "line";

    public static CompanionArt Find(string? key) => All.FirstOrDefault(a => a.Key == key) ?? All[0];
}
