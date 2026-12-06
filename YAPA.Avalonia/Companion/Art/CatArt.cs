using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using YAPA.Shared.Companion;

namespace YAPA.Avalonia.Companion.Art;

/// <summary>
/// A cream cat on the edge, tail hanging over the front. It kneads the notebook while you work (the pages
/// fill with the pomodoro), has tea on breaks, stands up to cheer and curls into a loaf at night. With your
/// hours it gets a red collar, then a bell, and in the end a flower behind its ear.
/// </summary>
public sealed class CatArt : CompanionArt
{
    public override string Key => "cat";
    public override string Name => "Cat";
    public override string Description => "A cream cat with its tail over the edge. Kneads the notebook while you work, curls into a loaf at night; its collar grows a bell with your hours.";
    public override string? Growth(int stage) => stage switch
    {
        0 => "No collar yet",
        1 => "It wears a red collar",
        2 => "Its collar has a bell",
        3 => "Its bell got bigger",
        _ => "A flower behind its ear",
    };
    public override Point ZedsAt => new(14, 52);
    public override Point HeartAt => new(18, 38);

    private static readonly ImmutableSolidColorBrush Fur = Brush("#F3EEE6");
    private static readonly ImmutableSolidColorBrush Ink = Brush("#2B2622");
    private static readonly ImmutableSolidColorBrush Pink = Brush("#F2A1A7");
    private static readonly ImmutableSolidColorBrush Iris = Brush("#E9B44C");
    private static readonly ImmutableSolidColorBrush Mug = Brush("#86CDB9");
    private static readonly ImmutableSolidColorBrush Bell = Brush("#F2C230");
    private static readonly ImmutableSolidColorBrush Petal = Brush("#F7A7B8");
    private static readonly ImmutableSolidColorBrush FlowerHeart = Brush("#F7C948");
    private static readonly ImmutableSolidColorBrush White = Brush("#FFFFFF");
    private static readonly ImmutablePen Outline = Pen(Ink, 1.6);
    private static readonly ImmutablePen Thin = Pen(Ink, 1.1);
    private static readonly ImmutablePen Features = Pen(Ink, 1.8);
    private static readonly ImmutablePen Whisker = Pen(new ImmutableSolidColorBrush(Color.Parse("#2B2622"), 0.7), 0.7);
    private static readonly ImmutablePen TailEdge = Pen(Ink, 5.6);
    private static readonly ImmutablePen TailFill = Pen(Fur, 3.2);
    private static readonly ImmutablePen Collar = Pen(Brush("#E4473C"), 2.6);
    private static readonly ImmutablePen BellEdge = Pen(Brush("#9A7208"), 0.8);
    private static readonly ImmutablePen Steam = Pen(new ImmutableSolidColorBrush(Colors.White, 0.7), 1.2);

    public override void Draw(DrawingContext ctx, in CompanionPose p, in ArtColors colors)
    {
        if (p.Activity == CompanionActivity.Asleep)
        {
            DrawLoaf(ctx, p);
            return;
        }
        var cheer = p.Activity == CompanionActivity.Cheer;
        // A hop or the cheer lifts it; a breath barely moves it.
        using var hop = ctx.PushTransform(Matrix.CreateTranslation(0, Math.Min(0, p.Bob) + (cheer ? -5 : 0)));

        var sway = cheer ? p.Wave : p.FootLeft * 3.4;
        using (ctx.PushTransform(RotateAbout(sway, 16, 82)))
        {
            ctx.DrawGeometry(null, TailEdge, Tail);
            ctx.DrawGeometry(null, TailFill, Tail);
        }
        ctx.DrawGeometry(Fur, Outline, Body);
        if (!cheer)
        {
            ctx.DrawEllipse(Fur, Outline, new Point(-8, 84), 5, 3.2);
            ctx.DrawEllipse(Fur, Outline, new Point(8, 84), 5, 3.2);
        }
        ctx.DrawGeometry(Fur, Outline, Head);
        ctx.DrawGeometry(Pink, null, InnerEars);
        DrawFace(ctx, p);
        DrawCollar(ctx, p.Sprout, 68.5);

        switch (p.Activity)
        {
            case CompanionActivity.Writing:
                // Kneading the notebook: one paw up, the other down, swapping with each stroke.
                Notebook(ctx, p, 72, 0.78);
                var left = p.PencilJitterX > 0 ? 2.6 : 0;
                ctx.DrawEllipse(Fur, Outline, new Point(-7, 76 - left), 4.6, 3.4);
                ctx.DrawEllipse(Fur, Outline, new Point(7, 76 - (2.6 - left)), 4.6, 3.4);
                break;
            case CompanionActivity.Tea:
                using (ctx.PushTransform(Matrix.CreateTranslation(0, -p.MugLift * 0.7)))
                {
                    ctx.DrawRectangle(Mug, Thin, new Rect(-6, 70, 12, 10), 2.5, 2.5);
                    ctx.DrawGeometry(null, Steam, SproutArt.SteamThreads(p.Clock, 0.2, 67));
                    ctx.DrawEllipse(Fur, Outline, new Point(-8, 75), 4, 3.4);
                    ctx.DrawEllipse(Fur, Outline, new Point(8, 75), 4, 3.4);
                }
                break;
            case CompanionActivity.Cheer:
                using (ctx.PushTransform(RotateAbout(-p.Wave, -14, 66))) ctx.DrawEllipse(Fur, Outline, new Point(-20, 52), 4, 5);
                using (ctx.PushTransform(RotateAbout(p.Wave, 14, 66))) ctx.DrawEllipse(Fur, Outline, new Point(20, 52), 4, 5);
                break;
        }
    }

    private static void DrawFace(DrawingContext ctx, in CompanionPose p)
    {
        switch (p.Eyes)
        {
            case CompanionEyes.Open:
                foreach (var x in new[] { -7.0, 7.0 })
                {
                    ctx.DrawEllipse(Iris, Thin, new Point(x, 57), 3, 3.4);
                    ctx.DrawEllipse(Ink, null, new Point(x + p.LookX * 0.8, 57 + p.LookY * 0.6), 0.9, 2.6);
                }
                break;
            case CompanionEyes.Wide:
                foreach (var x in new[] { -7.0, 7.0 })
                {
                    ctx.DrawEllipse(Ink, null, new Point(x, 57), 3.6, 3.6);
                    ctx.DrawEllipse(White, null, new Point(x + 1, 55.6), 1.2, 1.2);
                }
                break;
            case CompanionEyes.Down: ctx.DrawGeometry(null, Features, EyesDown); break;
            case CompanionEyes.Happy: ctx.DrawGeometry(null, Features, EyesHappy); break;
            default: ctx.DrawGeometry(null, Features, EyesShut); break;
        }
        ctx.DrawGeometry(Pink, null, Nose);
        if (p.Activity == CompanionActivity.Cheer) ctx.DrawGeometry(Ink, null, MouthOpen);
        else ctx.DrawGeometry(null, Thin, Mouth);
        ctx.DrawGeometry(null, Whisker, Whiskers);
        if (p.Sunglasses) Shades(ctx, new Point(-7, 57), new Point(7, 57), 9, 6);
    }

    /// <summary>Growth: a collar from 10 h, a bell from 50 h (bigger from 150 h), and at 400 h a flower behind its ear.</summary>
    private static void DrawCollar(DrawingContext ctx, int stage, double y)
    {
        if (stage < 1) return;
        ctx.DrawGeometry(null, Collar, G($"M -10 {y} Q 0 {y + 4} 10 {y}"));
        if (stage >= 2) ctx.DrawEllipse(Bell, BellEdge, new Point(0, y + 3.4), stage >= 3 ? 2.6 : 2, stage >= 3 ? 2.6 : 2);
        if (stage >= 4)
        {
            for (var i = 0; i < 5; i++)
            {
                var a = i * 72 * Math.PI / 180;
                ctx.DrawEllipse(Petal, null, new Point(-14 + Math.Cos(a) * 2.6, 41 + Math.Sin(a) * 2.6), 2, 2);
            }
            ctx.DrawEllipse(FlowerHeart, null, new Point(-14, 41), 1.5, 1.5);
        }
    }

    private static void DrawLoaf(DrawingContext ctx, in CompanionPose p)
    {
        using var breath = ctx.PushTransform(Matrix.CreateTranslation(0, p.Bob * 0.5));
        ctx.DrawGeometry(Fur, Outline, LoafBody);
        ctx.DrawGeometry(null, TailEdge, LoafTail);
        ctx.DrawGeometry(null, TailFill, LoafTail);
        ctx.DrawGeometry(Fur, Outline, LoafEars);
        ctx.DrawGeometry(null, Features, LoafEyes);
        ctx.DrawGeometry(null, Pen(Pink, 1.4), LoafNose);
    }

    private static readonly Geometry Tail = Geometry.Parse("M 16 82 C 26 84 25 92 31 94");
    private static readonly Geometry Body = Geometry.Parse("M -14 66 C -20 74 -20 84 -18 84 L 18 84 C 20 84 20 74 14 66 Z");
    private static readonly Geometry Head = Geometry.Parse("M -16 56 L -15 40 L -7 48 Q 0 46 7 48 L 15 40 L 16 56 Q 17 68 0 69 Q -17 68 -16 56 Z");
    private static readonly Geometry InnerEars = Geometry.Parse("M -13 45 L -12.5 49 L -10 47.5 Z M 13 45 L 12.5 49 L 10 47.5 Z");
    private static readonly Geometry EyesDown = Geometry.Parse("M -10 58 Q -7 59.6 -4 58 M 4 58 Q 7 59.6 10 58");
    private static readonly Geometry EyesHappy = Geometry.Parse("M -10 57 Q -7 54 -4 57 M 4 57 Q 7 54 10 57");
    private static readonly Geometry EyesShut = Geometry.Parse("M -10 57.5 H -4 M 4 57.5 H 10");
    private static readonly Geometry Nose = Geometry.Parse("M -1.6 61 H 1.6 L 0 62.8 Z");
    private static readonly Geometry Mouth = Geometry.Parse("M 0 62.8 Q -2 65.2 -4 63.8 M 0 62.8 Q 2 65.2 4 63.8");
    private static readonly Geometry MouthOpen = Geometry.Parse("M -3 63.4 Q 0 67.4 3 63.4 Z");
    private static readonly Geometry Whiskers = Geometry.Parse("M -9 62 H -18 M -9 64 L -17 66 M 9 62 H 18 M 9 64 L 17 66");
    private static readonly Geometry LoafBody = Geometry.Parse("M -24 84 C -26 70 -14 64 0 64 C 16 64 28 70 26 84 Z");
    private static readonly Geometry LoafTail = Geometry.Parse("M 24 80 C 32 78 34 70 28 66");
    private static readonly Geometry LoafEars = Geometry.Parse("M -22 70 L -20 60 L -13 66 M -6 66 L 0 59 L 2 67");
    private static readonly Geometry LoafEyes = Geometry.Parse("M -18 74 Q -15 76 -12 74 M -6 74 Q -3 76 0 74");
    private static readonly Geometry LoafNose = Geometry.Parse("M -10 77.5 L -9 78.5 L -8 77.5");
}
