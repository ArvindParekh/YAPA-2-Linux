using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using YAPA.Shared.Companion;

namespace YAPA.Avalonia.Companion.Art;

/// <summary>
/// Nothing but a pair of eyes on the timer's top edge, lidded in the card's own colour so the timer itself
/// seems to look. Half-shut and looking down while you work, smiling on breaks, shut at night; open, they
/// follow the pointer. No stack, no growth: the quietest companion.
/// </summary>
public sealed class EyesArt : CompanionArt
{
    public override string Key => "eyes";
    public override string Name => "Eyes";
    public override string Description => "Just a pair of eyes on the timer's edge, lidded in its own colour, so the timer itself seems to look around.";
    public override bool HasStack => false;
    public override bool Drifts(CompanionActivity activity) => activity == CompanionActivity.Asleep;
    public override Point ZedsAt => new(18, 60);
    public override Point HeartAt => new(18, 62);

    private const double Y = 75;
    private static readonly ImmutableSolidColorBrush White = Brush("#FFFFFF");
    private static readonly ImmutableSolidColorBrush Pupil = Brush("#16161A");
    private static readonly ImmutableSolidColorBrush NoCard = Brush("#26262C");
    private static readonly ImmutablePen RimDark = Pen(Brush("#2C2C33"), 1.2);
    private static readonly ImmutablePen RimLight = Pen(Brush("#D6D6DC"), 1.2);
    private static readonly ImmutablePen LashDark = Pen(Brush("#9A9AA6"), 1.6);
    private static readonly ImmutablePen LashLight = Pen(Brush("#55555F"), 1.6);

    public override void Draw(DrawingContext ctx, in CompanionPose p, in ArtColors colors)
    {
        var lid = colors.Lid is { } c ? new ImmutableSolidColorBrush(c) : NoCard;
        var rim = colors.Light ? RimLight : RimDark;
        var lash = colors.Light ? LashLight : LashDark;
        // On a card, a strip of its colour under the eyes makes them part of it, not something sitting on it.
        if (colors.Lid != null) ctx.DrawRectangle(lid, null, new Rect(-24, 80, 48, 6));

        using var hop = ctx.PushTransform(Matrix.CreateTranslation(0, Math.Min(0, p.Bob)));
        foreach (var x in new[] { -11.0, 11.0 }) Eye(ctx, p, x, lid, rim, lash);
        if (p.Sunglasses)
        {
            ctx.DrawRectangle(Pupil, null, new Rect(-21, Y - 5, 42, 9), 4, 4);
            ctx.DrawLine(Pen(new ImmutableSolidColorBrush(Colors.White, 0.5), 1), new Point(-18, Y - 3), new Point(-14, Y - 3));
        }
    }

    private static void Eye(DrawingContext ctx, in CompanionPose p, double x, IBrush lid, IPen rim, IPen lash)
    {
        var wide = p.Eyes == CompanionEyes.Wide;
        var r = wide ? 10 : 9;
        var center = new Point(x, Y);
        if (p.Eyes == CompanionEyes.Closed)
        {
            // Shut: the lid comes down to a curve of lashes.
            ctx.DrawGeometry(lid, rim, G($"M {x - r} {Y + 2} A {r} {r} 0 0 0 {x + r} {Y + 2} Z"));
            ctx.DrawGeometry(null, lash, G($"M {x - 7} {Y + 3} Q {x} {Y + 8} {x + 7} {Y + 3}"));
            return;
        }
        ctx.DrawEllipse(White, rim, center, r, r);
        using (ctx.PushGeometryClip(new EllipseGeometry(new Rect(x - r, Y - r, 2 * r, 2 * r))))
        {
            switch (p.Eyes)
            {
                case CompanionEyes.Down:
                    // Half-lidded, looking down at the work.
                    DrawPupil(ctx, x + 1, Y + 3, 4.2);
                    ctx.DrawRectangle(lid, null, new Rect(x - r - 1, Y - r - 2, 2 * r + 2, r * 0.96 + 2));
                    break;
                case CompanionEyes.Happy:
                    // Smiling: the lower lid pushes up into a crescent.
                    DrawPupil(ctx, x, Y - 1.5, 4.2);
                    ctx.DrawGeometry(lid, null, G($"M {x - r - 1} {Y + 2} Q {x} {Y - 5} {x + r + 1} {Y + 2} V {Y + r + 2} H {x - r - 1} Z"));
                    break;
                case CompanionEyes.Wide:
                    DrawPupil(ctx, x, Y, 3);
                    break;
                default:
                    DrawPupil(ctx, x + p.LookX * 1.4, Y + p.LookY * 1.2, 4.2);
                    break;
            }
        }
        if (p.Eyes == CompanionEyes.Down) ctx.DrawLine(rim, new Point(x - r, Y - 0.4), new Point(x + r, Y - 0.4));
        if (p.Eyes == CompanionEyes.Happy) ctx.DrawGeometry(null, rim, G($"M {x - r + 1} {Y + 1.4} Q {x} {Y - 4.6} {x + r - 1} {Y + 1.4}"));
    }

    private static void DrawPupil(DrawingContext ctx, double x, double y, double r)
    {
        ctx.DrawEllipse(Pupil, null, new Point(x, y), r, r);
        ctx.DrawEllipse(White, null, new Point(x + r * 0.36, y - r * 0.36), r * 0.3, r * 0.3);
    }
}
