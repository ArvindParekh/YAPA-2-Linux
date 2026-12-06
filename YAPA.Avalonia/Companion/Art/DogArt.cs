using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using YAPA.Shared.Companion;

namespace YAPA.Avalonia.Companion.Art;

/// <summary>
/// A golden, floppy-eared puppy. It studies the notebook with you while you work, chews a bone on breaks
/// (tongue out, tail going), jumps when an interval ends and curls up at night. With your hours: a blue
/// collar, a gold tag, a bigger tag, then a red bandana.
/// </summary>
public sealed class DogArt : CompanionArt
{
    public override string Key => "dog";
    public override string Name => "Dog";
    public override string Description => "A golden puppy with floppy ears. Studies the notebook with you, chews a bone on breaks, wags when you're back; its collar gets a tag with your hours.";
    public override string? Growth(int stage) => stage switch
    {
        0 => "No collar yet",
        1 => "It wears a blue collar",
        2 => "Its collar has a tag",
        3 => "Its tag got bigger",
        _ => "It wears a red bandana",
    };
    public override Point ZedsAt => new(10, 54);
    public override Point HeartAt => new(19, 38);

    private static readonly ImmutableSolidColorBrush Fur = Brush("#E5B474");
    private static readonly ImmutableSolidColorBrush Ears = Brush("#C98F4B");
    private static readonly ImmutableSolidColorBrush Cream = Brush("#FFF3E2");
    private static readonly ImmutableSolidColorBrush Ink = Brush("#4A2F17");
    private static readonly ImmutableSolidColorBrush NoseFill = Brush("#2B1B10");
    private static readonly ImmutableSolidColorBrush Tongue = Brush("#F27C8D");
    private static readonly ImmutableSolidColorBrush Bone = Brush("#FFFDF6");
    private static readonly ImmutableSolidColorBrush Tag = Brush("#F2C230");
    private static readonly ImmutableSolidColorBrush Bandana = new(Color.Parse("#E4473C"), 0.92);
    private static readonly ImmutableSolidColorBrush White = Brush("#FFFFFF");
    private static readonly ImmutablePen Outline = Pen(Ink, 1.5);
    private static readonly ImmutablePen Thin = Pen(Ink, 1.1);
    private static readonly ImmutablePen Hair = Pen(Ink, 0.7);
    private static readonly ImmutablePen Features = Pen(Ink, 1.7);
    private static readonly ImmutablePen TailEdge = Pen(Ink, 5.4);
    private static readonly ImmutablePen TailFill = Pen(Fur, 3);
    private static readonly ImmutablePen BoneEdge = Pen(Ink, 5.2);
    private static readonly ImmutablePen BoneFill = Pen(Bone, 3);
    private static readonly ImmutablePen Collar = Pen(Brush("#3E7BE0"), 2.8);
    private static readonly ImmutablePen TagEdge = Pen(Brush("#9A7208"), 0.8);

    public override void Draw(DrawingContext ctx, in CompanionPose p, in ArtColors colors)
    {
        if (p.Activity == CompanionActivity.Asleep)
        {
            DrawCurled(ctx, p);
            return;
        }
        var cheer = p.Activity == CompanionActivity.Cheer;
        using var hop = ctx.PushTransform(Matrix.CreateTranslation(0, Math.Min(0, p.Bob) + (cheer ? -6 : 0)));

        // The tail: up and wagging, fastest when it's happy.
        var wag = cheer ? p.Wave * 1.6 : p.Activity == CompanionActivity.Tea ? Math.Sin(p.Clock * 7) * 8 : p.FootLeft * 5.5;
        using (ctx.PushTransform(RotateAbout(-wag, 16, 78)))
        {
            ctx.DrawGeometry(null, TailEdge, Tail);
            ctx.DrawGeometry(null, TailFill, Tail);
        }
        ctx.DrawGeometry(Fur, Outline, Body);
        ctx.DrawGeometry(Cream, null, Chest);
        if (!cheer)
        {
            ctx.DrawEllipse(Fur, Outline, new Point(-8.5, 84), 5.4, 3.4);
            ctx.DrawEllipse(Fur, Outline, new Point(8.5, 84), 5.4, 3.4);
        }
        ctx.DrawGeometry(Ears, Outline, EarShapes);
        ctx.DrawEllipse(Fur, Outline, new Point(0, 54), 15.5, 13.5);
        ctx.DrawEllipse(Cream, null, new Point(0, 60.5), 8, 5.8);
        ctx.DrawEllipse(NoseFill, null, new Point(0, 57.6), 2.8, 2);
        DrawFace(ctx, p);
        DrawCollar(ctx, p.Sprout, 66);

        switch (p.Activity)
        {
            case CompanionActivity.Writing:
                Notebook(ctx, p, 73, 0.78);
                ctx.DrawEllipse(Fur, Outline, new Point(-8, 75.5 + (p.PencilJitterX > 0 ? -1 : 0)), 4.8, 3.4);
                ctx.DrawEllipse(Fur, Outline, new Point(8, 75.5), 4.8, 3.4);
                break;
            case CompanionActivity.Tea:
                // A bone, chewed: it bobs with each bite.
                using (ctx.PushTransform(RotateAbout(-8, 0, 72) * Matrix.CreateTranslation(0, -p.MugLift * 0.5)))
                {
                    ctx.DrawGeometry(null, BoneEdge, BoneShape);
                    ctx.DrawGeometry(null, BoneFill, BoneShape);
                    foreach (var (x, y) in new[] { (-12.4, 70.6), (-12.4, 73.4), (12.4, 70.6), (12.4, 73.4) })
                        ctx.DrawEllipse(Bone, null, new Point(x, y), 1.6, 1.6);
                }
                ctx.DrawEllipse(Fur, Outline, new Point(-7, 75), 4.4, 3.4);
                ctx.DrawEllipse(Fur, Outline, new Point(7, 75), 4.4, 3.4);
                break;
            case CompanionActivity.Cheer:
                using (ctx.PushTransform(RotateAbout(-p.Wave, -14, 66))) ctx.DrawEllipse(Fur, Outline, new Point(-21, 56), 4.4, 5.2);
                using (ctx.PushTransform(RotateAbout(p.Wave, 14, 66))) ctx.DrawEllipse(Fur, Outline, new Point(21, 56), 4.4, 5.2);
                break;
        }
    }

    private static void DrawFace(DrawingContext ctx, in CompanionPose p)
    {
        var happy = p.Activity is CompanionActivity.Idle or CompanionActivity.Tea or CompanionActivity.Cheer;
        switch (p.Eyes)
        {
            case CompanionEyes.Open:
                foreach (var x in new[] { -6.5, 6.5 })
                {
                    var c = new Point(x + p.LookX * 0.7, 51 + p.LookY * 0.6);
                    ctx.DrawEllipse(Ink, null, c, 2.4, 2.4);
                    ctx.DrawEllipse(White, null, new Point(c.X + 0.9, c.Y - 0.9), 0.8, 0.8);
                }
                break;
            case CompanionEyes.Wide:
                foreach (var x in new[] { -6.5, 6.5 })
                {
                    ctx.DrawEllipse(Ink, null, new Point(x, 51), 3, 3);
                    ctx.DrawEllipse(White, null, new Point(x + 1.1, 49.8), 1, 1);
                }
                break;
            case CompanionEyes.Down: ctx.DrawGeometry(null, Features, EyesDown); break;
            case CompanionEyes.Happy: ctx.DrawGeometry(null, Features, EyesHappy); break;
            default: ctx.DrawGeometry(null, Features, EyesShut); break;
        }
        ctx.DrawGeometry(null, Thin, Mouth);
        if (happy) ctx.DrawGeometry(Tongue, Hair, TongueOut);
        if (p.Sunglasses) Shades(ctx, new Point(-6.5, 51), new Point(6.5, 51), 9, 6);
    }

    /// <summary>Growth: a collar from 10 h, a tag from 50 h (bigger from 150 h), and at 400 h a bandana.</summary>
    private static void DrawCollar(DrawingContext ctx, int stage, double y)
    {
        if (stage < 1) return;
        if (stage >= 4) ctx.DrawGeometry(Bandana, null, G($"M -11 {y + 0.6} L -4 {y + 9} L 4 {y + 9} L 11 {y + 0.6} Z"));
        ctx.DrawGeometry(null, Collar, G($"M -11 {y} Q 0 {y + 4} 11 {y}"));
        if (stage >= 2) ctx.DrawEllipse(Tag, TagEdge, new Point(0, y + 3.6), stage >= 3 ? 2.8 : 2.1, stage >= 3 ? 2.8 : 2.1);
    }

    private static void DrawCurled(DrawingContext ctx, in CompanionPose p)
    {
        using var breath = ctx.PushTransform(Matrix.CreateTranslation(0, p.Bob * 0.5));
        ctx.DrawGeometry(null, TailEdge, CurledTail);
        ctx.DrawGeometry(null, TailFill, CurledTail);
        ctx.DrawGeometry(Fur, Outline, CurledBody);
        ctx.DrawEllipse(Fur, Outline, new Point(-10, 74), 12, 9.5);
        ctx.DrawGeometry(Ears, Outline, CurledEar);
        ctx.DrawEllipse(Cream, null, new Point(-6, 78), 6, 4.2);
        ctx.DrawEllipse(NoseFill, null, new Point(-3, 76.6), 2, 1.4);
        ctx.DrawGeometry(null, Features, CurledEyes);
    }

    private static readonly Geometry Tail = Geometry.Parse("M 16 78 C 24 76 27 70 25 63");
    private static readonly Geometry Body = Geometry.Parse("M -15 64 C -22 72 -21 84 -19 84 L 19 84 C 21 84 22 72 15 64 Z");
    private static readonly Geometry Chest = Geometry.Parse("M -7 68 C -9 76 -8 82 0 83 C 8 82 9 76 7 68 Z");
    private static readonly Geometry EarShapes = Geometry.Parse("M -12 44 C -21 44 -24 56 -19 64 C -14 60 -11 52 -12 44 Z M 12 44 C 21 44 24 56 19 64 C 14 60 11 52 12 44 Z");
    private static readonly Geometry EyesDown = Geometry.Parse("M -9 53 Q -6.5 54.6 -4 53 M 4 53 Q 6.5 54.6 9 53");
    private static readonly Geometry EyesHappy = Geometry.Parse("M -9 51.5 Q -6.5 48.9 -4 51.5 M 4 51.5 Q 6.5 48.9 9 51.5");
    private static readonly Geometry EyesShut = Geometry.Parse("M -9 51.5 H -4 M 4 51.5 H 9");
    private static readonly Geometry Mouth = Geometry.Parse("M 0 59.6 V 61.4 Q -2.4 63.8 -4.4 62 M 0 61.4 Q 2.4 63.8 4.4 62");
    private static readonly Geometry TongueOut = Geometry.Parse("M -2 62.6 Q 0 67.6 2 62.6 Z");
    private static readonly Geometry BoneShape = Geometry.Parse("M -11 72 H 11");
    private static readonly Geometry CurledTail = Geometry.Parse("M 22 82 C 30 80 30 72 24 70");
    private static readonly Geometry CurledBody = Geometry.Parse("M -26 84 C -27 72 -16 66 0 66 C 16 66 27 72 26 84 Z");
    private static readonly Geometry CurledEar = Geometry.Parse("M -20 68 C -26 70 -26 80 -21 82 C -18 78 -17 72 -18 68 Z");
    private static readonly Geometry CurledEyes = Geometry.Parse("M -16 73 Q -13 75 -10 73");
}
