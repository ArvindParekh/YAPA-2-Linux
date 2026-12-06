using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using YAPA.Shared.Companion;

namespace YAPA.Avalonia.Companion.Art;

/// <summary>Pip, the first companion: a peach gumdrop with a sprout on its head that grows with your hours.</summary>
public sealed class SproutArt : CompanionArt
{
    public override string Key => "sprout";
    public override string Name => "Pip";
    public override string Description => "A peach gumdrop that writes your pomodoros in a notebook. The sprout on its head grows with your hours.";

    public override string? Growth(int stage) => "Its sprout is " + YAPA.Shared.Companion.CompanionGrowth.Names[stage];
    private static readonly ImmutableSolidColorBrush Body = Brush("#FBDDBF");
    private static readonly ImmutableSolidColorBrush Shade = Brush("#F0C29C");
    private static readonly ImmutableSolidColorBrush Ink = Brush("#2B211C");
    private static readonly ImmutableSolidColorBrush Cheek = Brush("#F59C86");
    private static readonly ImmutableSolidColorBrush PencilWood = Brush("#F5BF45");
    private static readonly ImmutableSolidColorBrush Mug = Brush("#86CDB9");
    private static readonly ImmutableSolidColorBrush Leaf = Brush("#8ED39A");
    private static readonly ImmutableSolidColorBrush Petal = Brush("#F7A7B8");
    private static readonly ImmutableSolidColorBrush FlowerHeart = Brush("#F7C948");
    private static readonly ImmutableSolidColorBrush White = Brush("#FFFFFF");
    private static readonly ImmutableSolidColorBrush Highlight = new(Colors.White, 0.38);
    private static readonly ImmutableSolidColorBrush CheekBlush = new(Color.Parse("#F59C86"), 0.6);
    private static readonly ImmutableSolidColorBrush ShadeSoft = new(Color.Parse("#F0C29C"), 0.55);
    private static readonly ImmutableSolidColorBrush Steam = new(Colors.White, 0.6);
    private static readonly ImmutableSolidColorBrush Label = new(Colors.White, 0.7);
    private static readonly ImmutableSolidColorBrush Cover = Brush("#E8735A");

    private static readonly ImmutableSolidColorBrush OutlineBrush = Brush("#8A5A3C");
    private static readonly IPen Outline = new ImmutablePen(OutlineBrush, 1.6, lineJoin: PenLineJoin.Round);
    private static readonly IPen OutlineHair = new ImmutablePen(OutlineBrush, 0.9);
    private static readonly IPen InkPen = new ImmutablePen(Ink, 2.3, lineCap: PenLineCap.Round);
    private static readonly IPen MouthPen = new ImmutablePen(Ink, 1.9, lineCap: PenLineCap.Round);
    private static readonly IPen Stem = new ImmutablePen(Brush("#3F8E58"), 1.8, lineCap: PenLineCap.Round);
    private static readonly IPen LeafEdge = new ImmutablePen(Brush("#3F8E58"), 1.2, lineJoin: PenLineJoin.Round);
    private static readonly IPen SteamPen = new ImmutablePen(Steam, 1.5, lineCap: PenLineCap.Round);
    private static readonly IPen ArmOutline = new ImmutablePen(OutlineBrush, 8.6, lineCap: PenLineCap.Round);
    private static readonly IPen ArmFill = new ImmutablePen(Body, 6, lineCap: PenLineCap.Round);
    private static readonly IPen HandleOutline = new ImmutablePen(OutlineBrush, 2.6, lineCap: PenLineCap.Round);

    private static readonly Geometry BodyShape = Geometry.Parse("M -27 84 C -29 70 -27 50 -18 42 C -12 36.5 12 36.5 18 42 C 27 50 29 70 27 84 Z");
    private static readonly Geometry BodyShadow = Geometry.Parse("M -25 76 C -18 83 18 83 25 76 L 25.6 84 L -25.6 84 Z");
    private static readonly Geometry EyesDown = Geometry.Parse("M -14 61 Q -10 64 -6 61 M 6 61 Q 10 64 14 61");
    private static readonly Geometry EyesHappy = Geometry.Parse("M -14 61 Q -10 56.6 -6 61 M 6 61 Q 10 56.6 14 61");
    private static readonly Geometry EyesClosed = Geometry.Parse("M -14 61 H -6 M 6 61 H 14");
    private static readonly Geometry MouthSmile = Geometry.Parse("M -3.5 67 Q 0 70 3.5 67");
    private static readonly Geometry MouthFocus = Geometry.Parse("M -2 68.5 Q 0 66.9 2 68.5");
    private static readonly Geometry MouthFlat = Geometry.Parse("M -2.5 68 H 2.5");
    private static readonly Geometry StemShape = Geometry.Parse("M 0 39 Q -1 33 1 28");
    private static readonly Geometry LeafLeft = Geometry.Parse("M 1 30 C -2 24 -9 24 -11 28 C -7 31 -2 32 1 30 Z");
    private static readonly Geometry LeafRight = Geometry.Parse("M 1 30 C 4 24 11 24 13 28 C 9 31 4 32 1 30 Z");
    private static readonly Geometry LeafSmall = Geometry.Parse("M 0.5 34 C -1.5 30 -6.5 30 -7.5 33 C -4.5 35 -1.5 35.5 0.5 34 Z");
    private static readonly Geometry PencilTip = Geometry.Parse("M -1.6 0 L 0 3.4 L 1.6 0 Z");
    private static readonly Geometry MugHandle = Geometry.Parse("M 8.5 71.5 Q 15.5 71.5 15.5 76 Q 15.5 80.5 8.5 80.5");
    private static readonly Geometry BudCup = Geometry.Parse("M -2.2 26 Q 1 31 4.2 26 Q 3 28.6 1 28.6 Q -1 28.6 -2.2 26 Z");

    public override void Draw(DrawingContext ctx, in CompanionPose p, in ArtColors colors)
    {
        // Feet hang from the seat; they rise with a hop but not with a breath.
        var lift = Math.Min(0, p.Bob);
        ctx.DrawEllipse(Shade, Outline, new Point(-11, 89 + p.FootLeft + lift), 6.5, 5);
        ctx.DrawEllipse(Shade, Outline, new Point(11, 89 + p.FootRight + lift), 6.5, 5);

        // Everything above the seat moves with the breath, squashed about the seat.
        var squash = Matrix.CreateTranslation(0, -Seat) * Matrix.CreateScale(2 - p.Squash, p.Squash) * Matrix.CreateTranslation(0, Seat + p.Bob);
        using (ctx.PushTransform(squash))
        {
            ctx.DrawGeometry(Body, Outline, BodyShape);
            ctx.DrawGeometry(ShadeSoft, null, BodyShadow);
            using (ctx.PushTransform(RotateAbout(-25, -12, 47)))
                ctx.DrawEllipse(Highlight, null, new Point(-12, 47), 5, 3);

            DrawSprout(ctx, p.Sprout);
            ctx.DrawEllipse(CheekBlush, null, new Point(-18, 67), 4, 2.4);
            ctx.DrawEllipse(CheekBlush, null, new Point(18, 67), 4, 2.4);
            DrawEyes(ctx, p);
            DrawMouth(ctx, p.Mouth);
            if (p.Sunglasses) Shades(ctx, new Point(-10, 60), new Point(10, 60), 12, 8);

            switch (p.Activity)
            {
                case CompanionActivity.Writing: DrawWriting(ctx, p); break;
                case CompanionActivity.Holding: DrawClosedNotebook(ctx); break;
                case CompanionActivity.Tea: DrawTea(ctx, p); break;
                case CompanionActivity.Cheer: DrawArmsUp(ctx, p.Wave); break;
                default: Hands(ctx, (-24, 78), (24, 78)); break;
            }
        }
    }

    private static void Hands(DrawingContext ctx, (double X, double Y) a, (double X, double Y) b, double r = 4.6)
    {
        ctx.DrawEllipse(Body, Outline, new Point(a.X, a.Y), r, r);
        ctx.DrawEllipse(Body, Outline, new Point(b.X, b.Y), r, r);
    }

    private static void DrawSprout(DrawingContext ctx, int stage)
    {
        ctx.DrawGeometry(null, Stem, StemShape);
        if (stage >= 1)
        {
            ctx.DrawGeometry(Leaf, LeafEdge, LeafLeft);
            ctx.DrawGeometry(Leaf, LeafEdge, LeafRight);
        }
        if (stage >= 2) ctx.DrawGeometry(Leaf, LeafEdge, LeafSmall);
        if (stage == 3)
        {
            // A bud: pink showing through its green cup.
            ctx.DrawEllipse(Petal, LeafEdge, new Point(1, 25.4), 2.6, 3.4);
            ctx.DrawGeometry(Leaf, LeafEdge, BudCup);
        }
        if (stage >= 4)
        {
            for (var i = 0; i < 5; i++)
            {
                var a = (i * 72 - 90) * Math.PI / 180;
                ctx.DrawEllipse(Petal, null, new Point(1 + Math.Cos(a) * 4.4, 26 + Math.Sin(a) * 4.4), 2.8, 2.8);
            }
            ctx.DrawEllipse(FlowerHeart, null, new Point(1, 26), 2.4, 2.4);
        }
    }

    private static void DrawEyes(DrawingContext ctx, in CompanionPose p)
    {
        switch (p.Eyes)
        {
            case CompanionEyes.Open:
            case CompanionEyes.Wide:
                var wide = p.Eyes == CompanionEyes.Wide;
                var (rx, ry, hl) = wide ? (4.3, 5.6, 1.8) : (3.7, 4.9, 1.4);
                foreach (var ex in new[] { -10.0, 10.0 })
                {
                    var c = new Point(ex + (wide ? 0 : p.LookX), 60 + (wide ? 0 : p.LookY));
                    ctx.DrawEllipse(Ink, null, c, rx, ry);
                    ctx.DrawEllipse(White, null, new Point(c.X + 1.2, c.Y - 1.8), hl, hl);
                }
                break;
            case CompanionEyes.Down: ctx.DrawGeometry(null, InkPen, EyesDown); break;
            case CompanionEyes.Happy: ctx.DrawGeometry(null, InkPen, EyesHappy); break;
            default: ctx.DrawGeometry(null, InkPen, EyesClosed); break;
        }
    }

    private static void DrawMouth(DrawingContext ctx, CompanionMouth mouth)
    {
        switch (mouth)
        {
            case CompanionMouth.O: ctx.DrawEllipse(Ink, null, new Point(0, 68), 2.4, 2.9); break;
            case CompanionMouth.Flat: ctx.DrawGeometry(null, MouthPen, MouthFlat); break;
            case CompanionMouth.Focus: ctx.DrawGeometry(null, MouthPen, MouthFocus); break;
            default: ctx.DrawGeometry(null, MouthPen, MouthSmile); break;
        }
    }

    private static void DrawWriting(DrawingContext ctx, in CompanionPose p)
    {
        Notebook(ctx, p, 70, 1);
        // The off hand holds the other page; the pencil sits at the end of the line being written.
        ctx.DrawEllipse(Body, Outline, new Point(p.LinesDone < 6 ? 23 : -23, 79), 4.6, 4.6);
        var (lx, ly, len) = NotebookLine(p.LinesDone);
        var tip = new Point(lx + len * p.LineWritten + p.PencilJitterX, 70 + ly + p.PencilJitterY);
        var place = Matrix.CreateTranslation(0, -3.4) * Matrix.CreateRotation(-38 * Math.PI / 180) * Matrix.CreateTranslation(tip.X, tip.Y);
        using (ctx.PushTransform(place))
        {
            ctx.DrawRectangle(PencilWood, OutlineHair, new Rect(-1.6, -15, 3.2, 15), 1.2, 1.2);
            ctx.DrawRectangle(Cheek, null, new Rect(-1.6, -15, 3.2, 3), 1, 1);
            ctx.DrawGeometry(Ink, null, PencilTip);
        }
        ctx.DrawEllipse(Body, Outline, new Point(0, -5.5).Transform(place), 4.6, 4.6);
    }

    private static void DrawClosedNotebook(DrawingContext ctx)
    {
        ctx.DrawRectangle(Cover, Outline, new Rect(-17, 71, 34, 15), 2.5, 2.5);
        ctx.DrawLine(OutlineHair, new Point(-13, 71.5), new Point(-13, 85.5));
        ctx.DrawRectangle(Label, null, new Rect(-4, 75, 13, 4.5), 1, 1);
        Hands(ctx, (-18, 78), (18, 78));
    }

    private static void DrawTea(DrawingContext ctx, in CompanionPose p)
    {
        using (ctx.PushTransform(Matrix.CreateTranslation(0, -p.MugLift)))
        {
            ctx.DrawGeometry(null, SteamPen, SteamThreads(p.Clock, 0, 64));
            ctx.DrawGeometry(null, HandleOutline, MugHandle);
            ctx.DrawRectangle(Mug, Outline, new Rect(-8.5, 68, 17, 15), 4, 4);
            Hands(ctx, (-10, 77), (10, 77));
        }
    }

    /// <summary>Two threads of steam that wander up from (<paramref name="x"/>, <paramref name="y"/>).</summary>
    internal static Geometry SteamThreads(double clock, double x, double y)
    {
        var g = new StreamGeometry();
        using var s = g.Open();
        foreach (var baseX in new[] { x - 3.0, x + 3.5 })
        {
            var phase = clock * 2.2 + baseX;
            s.BeginFigure(new Point(baseX + Math.Sin(phase) * 1.2, y), false);
            for (var k = 1; k <= 6; k++)
                s.LineTo(new Point(baseX + Math.Sin(phase + k * 0.9) * (1.2 + k * 0.15), y - k * 2.1));
            s.EndFigure(false);
        }
        return g;
    }

    private static void DrawArmsUp(DrawingContext ctx, double wave)
    {
        foreach (var side in new[] { -1.0, 1.0 })
        {
            var shoulder = new Point(24 * side, 60);
            using (ctx.PushTransform(RotateAbout(side * wave, shoulder.X, shoulder.Y)))
            {
                var g = new StreamGeometry();
                using (var s = g.Open())
                {
                    s.BeginFigure(shoulder, false);
                    s.QuadraticBezierTo(new Point(30 * side, 50), new Point(31 * side, 42));
                    s.EndFigure(false);
                }
                ctx.DrawGeometry(null, ArmOutline, g);
                ctx.DrawGeometry(null, ArmFill, g);
                ctx.DrawEllipse(Body, Outline, new Point(31 * side, 41), 5, 5);
            }
        }
    }
}
