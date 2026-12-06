using System;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Avalonia.VisualTree;
using YAPA.Avalonia.Platform.Linux.X11;
using YAPA.Avalonia.ViewModels;
using YAPA.Shared.Companion;

namespace YAPA.Avalonia.Companion;

/// <summary>
/// The companion, drawn: a small gumdrop with a sprout on its head that sits on the timer's top edge
/// and lives the timer's day (writes the pomodoro in a notebook, drinks tea on breaks, stacks the
/// day's finished notebooks beside it). All vector, from the pose <see cref="CompanionBrain"/> gives
/// each frame, so it's crisp at any size and needs no assets.
/// </summary>
/// <remarks>
/// Laid out in design pixels (<see cref="DesignWidth"/> × <see cref="DesignHeight"/>), scaled with the
/// timer by whatever holds it. The art is drawn around the character's own origin: x = 0 its middle,
/// y = <see cref="Seat"/> the line it sits on, which the host puts on the face's top edge. Its feet hang
/// <see cref="Overhang"/> below that line, over the face.
/// </remarks>
public sealed class CompanionView : Control
{
    public const double DesignWidth = 150;
    public const double DesignHeight = 80;
    /// <summary>Where, from the top of the control, it sits: the host lines this up with the face's top edge.</summary>
    public const double SeatFromTop = 64;
    public const double Overhang = DesignHeight - SeatFromTop;

    private const double Seat = 84;              // the seat line in the art's own coordinates
    private const double CharacterInset = 36;    // the character's middle, from the control's near edge
    private const int MaxStack = 18;             // three piles of six

    public static readonly StyledProperty<TimerViewModel?> TimerProperty =
        AvaloniaProperty.Register<CompanionView, TimerViewModel?>(nameof(Timer));

    public static readonly StyledProperty<CompanionSide> SideProperty =
        AvaloniaProperty.Register<CompanionView, CompanionSide>(nameof(Side));

    /// <summary>The colour of what floats around it (the z's), from the timer's own text colour.</summary>
    public static readonly StyledProperty<IBrush?> AccentProperty =
        AvaloniaProperty.Register<CompanionView, IBrush?>(nameof(Accent));

    public static readonly StyledProperty<bool> StillProperty =
        AvaloniaProperty.Register<CompanionView, bool>(nameof(Still));

    /// <summary>A fixed scene for previews and tests: no timer, no clock, no pointer.</summary>
    public static readonly StyledProperty<CompanionInputs?> SampleProperty =
        AvaloniaProperty.Register<CompanionView, CompanionInputs?>(nameof(Sample));

    public static readonly StyledProperty<double> SampleClockProperty =
        AvaloniaProperty.Register<CompanionView, double>(nameof(SampleClock), 0.2);

    static CompanionView()
    {
        AffectsArrange<CompanionView>(SideProperty);
    }

    private readonly CompanionBrain _brain;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _frames;
    private CompanionPose _pose;
    private object? _drawn;
    private object? _drawnStack;
    private bool _flew;
    private readonly Layer _character, _stack, _flight;
    private double _lastPointerRead = -1;
    private CompanionService? _service;

    public CompanionView() : this(0) { }

    public CompanionView(int seed)
    {
        _brain = new CompanionBrain(seed);
        Width = DesignWidth;
        Height = DesignHeight;
        ClipToBounds = false;
        _frames = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(200) };
        _frames.Tick += (_, _) => Frame();
        // Three layers, so a frame repaints as little of the window as it can: the character (it moves),
        // the day's stack (it changes a few times a day) and the flight of a finished notebook between them.
        _stack = new Layer(RenderStack) { IsHitTestVisible = false };
        _character = new Layer(RenderCharacter) { Cursor = new Cursor(StandardCursorType.Hand) };
        _flight = new Layer(RenderFlight) { IsHitTestVisible = false };
        VisualChildren.Add(_stack);
        VisualChildren.Add(_character);
        VisualChildren.Add(_flight);
    }

    /// <summary>A layer of the companion: draws with its owner's code, offset to its own place.</summary>
    private sealed class Layer(Action<DrawingContext, Point> render) : Control
    {
        public override void Render(DrawingContext ctx) => render(ctx, Bounds.Position);
    }

    // The character's layer: the body and what it holds, plus room for the z's and the heart above it.
    private Rect CharacterLayerRect => new(Math.Max(0, CharacterX - 38), 0, 88, DesignHeight);

    private void ArrangeLayers()
    {
        var c = CharacterLayerRect;
        _character.Arrange(c);
        _stack.Arrange(Side == CompanionSide.Left ? new Rect(c.Right, 0, Math.Max(0, DesignWidth - c.Right), DesignHeight) : new Rect(0, 0, c.X, DesignHeight));
        _flight.Arrange(new Rect(0, 0, DesignWidth, DesignHeight));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(DesignWidth, DesignHeight);
        _character.Measure(size);
        _stack.Measure(size);
        _flight.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        ArrangeLayers();
        return new Size(DesignWidth, DesignHeight);
    }

    public TimerViewModel? Timer { get => GetValue(TimerProperty); set => SetValue(TimerProperty, value); }
    public CompanionSide Side { get => GetValue(SideProperty); set => SetValue(SideProperty, value); }
    public IBrush? Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public bool Still { get => GetValue(StillProperty); set => SetValue(StillProperty, value); }
    public CompanionInputs? Sample { get => GetValue(SampleProperty); set => SetValue(SampleProperty, value); }
    public double SampleClock { get => GetValue(SampleClockProperty); set => SetValue(SampleClockProperty, value); }

    /// <summary>The character's middle, in this control's coordinates: where hosts anchor it.</summary>
    public double CharacterX => Side == CompanionSide.Left ? CharacterInset : DesignWidth - CharacterInset;

    /// <summary>The character itself, in this control's coordinates: the part of it that takes clicks.</summary>
    public Rect CharacterArea => new(CharacterX - 34, 18, 68, DesignHeight - 18);

    // ── Life ────────────────────────────────────────────────────────────────

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _service ??= App.Bootstrapper?.TryResolve<CompanionService>();
        if (Sample == null) _frames.Start();
        Frame();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _frames.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty || change.Property == SampleProperty)
        {
            if (IsVisible && Sample == null && TopLevel.GetTopLevel(this) != null) _frames.Start();
            else _frames.Stop();
            Frame();
        }
        else if (change.Property == SampleClockProperty || change.Property == AccentProperty || change.Property == SideProperty)
        {
            _drawn = _drawnStack = null;
            Frame();
        }
    }

    /// <summary>One frame: ask the brain for the pose, redraw what changed, and pick the pace of the next.</summary>
    private void Frame()
    {
        if (Sample is { } sample)
        {
            _pose = _brain.Update(sample, SampleClock);
            ArrangeLayers();
            _character.InvalidateVisual();
            _stack.InvalidateVisual();
            _flight.InvalidateVisual();
            return;
        }
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        // A window hidden to the tray keeps its controls "visible": stop drawing for nobody.
        if (top is Window { IsVisible: false })
        {
            _frames.Interval = TimeSpan.FromMilliseconds(500);
            return;
        }
        var clock = _clock.Elapsed.TotalSeconds;
        var timer = Timer;
        var inputs = new CompanionInputs(
            timer?.Phase ?? default,
            timer?.IsBreakInterval ?? false,
            timer?.IsAlerting ?? false,
            timer?.Progress ?? 0,
            timer?.Goal.Done ?? 0,
            _service?.LifetimeHours ?? 0,
            timer?.IsOffRecord ?? false,
            DateTime.Now,
            Still);
        if (clock - _lastPointerRead > 0.1)
        {
            _lastPointerRead = clock;
            _brain.LookTarget = PointerFromEyes();
        }
        _pose = _brain.Update(inputs, clock);
        // Each layer is redrawn only when its own picture changed (the stack hardly ever does): the window
        // repaints what's under every redrawn layer, which is most of the companion's cost.
        var look = Signature(_pose);
        if (!Equals(look, _drawn))
        {
            _drawn = look;
            _character.InvalidateVisual();
        }
        var books = (_pose.Stack, Side);
        if (!Equals(books, _drawnStack))
        {
            _drawnStack = books;
            _stack.InvalidateVisual();
        }
        if (_pose.FlyingBook >= 0 || _flew)
        {
            _flew = _pose.FlyingBook >= 0;
            _flight.InvalidateVisual();
        }
        // Quicker frames while something moves (a spurt of writing, a hop, a wave), slow ones for breathing,
        // blinks and glances; the z's and the steam drift at an easy pace.
        var interval = TimeSpan.FromMilliseconds(_pose.Busy ? 80 : _pose.Activity is CompanionActivity.Asleep or CompanionActivity.Tea ? 160 : 200);
        // Setting the interval restarts the timer: only when it changes.
        if (_frames.Interval != interval) _frames.Interval = interval;
    }

    /// <summary>What the character's frame would show, rounded to what the eye can tell apart at this size.</summary>
    private static (CompanionActivity, CompanionEyes, CompanionMouth, int, int, int, int, int, int, int, int, int, int, int, int, int, int, bool) Signature(CompanionPose p)
    {
        static int Q(double v, double step) => (int)Math.Round(v / step);
        var drifting = p.Activity is CompanionActivity.Asleep or CompanionActivity.Tea;
        return (p.Activity, p.Eyes, p.Mouth, Q(p.Bob, 0.25), Q(p.Squash, 0.004), Q(p.LookX, 0.3), Q(p.LookY, 0.3),
            Q(p.FootLeft, 0.3), Q(p.FootRight, 0.3), Q(p.Wave, 1), p.LinesDone, Q(p.LineWritten, 0.04), Q(p.PencilJitterX + p.PencilJitterY * 3, 0.25),
            Q(p.MugLift, 0.3), drifting ? Q(p.Clock, 0.16) : 0, Q(p.Heart, 0.03), p.Sprout, p.Sunglasses);
    }

    /// <summary>The pointer relative to its eyes, in design pixels; null when unknown.</summary>
    private (double X, double Y)? PointerFromEyes()
    {
        if (YAPA.Avalonia.Platform.DesktopSources.Pointer() is not { } pointer) return null;
        var eyes = this.PointToScreen(new Point(CharacterX, SeatFromTop - (Seat - 60)));
        // Screen pixels to design pixels: the control's on-screen width against its design width.
        var topLeft = this.PointToScreen(new Point(0, 0));
        var right = this.PointToScreen(new Point(DesignWidth, 0));
        var scale = Math.Max(0.1, (right.X - topLeft.X) / DesignWidth);
        return ((pointer.X - eyes.X) / scale, (pointer.Y - eyes.Y) / scale);
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _brain.Hovered = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _brain.Hovered = false;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        // Not handled: a press on it still drags the timer, like a press anywhere on the face.
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) _brain.Poke();
    }

    // ── Drawing ─────────────────────────────────────────────────────────────

    private static ImmutableSolidColorBrush Brush(string hex) => new(Color.Parse(hex));

    private static readonly ImmutableSolidColorBrush Body = Brush("#FBDDBF");
    private static readonly ImmutableSolidColorBrush Shade = Brush("#F0C29C");
    private static readonly ImmutableSolidColorBrush Ink = Brush("#2B211C");
    private static readonly ImmutableSolidColorBrush Cheek = Brush("#F59C86");
    private static readonly ImmutableSolidColorBrush Paper = Brush("#FFFDF6");
    private static readonly ImmutableSolidColorBrush PencilWood = Brush("#F5BF45");
    private static readonly ImmutableSolidColorBrush Mug = Brush("#86CDB9");
    private static readonly ImmutableSolidColorBrush Leaf = Brush("#8ED39A");
    private static readonly ImmutableSolidColorBrush Petal = Brush("#F7A7B8");
    private static readonly ImmutableSolidColorBrush FlowerHeart = Brush("#F7C948");
    private static readonly ImmutableSolidColorBrush Glasses = Brush("#1E1A18");
    private static readonly ImmutableSolidColorBrush HeartRed = Brush("#F27C8D");
    private static readonly ImmutableSolidColorBrush White = Brush("#FFFFFF");
    private static readonly ImmutableSolidColorBrush Highlight = new(Colors.White, 0.38);
    private static readonly ImmutableSolidColorBrush CheekBlush = new(Color.Parse("#F59C86"), 0.6);
    private static readonly ImmutableSolidColorBrush ShadeSoft = new(Color.Parse("#F0C29C"), 0.55);
    private static readonly ImmutableSolidColorBrush Steam = new(Colors.White, 0.6);
    private static readonly ImmutableSolidColorBrush Label = new(Colors.White, 0.7);
    private static readonly ImmutableSolidColorBrush[] Covers =
        new[] { "#E8735A", "#6AA8E8", "#79C5A9", "#F2BE4A", "#B593F0", "#EC8DA6" }.Select(Brush).ToArray();

    private static readonly ImmutableSolidColorBrush OutlineBrush = Brush("#8A5A3C");
    private static readonly IPen Outline = new ImmutablePen(OutlineBrush, 1.6, lineJoin: PenLineJoin.Round);
    private static readonly IPen OutlineThin = new ImmutablePen(OutlineBrush, 1.1, lineJoin: PenLineJoin.Round);
    private static readonly IPen OutlineHair = new ImmutablePen(OutlineBrush, 0.9);
    private static readonly IPen InkPen = new ImmutablePen(Ink, 2.3, lineCap: PenLineCap.Round);
    private static readonly IPen MouthPen = new ImmutablePen(Ink, 1.9, lineCap: PenLineCap.Round);
    private static readonly IPen WritingPen = new ImmutablePen(Brush("#8F8476"), 0.9, lineCap: PenLineCap.Round);
    private static readonly IPen Stem = new ImmutablePen(Brush("#3F8E58"), 1.8, lineCap: PenLineCap.Round);
    private static readonly IPen LeafEdge = new ImmutablePen(Brush("#3F8E58"), 1.2, lineJoin: PenLineJoin.Round);
    private static readonly IPen SteamPen = new ImmutablePen(Steam, 1.5, lineCap: PenLineCap.Round);
    private static readonly IPen ArmOutline = new ImmutablePen(OutlineBrush, 8.6, lineCap: PenLineCap.Round);
    private static readonly IPen ArmFill = new ImmutablePen(Body, 6, lineCap: PenLineCap.Round);
    private static readonly IPen HandleOutline = new ImmutablePen(OutlineBrush, 2.6, lineCap: PenLineCap.Round);
    private static readonly IPen GlassesBridge = new ImmutablePen(Glasses, 1.4, lineCap: PenLineCap.Round);
    private static readonly IPen Glint = new ImmutablePen(new ImmutableSolidColorBrush(Colors.White, 0.55), 1, lineCap: PenLineCap.Round);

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
    private static readonly Geometry NotebookOpen = Geometry.Parse("M -24 70 Q -12 68 0 71 Q 12 68 24 70 L 24 86 Q 12 84 0 87 Q -12 84 -24 86 Z");
    private static readonly Geometry PencilTip = Geometry.Parse("M -1.6 0 L 0 3.4 L 1.6 0 Z");
    private static readonly Geometry MugHandle = Geometry.Parse("M 8.5 71.5 Q 15.5 71.5 15.5 76 Q 15.5 80.5 8.5 80.5");
    private static readonly Geometry HeartShape = Geometry.Parse("M 0 4.2 C -5.6 0 -5.6 -5.6 -2.1 -5.6 C -0.8 -5.6 0 -4.6 0 -3.6 C 0 -4.6 0.8 -5.6 2.1 -5.6 C 5.6 -5.6 5.6 0 0 4.2 Z");
    private static readonly Geometry BudCup = Geometry.Parse("M -2.2 26 Q 1 31 4.2 26 Q 3 28.6 1 28.6 Q -1 28.6 -2.2 26 Z");
    private static readonly Geometry Zed = Geometry.Parse("M 0 0 H 5.5 L 0 6.5 H 5.5");

    /// <summary>Puts the art's origin (its middle, on the seat) where it belongs, for a layer at <paramref name="layer"/>.</summary>
    private DrawingContext.PushedState Origin(DrawingContext ctx, Point layer)
        => ctx.PushTransform(Matrix.CreateTranslation(CharacterX - layer.X, SeatFromTop - Seat - layer.Y));

    private void RenderStack(DrawingContext ctx, Point layer)
    {
        using var origin = Origin(ctx, layer);
        DrawStack(ctx, _pose);
    }

    private void RenderFlight(DrawingContext ctx, Point layer)
    {
        if (_pose.FlyingBook < 0) return;
        using var origin = Origin(ctx, layer);
        DrawFlyingBook(ctx, _pose);
    }

    private void RenderCharacter(DrawingContext ctx, Point layer)
    {
        var p = _pose;
        using var origin = Origin(ctx, layer);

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
            using (ctx.PushTransform(Matrix.CreateTranslation(12, -47) * Matrix.CreateRotation(-25 * Math.PI / 180) * Matrix.CreateTranslation(-12, 47)))
                ctx.DrawEllipse(Highlight, null, new Point(-12, 47), 5, 3);

            DrawSprout(ctx, p.Sprout);
            ctx.DrawEllipse(CheekBlush, null, new Point(-18, 67), 4, 2.4);
            ctx.DrawEllipse(CheekBlush, null, new Point(18, 67), 4, 2.4);
            DrawEyes(ctx, p);
            DrawMouth(ctx, p.Mouth);
            if (p.Sunglasses) DrawSunglasses(ctx);

            switch (p.Activity)
            {
                case CompanionActivity.Writing: DrawWriting(ctx, p); break;
                case CompanionActivity.Holding: DrawClosedNotebook(ctx); break;
                case CompanionActivity.Tea: DrawTea(ctx, p); break;
                case CompanionActivity.Cheer: DrawArmsUp(ctx, p.Wave); break;
                default: Hands(ctx, (-24, 78), (24, 78)); break;
            }
        }

        if (p.Activity == CompanionActivity.Asleep) DrawZeds(ctx, p.Clock);
        if (p.Heart >= 0) DrawHeart(ctx, p.Heart);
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

    private void DrawEyes(DrawingContext ctx, CompanionPose p)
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

    /// <summary>Off the record: shades. It keeps working; it just isn't looking.</summary>
    private static void DrawSunglasses(DrawingContext ctx)
    {
        ctx.DrawRectangle(Glasses, null, new Rect(-16, 56, 12, 8), 3.4, 3.4);
        ctx.DrawRectangle(Glasses, null, new Rect(4, 56, 12, 8), 3.4, 3.4);
        ctx.DrawLine(GlassesBridge, new Point(-4.5, 58.5), new Point(4.5, 58.5));
        ctx.DrawLine(Glint, new Point(-13.5, 58.2), new Point(-11, 58.2));
        ctx.DrawLine(Glint, new Point(6.5, 58.2), new Point(9, 58.2));
    }

    // The notebook's lines: two pages of six, alternating lengths so the writing looks like words.
    private static (double X, double Y, double Length) LineAt(int i)
    {
        var left = i < 6;
        var k = left ? i : i - 6;
        var length = left ? 14 - (i % 3) * 3 : 14 - (i % 2) * 4;
        return (left ? -20 : 3, 73.5 + k * 1.7, length);
    }

    private static void DrawWriting(DrawingContext ctx, CompanionPose p)
    {
        ctx.DrawGeometry(Paper, Outline, NotebookOpen);
        ctx.DrawLine(OutlineHair, new Point(0, 71), new Point(0, 87));
        for (var i = 0; i <= p.LinesDone; i++)
        {
            var (x, y, length) = LineAt(i);
            var written = i < p.LinesDone ? length : length * p.LineWritten;
            if (written > 0.3) ctx.DrawLine(WritingPen, new Point(x, y), new Point(x + written, y));
        }
        // The off hand holds the other page; the pencil sits at the end of the line being written.
        ctx.DrawEllipse(Body, Outline, new Point(p.LinesDone < 6 ? 23 : -23, 79), 4.6, 4.6);
        var (lx, ly, len) = LineAt(p.LinesDone);
        var tip = new Point(lx + len * p.LineWritten + p.PencilJitterX, ly + p.PencilJitterY);
        var tilt = Matrix.CreateRotation(-38 * Math.PI / 180);
        var place = Matrix.CreateTranslation(0, -3.4) * tilt * Matrix.CreateTranslation(tip.X, tip.Y);
        using (ctx.PushTransform(place))
        {
            ctx.DrawRectangle(PencilWood, OutlineHair, new Rect(-1.6, -15, 3.2, 15), 1.2, 1.2);
            ctx.DrawRectangle(Cheek, null, new Rect(-1.6, -15, 3.2, 3), 1, 1);
            ctx.DrawGeometry(Ink, null, PencilTip);
        }
        var grip = new Point(0, -5.5).Transform(place);
        ctx.DrawEllipse(Body, Outline, grip, 4.6, 4.6);
    }

    private static void DrawClosedNotebook(DrawingContext ctx)
    {
        ctx.DrawRectangle(Covers[0], Outline, new Rect(-17, 71, 34, 15), 2.5, 2.5);
        ctx.DrawLine(OutlineHair, new Point(-13, 71.5), new Point(-13, 85.5));
        ctx.DrawRectangle(Label, null, new Rect(-4, 75, 13, 4.5), 1, 1);
        Hands(ctx, (-18, 78), (18, 78));
    }

    private static void DrawTea(DrawingContext ctx, CompanionPose p)
    {
        using (ctx.PushTransform(Matrix.CreateTranslation(0, -p.MugLift)))
        {
            // Steam: two threads that wander up and fade.
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                foreach (var baseX in new[] { -3.0, 3.5 })
                {
                    var phase = p.Clock * 2.2 + baseX;
                    s.BeginFigure(new Point(baseX + Math.Sin(phase) * 1.2, 64), false);
                    for (var k = 1; k <= 6; k++)
                        s.LineTo(new Point(baseX + Math.Sin(phase + k * 0.9) * (1.2 + k * 0.15), 64 - k * 2.1));
                    s.EndFigure(false);
                }
            }
            ctx.DrawGeometry(null, SteamPen, g);
            ctx.DrawGeometry(null, HandleOutline, MugHandle);
            ctx.DrawRectangle(Mug, Outline, new Rect(-8.5, 68, 17, 15), 4, 4);
            Hands(ctx, (-10, 77), (10, 77));
        }
    }

    private static void DrawArmsUp(DrawingContext ctx, double wave)
    {
        foreach (var side in new[] { -1.0, 1.0 })
        {
            var shoulder = new Point(24 * side, 60);
            var turn = Matrix.CreateTranslation(-shoulder.X, -shoulder.Y) * Matrix.CreateRotation(side * wave * Math.PI / 180) * Matrix.CreateTranslation(shoulder.X, shoulder.Y);
            using (ctx.PushTransform(turn))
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

    /// <summary>Where book <paramref name="i"/> of the day's stack goes: piles of six beside it, on the seat.</summary>
    private (double X, double Y) BookAt(int i)
    {
        var pile = i / 6;
        var j = i % 6;
        var dx = 40 + pile * 23 + ((j * 7) % 3 - 1) * 1.2;
        var x = Side == CompanionSide.Left ? dx : -dx - 19;
        return (x, Seat - (j + 1) * 4.6);
    }

    private void DrawStack(DrawingContext ctx, CompanionPose p)
    {
        var count = Math.Min(MaxStack, Math.Max(0, p.Stack));
        for (var i = 0; i < count; i++) DrawBook(ctx, BookAt(i), i);
    }

    private static void DrawBook(DrawingContext ctx, (double X, double Y) at, int i)
    {
        ctx.DrawRectangle(Covers[i % Covers.Length], OutlineThin, new Rect(at.X, at.Y, 19, 4.6), 1.2, 1.2);
        ctx.DrawRectangle(Label, null, new Rect(at.X + 14, at.Y + 1, 3, 2.6), 0.6, 0.6);
    }

    private void DrawFlyingBook(DrawingContext ctx, CompanionPose p)
    {
        var index = Math.Min(MaxStack - 1, Math.Max(0, p.Stack));
        var (tx, ty) = BookAt(index);
        var t = p.FlyingBook;
        var ease = 1 - Math.Pow(1 - t, 3);
        var x = -9.5 + (tx + 9.5) * ease;
        var y = 76 + (ty - 76) * ease - Math.Sin(t * Math.PI) * 20;
        using (ctx.PushTransform(Matrix.CreateTranslation(-x - 9.5, -y - 2.3) * Matrix.CreateRotation(Math.Sin(t * Math.PI) * 0.5) * Matrix.CreateTranslation(x + 9.5, y + 2.3)))
            DrawBook(ctx, (x, y), index);
    }

    private void DrawZeds(DrawingContext ctx, double clock)
    {
        var brush = Accent ?? White;
        for (var k = 0; k < 2; k++)
        {
            var t = (clock / 2.6 + k * 0.5) % 1;
            var size = 0.7 + t * 0.6;
            var opacity = Math.Sin(t * Math.PI) * 0.8;
            using (ctx.PushOpacity(opacity))
            using (ctx.PushTransform(Matrix.CreateScale(size, size) * Matrix.CreateTranslation(20 + t * 12, 40 - t * 18)))
                ctx.DrawGeometry(null, new ImmutablePen(brush is ISolidColorBrush s ? new ImmutableSolidColorBrush(s.Color) : White, 1.7, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Zed);
        }
    }

    private static void DrawHeart(DrawingContext ctx, double t)
    {
        var size = 0.7 + 0.4 * Math.Min(1, t * 3);
        using (ctx.PushOpacity(1 - t * t))
        using (ctx.PushTransform(Matrix.CreateScale(size, size) * Matrix.CreateTranslation(17, 36 - t * 14)))
            ctx.DrawGeometry(HeartRed, null, HeartShape);
    }
}
