using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using YAPA.Shared.Companion;

namespace YAPA.Avalonia.Companion.Art;

/// <summary>
/// A one-stroke figure in the timer's own text colour, sitting on the edge with its legs over it, so it
/// belongs to every theme (red on your red Classic digits). It types on a laptop while you focus, holds a
/// coffee on breaks, nods off at night; beside it a little potted plant grows with all your hours.
/// </summary>
public sealed class LineArt : CompanionArt
{
    public override string Key => "line";
    public override string Name => "Line";
    public override string Description => "A one-stroke figure in your timer's own colour. Types while you focus, has a coffee on breaks; its plant grows with your hours.";
    public override string? Growth(int stage) => "Its plant is " + YAPA.Shared.Companion.CompanionGrowth.Names[stage];
    public override Point ZedsAt => new(16, 44);
    public override Point HeartAt => new(14, 40);

    private readonly Dictionary<Color, (ImmutablePen Stroke, ImmutablePen Fine, ImmutableSolidColorBrush Fill)> _ink = [];

    private (ImmutablePen Stroke, ImmutablePen Fine, ImmutableSolidColorBrush Fill) InkFor(Color c)
    {
        if (_ink.TryGetValue(c, out var ink)) return ink;
        var brush = new ImmutableSolidColorBrush(c);
        return _ink[c] = (Pen(brush, 1.9), Pen(brush, 1.3), brush);
    }

    public override void Draw(DrawingContext ctx, in CompanionPose p, in ArtColors colors)
    {
        var (stroke, fine, fill) = InkFor(colors.Ink);
        DrawPlant(ctx, p.Sprout, stroke, fill);

        using var hop = ctx.PushTransform(Matrix.CreateTranslation(0, Math.Min(0, p.Bob)));
        // Legs over the edge, swinging now and then.
        using (ctx.PushTransform(RotateAbout(p.FootLeft * 5, -3, 84)))
            ctx.DrawGeometry(null, stroke, LegLeft);
        using (ctx.PushTransform(RotateAbout(-p.FootRight * 3, 3, 84)))
            ctx.DrawGeometry(null, stroke, LegRight);

        switch (p.Activity)
        {
            case CompanionActivity.Writing:
                Head(ctx, stroke, fill, fine, 0, 52, p, side: true);
                ctx.DrawGeometry(null, stroke, Torso);
                // Typing: the hands hop a little with each stroke of the spurt.
                ctx.DrawGeometry(null, stroke, G($"M 1 66 C 7 68 10 72 {12 + p.PencilJitterX} {77 + p.PencilJitterY} M 0.6 67 C 5 71 8 74 {15 - p.PencilJitterX} {77 + p.PencilJitterY}"));
                ctx.DrawGeometry(null, stroke, Laptop);
                using (ctx.PushOpacity(0.55)) ctx.DrawGeometry(null, fine, LaptopText);
                break;
            case CompanionActivity.Holding:
                Head(ctx, stroke, fill, fine, 0, 52, p);
                ctx.DrawLine(fine, new Point(-2, 55.5), new Point(2, 55.5));
                ctx.DrawGeometry(null, stroke, Torso);
                ctx.DrawGeometry(null, stroke, ArmsCrossed);
                break;
            case CompanionActivity.Tea:
                Head(ctx, stroke, fill, fine, -2, 51, p);
                ctx.DrawGeometry(null, stroke, TorsoLeaning);
                using (ctx.PushTransform(Matrix.CreateTranslation(0, -p.MugLift * 0.6)))
                {
                    ctx.DrawGeometry(null, stroke, MugArm);
                    ctx.DrawGeometry(null, stroke, MugShape);
                    using (ctx.PushOpacity(0.6)) ctx.DrawGeometry(null, fine, SproutArt.SteamThreads(p.Clock, 11.5, 53));
                }
                ctx.DrawGeometry(null, stroke, RestingArm);
                break;
            case CompanionActivity.Cheer:
                Head(ctx, stroke, fill, fine, 0, 51, p);
                ctx.DrawEllipse(fill, null, new Point(0, 54.5), 1.4, 1.4);
                ctx.DrawGeometry(null, stroke, Torso);
                using (ctx.PushTransform(RotateAbout(p.Wave, 0, 64)))
                    ctx.DrawGeometry(null, stroke, ArmsUp);
                break;
            case CompanionActivity.Asleep:
                Head(ctx, stroke, fill, fine, 5, 58, p);
                ctx.DrawGeometry(null, stroke, SleepBody);
                break;
            default:
                Head(ctx, stroke, fill, fine, 0, 52, p);
                ctx.DrawGeometry(null, stroke, Torso);
                ctx.DrawGeometry(null, stroke, ArmsResting);
                break;
        }
    }

    private static void Head(DrawingContext ctx, IPen stroke, IBrush fill, IPen fine, double x, double y, in CompanionPose p, bool side = false)
    {
        ctx.DrawEllipse(null, stroke, new Point(x, y), 7.5, 7.5);
        var ey = y - 1;
        switch (p.Eyes)
        {
            case CompanionEyes.Down when side:
                // Turned to the laptop.
                ctx.DrawEllipse(fill, null, new Point(x + 1.5, y + 1), 1.1, 1.1);
                ctx.DrawEllipse(fill, null, new Point(x + 5, y + 1), 1.1, 1.1);
                break;
            case CompanionEyes.Down:
            case CompanionEyes.Closed:
                ctx.DrawLine(fine, new Point(x - 4, ey + 0.5), new Point(x - 1.4, ey + 0.5));
                ctx.DrawLine(fine, new Point(x + 1.4, ey + 0.5), new Point(x + 4, ey + 0.5));
                break;
            case CompanionEyes.Happy:
                ctx.DrawGeometry(null, fine, G($"M {x - 4} {ey + 1} q 1.4 -1.6 2.8 0 M {x + 1.2} {ey + 1} q 1.4 -1.6 2.8 0"));
                break;
            case CompanionEyes.Wide:
                ctx.DrawEllipse(fill, null, new Point(x - 2.6, ey), 1.6, 1.6);
                ctx.DrawEllipse(fill, null, new Point(x + 2.6, ey), 1.6, 1.6);
                break;
            default:
                ctx.DrawEllipse(fill, null, new Point(x - 2.6 + p.LookX * 0.8, ey + p.LookY * 0.8), 1.1, 1.1);
                ctx.DrawEllipse(fill, null, new Point(x + 2.6 + p.LookX * 0.8, ey + p.LookY * 0.8), 1.1, 1.1);
                break;
        }
        if (p.Sunglasses)
        {
            ctx.DrawRectangle(fill, null, new Rect(x - 5.4, ey - 1.8, 4.4, 3.2), 1.2, 1.2);
            ctx.DrawRectangle(fill, null, new Rect(x + 1, ey - 1.8, 4.4, 3.2), 1.2, 1.2);
            ctx.DrawLine(fine, new Point(x - 1, ey - 1), new Point(x + 1, ey - 1));
        }
    }

    /// <summary>The pot beside it, and what grows in it: a seed, then leaves, a bud, a flower.</summary>
    private static void DrawPlant(DrawingContext ctx, int stage, IPen stroke, IBrush fill)
    {
        ctx.DrawGeometry(null, stroke, Pot);
        switch (stage)
        {
            case 0: ctx.DrawEllipse(fill, null, new Point(-22, 75), 1.2, 1.2); break;
            case 1: ctx.DrawGeometry(null, stroke, Plant1); break;
            case 2: ctx.DrawGeometry(null, stroke, Plant2); break;
            case 3:
                ctx.DrawGeometry(null, stroke, Plant3);
                ctx.DrawEllipse(null, stroke, new Point(-22, 64), 2, 2);
                break;
            default:
                ctx.DrawGeometry(null, stroke, Plant4);
                for (var i = 0; i < 5; i++)
                {
                    var a = (i * 72 - 90) * Math.PI / 180;
                    ctx.DrawEllipse(null, stroke, new Point(-22 + Math.Cos(a) * 3, 61 + Math.Sin(a) * 3), 1.6, 1.6);
                }
                break;
        }
    }

    private static readonly Geometry LegLeft = Geometry.Parse("M -3 84 C -4 89 -5 93 -6 96 H -9");
    private static readonly Geometry LegRight = Geometry.Parse("M 3 84 C 4 89 5 93 5 96 H 8");
    private static readonly Geometry Torso = Geometry.Parse("M 0 60 C 1 68 1 76 0 84");
    private static readonly Geometry TorsoLeaning = Geometry.Parse("M -2 59 C 0 68 1 76 0 84");
    private static readonly Geometry ArmsResting = Geometry.Parse("M 0.6 66 C -5 70 -8 76 -9 83 M 0.6 66 C 6 70 9 76 10 83");
    private static readonly Geometry ArmsCrossed = Geometry.Parse("M 0.6 65 C -4 67 -7 69 5 71 M 0.6 65 C 4 67 7 69 -5 72");
    private static readonly Geometry ArmsUp = Geometry.Parse("M 0.6 64 L -9 52 M 0.6 64 L 10 52");
    private static readonly Geometry Laptop = Geometry.Parse("M 8 84 L 13 72 L 26 72 L 22 84 Z");
    private static readonly Geometry LaptopText = Geometry.Parse("M 16 76 H 22 M 15.5 79 H 19.5");
    private static readonly Geometry MugArm = Geometry.Parse("M 0 66 C 6 66 9 64 10 60");
    private static readonly Geometry MugShape = Geometry.Parse("M 8 56 H 15 V 63 A 2 2 0 0 1 13 65 H 10 A 2 2 0 0 1 8 63 Z M 15 58 Q 18 58 18 60.4 Q 18 62.8 15 62.8");
    private static readonly Geometry RestingArm = Geometry.Parse("M 0 67 C -4 70 -7 76 -8 83");
    private static readonly Geometry SleepBody = Geometry.Parse("M 0 65 C 0 72 0 78 0 84 M 0 70 C 4 72 8 70 9 66 M 0 70 C -4 73 -7 78 -8 83");
    private static readonly Geometry Pot = Geometry.Parse("M -26 84 L -25 77 H -19 L -18 84");
    private static readonly Geometry Plant1 = Geometry.Parse("M -22 77 V 72 M -22 73 Q -25 71 -27 73 M -22 73 Q -19 71 -17 73");
    private static readonly Geometry Plant2 = Geometry.Parse("M -22 77 V 69 M -22 74 Q -26 72 -28 75 M -22 72 Q -18 69 -16 72 M -22 69 Q -24 66 -22 64");
    private static readonly Geometry Plant3 = Geometry.Parse("M -22 77 V 66 M -22 74 Q -26 72 -28 75 M -22 72 Q -18 69 -16 72 M -22 69 Q -25 68 -26 65");
    private static readonly Geometry Plant4 = Geometry.Parse("M -22 77 V 64 M -22 74 Q -26 72 -28 75 M -22 72 Q -18 69 -16 72");
}
