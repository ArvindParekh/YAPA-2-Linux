#nullable enable
using System;
using YAPA.Shared.Contracts;

namespace YAPA.Shared.Companion;

/// <summary>What the companion is doing, from the timer's state.</summary>
public enum CompanionActivity
{
    /// <summary>Waiting for you: feet swinging, eyes on the pointer.</summary>
    Idle,
    /// <summary>A pomodoro is running: it writes it in its notebook, a line at a time.</summary>
    Writing,
    /// <summary>The pomodoro is paused, or done and not yet followed by a break: the notebook is closed.</summary>
    Holding,
    /// <summary>A break: tea.</summary>
    Tea,
    /// <summary>An interval just ended: arms up.</summary>
    Cheer,
    /// <summary>Late at night, or nothing has happened for a long while.</summary>
    Asleep,
}

public enum CompanionEyes { Open, Down, Happy, Closed, Wide }

public enum CompanionMouth { Smile, Flat, Focus, O }

/// <summary>What the brain reads from the timer each frame.</summary>
/// <param name="Progress">How far through the interval, 0 to 1.</param>
/// <param name="DoneToday">Pomodoros finished today: the stack of notebooks beside it.</param>
/// <param name="LifetimeHours">All the focus ever recorded: how far its sprout has grown.</param>
/// <param name="Still">The look setting that turns pulsing off: the cheer holds still too.</param>
public readonly record struct CompanionInputs(
    PomodoroPhase Phase,
    bool BreakInterval,
    bool Alerting,
    double Progress,
    int DoneToday,
    double LifetimeHours,
    bool OffRecord,
    DateTime LocalNow,
    bool Still);

/// <summary>
/// One frame of the companion: everything the drawing needs, in the art's own units. Offsets are in
/// design pixels, angles in degrees, phases and progress from 0 to 1 (negative when not happening).
/// </summary>
public readonly record struct CompanionPose
{
    public CompanionActivity Activity { get; init; }
    public double Bob { get; init; }
    public double Squash { get; init; }
    public CompanionEyes Eyes { get; init; }
    public double LookX { get; init; }
    public double LookY { get; init; }
    public CompanionMouth Mouth { get; init; }
    public double FootLeft { get; init; }
    public double FootRight { get; init; }
    /// <summary>Raised arms' swing, for the cheer.</summary>
    public double Wave { get; init; }
    /// <summary>Lines written so far (of <see cref="CompanionBrain.Lines"/>), with the current one's written part.</summary>
    public int LinesDone { get; init; }
    public double LineWritten { get; init; }
    /// <summary>The pencil's scribble about its place on the line.</summary>
    public double PencilJitterX { get; init; }
    public double PencilJitterY { get; init; }
    public double MugLift { get; init; }
    /// <summary>Time in seconds, for things that just loop (steam, the z's).</summary>
    public double Clock { get; init; }
    public int Stack { get; init; }
    /// <summary>A finished notebook on its way to the stack.</summary>
    public double FlyingBook { get; init; }
    /// <summary>The little heart after a poke.</summary>
    public double Heart { get; init; }
    public int Sprout { get; init; }
    public bool Sunglasses { get; init; }

    /// <summary>
    /// Something is moving smoothly right now (a scribble, a hop, a wave): the view draws fast frames
    /// while this holds and slow ones otherwise, and only redraws when the picture actually changed.
    /// </summary>
    public bool Busy { get; init; }
}

/// <summary>How far the sprout on its head has grown, from all the focus ever recorded.</summary>
public static class CompanionGrowth
{
    /// <summary>Hours of focus at which each stage begins: seed, two leaves, three, a bud, a flower.</summary>
    public static readonly double[] Thresholds = [0, 10, 50, 150, 400];

    public static readonly string[] Names = ["a seed", "a sprout", "a seedling", "a bud", "in flower"];

    public static int Stage(double hours)
    {
        var stage = 0;
        for (var i = 1; i < Thresholds.Length; i++)
            if (hours >= Thresholds[i]) stage = i;
        return stage;
    }

    /// <summary>Hours of focus at which the next stage begins, or null in full flower.</summary>
    public static double? NextAt(double hours)
    {
        var stage = Stage(hours);
        return stage + 1 < Thresholds.Length ? Thresholds[stage + 1] : null;
    }
}

/// <summary>
/// The companion's behaviour: which activity the timer's state calls for, and the small, irregular
/// life on top of it (blinks, glances, sips, a hop now and then) that makes it feel awake rather than
/// looped. Pure and clocked from outside, so it can be tested and so a hidden window costs nothing.
/// </summary>
public sealed class CompanionBrain
{
    /// <summary>Lines in the notebook, six a page: a full pomodoro fills both pages.</summary>
    public const int Lines = 12;

    /// <summary>How long nothing may happen before it nods off, timer idle.</summary>
    public static readonly TimeSpan NodsOffAfter = TimeSpan.FromMinutes(40);

    private const double BlinkLength = 0.13;
    private const double WritingRhythm = 5.2, WritingSpurt = 1.8, StrokeLength = 0.28;
    private const double FeetRhythm = 15, FeetSwing = 3.2;
    private const double BookFlight = 0.9;
    private const double HeartLength = 1.1;

    private readonly Random _random;
    private double _nextBlink;
    private double _blinkUntil = -1;
    private double _nextBeat;            // the next small action (glance, hop, sip, yawn)
    private double _beatStart = -1;
    private Beat _beat;
    private double _pokedAt = -1000;
    private double _bookAt = -10;
    private int _shownStack = -1;
    private PomodoroPhase _phase = (PomodoroPhase)(-1);
    private DateTime _quietSince;
    private double _lastClock;

    private enum Beat { Glance, LookAround, Sip, Yawn }

    public CompanionBrain(int seed = 0)
    {
        _random = seed == 0 ? new Random() : new Random(seed);
        _nextBlink = 1 + _random.NextDouble() * 3;
        _nextBeat = 8 + _random.NextDouble() * 10;
    }

    /// <summary>Where the pointer is, relative to its eyes, in design pixels; null when far or unknown.</summary>
    public (double X, double Y)? LookTarget { get; set; }

    /// <summary>The pointer is on it.</summary>
    public bool Hovered { get; set; }

    /// <summary>A click on it: a hop and a heart, and it wakes up.</summary>
    public void Poke()
    {
        _pokedAt = _lastClock;
        _quietSince = DateTime.MinValue;
    }

    /// <summary>The pose at <paramref name="clock"/> seconds (any steady clock) for the timer's state.</summary>
    public CompanionPose Update(in CompanionInputs input, double clock)
    {
        _lastClock = clock;
        if (input.Phase != _phase)
        {
            _phase = input.Phase;
            _quietSince = input.LocalNow;
            _beatStart = -1;
            _nextBeat = clock + 6 + _random.NextDouble() * 8;
        }
        if (_quietSince == DateTime.MinValue) _quietSince = input.LocalNow;

        // A new pomodoro on the stack: the finished notebook flies there before the stack shows it.
        var done = Math.Max(0, input.DoneToday);
        if (_shownStack < 0) _shownStack = done;
        else if (done > _shownStack)
        {
            _bookAt = clock;
            _shownStack = done;
        }
        else if (done < _shownStack) _shownStack = done; // a new day
        var flight = clock - _bookAt < BookFlight ? (clock - _bookAt) / BookFlight : -1;

        var activity = ActivityFor(input);
        var pose = new CompanionPose
        {
            Activity = activity,
            Clock = clock,
            Squash = 1,
            Eyes = CompanionEyes.Open,
            Mouth = CompanionMouth.Smile,
            Stack = flight >= 0 ? done - 1 : done,
            FlyingBook = flight,
            Sprout = CompanionGrowth.Stage(input.LifetimeHours),
            Sunglasses = input.OffRecord,
            Heart = clock - _pokedAt < HeartLength ? (clock - _pokedAt) / HeartLength : -1,
        };

        // Breathing, under everything: in a few small steps rather than a slide, so a resting companion
        // costs a handful of frames a second, not a stream of them.
        // Only at rest: writing and waiting with the notebook, it holds still and the pencil does the moving.
        if (activity is CompanionActivity.Idle or CompanionActivity.Tea or CompanionActivity.Asleep)
        {
            var breath = Math.Round(Math.Sin(clock * Math.Tau / (activity == CompanionActivity.Asleep ? 4.6 : 3.6)));
            pose = pose with { Bob = breath * 0.5, Squash = 1 + breath * 0.01 };
        }

        pose = activity switch
        {
            CompanionActivity.Writing => Writing(pose, input, clock),
            CompanionActivity.Holding => pose with { Mouth = CompanionMouth.Flat },
            CompanionActivity.Tea => Tea(pose, input, clock),
            CompanionActivity.Cheer => Cheer(pose, input, clock),
            CompanionActivity.Asleep => pose with { Eyes = CompanionEyes.Closed, Mouth = CompanionMouth.Flat, Bob = pose.Bob + 1 },
            _ => Idle(pose, input, clock),
        };

        pose = Look(pose, activity);
        pose = Blink(pose, clock);
        pose = Hop(pose, clock);
        return pose with { Busy = pose.Busy || pose.Heart >= 0 || flight >= 0 };
    }

    private CompanionActivity ActivityFor(in CompanionInputs input)
    {
        switch (input.Phase)
        {
            case PomodoroPhase.Work:
                return CompanionActivity.Writing;
            case PomodoroPhase.Break:
                return CompanionActivity.Tea;
            case PomodoroPhase.Pause:
                return input.BreakInterval ? CompanionActivity.Tea : CompanionActivity.Holding;
            case PomodoroPhase.WorkEnded when input.Alerting:
            case PomodoroPhase.BreakEnded when input.Alerting:
                return CompanionActivity.Cheer;
            case PomodoroPhase.WorkEnded when !Drowsy(input):
                return CompanionActivity.Holding;
        }
        return Drowsy(input) && !Hovered && _lastClock - _pokedAt > 20 ? CompanionActivity.Asleep : CompanionActivity.Idle;
    }

    /// <summary>Night, or the timer has sat idle a long while.</summary>
    private bool Drowsy(in CompanionInputs input)
    {
        var hour = input.LocalNow.Hour;
        return hour >= 23 || hour < 5 || input.LocalNow - _quietSince > NodsOffAfter;
    }

    private CompanionPose Writing(CompanionPose pose, in CompanionInputs input, double clock)
    {
        var lines = Math.Clamp(input.Progress, 0, 1) * Lines;
        var done = Math.Min(Lines - 1, (int)lines);
        pose = pose with
        {
            Eyes = CompanionEyes.Down,
            Mouth = CompanionMouth.Focus,
            LinesDone = done,
            LineWritten = Math.Min(1, lines - done),
        };
        // It writes in spurts, the way people do: a couple of seconds of quick small strokes about the end
        // of the line, then a pause. The pauses are what let the frames rest.
        var spurt = clock % WritingRhythm;
        if (spurt < WritingSpurt)
        {
            // Stroke by stroke: the pencil hops between a few spots a few times a second, which reads as
            // writing and costs a handful of frames rather than a stream.
            var stroke = Math.Floor(clock / StrokeLength);
            pose = pose with
            {
                PencilJitterX = Math.Sin(stroke * 2.7) * 1.1,
                PencilJitterY = (stroke % 2) * -0.6,
                Busy = true,
            };
        }
        // Now and then it looks up at you, then back to the page.
        if (Due(clock, () => Beat.Glance, 25, 55) is { T: < 1.7 })
            pose = pose with { Eyes = CompanionEyes.Open, LookX = 0, LookY = 0, Mouth = CompanionMouth.Smile, PencilJitterX = 0, PencilJitterY = 0 };
        return pose;
    }

    private CompanionPose Tea(CompanionPose pose, in CompanionInputs input, double clock)
    {
        pose = pose with { Eyes = CompanionEyes.Happy, Mouth = CompanionMouth.Smile };
        if (input.Phase == PomodoroPhase.Pause) return pose;
        if (Due(clock, () => Beat.Sip, 9, 16) is { T: < 1.5 } sip)
        {
            var t = sip.T;
            var lift = Math.Sin(Math.Min(1, t / 1.5) * Math.PI);
            pose = pose with { MugLift = lift * 4, Eyes = lift > 0.4 ? CompanionEyes.Closed : pose.Eyes, Busy = true };
        }
        return pose;
    }

    private static CompanionPose Cheer(CompanionPose pose, in CompanionInputs input, double clock)
    {
        if (input.Still) return pose with { Eyes = CompanionEyes.Wide, Mouth = CompanionMouth.O, Wave = 0 };
        var beat = Math.Sin(clock * Math.Tau * 2.1);
        return pose with
        {
            Eyes = CompanionEyes.Wide,
            Mouth = CompanionMouth.O,
            Wave = beat * 13,
            Busy = true,
            Bob = -Math.Abs(beat) * 2.4,
            Squash = 1 + Math.Abs(beat) * 0.03,
        };
    }

    private CompanionPose Idle(CompanionPose pose, in CompanionInputs input, double clock)
    {
        // Now and then its feet swing, slowly and out of step, easing in and out.
        var swing = clock % FeetRhythm;
        if (swing < FeetSwing)
        {
            var ease = Math.Sin(swing / FeetSwing * Math.PI);
            pose = pose with
            {
                FootLeft = Math.Sin(clock * 2.6) * 1.8 * ease,
                FootRight = Math.Sin(clock * 2.6 + 2.4) * 1.8 * ease,
                Busy = true,
            };
        }
        var late = input.LocalNow.Hour >= 21 || input.LocalNow.Hour < 6;
        if (Due(clock, () => late && _random.NextDouble() < 0.5 ? Beat.Yawn : Beat.LookAround, 16, 36) is not { } beat) return pose;
        var t = beat.T;
        switch (beat.Beat)
        {
            case Beat.LookAround when t < 2.6:
                // Left, then right, then back to you.
                var side = t < 0.9 ? -1 : t < 1.9 ? 1 : 0;
                return pose with { LookX = side * 2.6, LookY = -0.6, Busy = t % 1 < 0.3 };
            case Beat.Yawn when t < 1.6:
                return pose with { Eyes = CompanionEyes.Closed, Mouth = CompanionMouth.O, Squash = pose.Squash + Math.Sin(t / 1.6 * Math.PI) * 0.04 };
        }
        return pose;
    }

    /// <summary>
    /// The little actions on their own irregular clock. When one is due, <paramref name="pick"/> chooses
    /// it, and while it runs this returns it with the seconds it has been running (the caller decides how
    /// long it lasts); otherwise null. A phase change cancels whatever was running.
    /// </summary>
    private (Beat Beat, double T)? Due(double clock, Func<Beat> pick, double minGap, double maxGap)
    {
        if (_beatStart >= 0)
        {
            var t = clock - _beatStart;
            if (t < 3) return (_beat, t);
            _beatStart = -1;
            _nextBeat = clock + minGap + _random.NextDouble() * (maxGap - minGap);
            return null;
        }
        if (clock < _nextBeat) return null;
        _beat = pick();
        _beatStart = clock;
        return (_beat, 0);
    }

    private CompanionPose Look(CompanionPose pose, CompanionActivity activity)
    {
        if (pose.Eyes != CompanionEyes.Open || LookTarget is not { } v) return pose;
        if (activity is CompanionActivity.Asleep or CompanionActivity.Cheer) return pose;
        // Only the idle and the glancing look at the pointer; a look set by a beat wins.
        if (pose.LookX != 0 || (activity != CompanionActivity.Idle && activity != CompanionActivity.Writing && !Hovered)) return pose;
        var length = Math.Sqrt(v.X * v.X + v.Y * v.Y);
        if (length < 0.5) return pose;
        var reach = Math.Min(1, length / 60);
        return pose with
        {
            LookX = v.X / length * 2.6 * reach,
            LookY = v.Y / length * 1.9 * reach,
            Mouth = Hovered ? CompanionMouth.Smile : pose.Mouth,
        };
    }

    private CompanionPose Blink(CompanionPose pose, double clock)
    {
        if (clock >= _nextBlink)
        {
            _blinkUntil = clock + BlinkLength;
            // Sometimes twice.
            _nextBlink = clock + (_random.NextDouble() < 0.18 ? 0.32 : 2.4 + _random.NextDouble() * 3.8);
        }
        return clock < _blinkUntil && pose.Eyes is CompanionEyes.Open or CompanionEyes.Wide
            ? pose with { Eyes = CompanionEyes.Closed }
            : pose;
    }

    private CompanionPose Hop(CompanionPose pose, double clock)
    {
        var t = clock - _pokedAt;
        if (t is < 0 or > 0.55) return pose;
        var up = Math.Sin(t / 0.55 * Math.PI);
        return pose with { Busy = true, Bob = pose.Bob - up * 6, Squash = 1 - up * 0.05, Eyes = CompanionEyes.Happy, Mouth = CompanionMouth.Smile };
    }
}
