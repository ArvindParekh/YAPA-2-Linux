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
using YAPA.Avalonia.Companion.Art;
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

    /// <summary>Which character it is (<see cref="CompanionArts"/>): Line, Cat, Dog, Eyes or Pip.</summary>
    public static readonly StyledProperty<string?> CharacterProperty =
        AvaloniaProperty.Register<CompanionView, string?>(nameof(Character));

    /// <summary>The timer's own text colour: Line is drawn in it.</summary>
    public static readonly StyledProperty<IBrush?> InkProperty =
        AvaloniaProperty.Register<CompanionView, IBrush?>(nameof(Ink));

    /// <summary>The colour of the card it sits on (Eyes are lidded in it); null where there's no card.</summary>
    public static readonly StyledProperty<Color?> LidProperty =
        AvaloniaProperty.Register<CompanionView, Color?>(nameof(Lid));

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
    private CompanionArt _art = CompanionArts.Find(null);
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
    public string? Character { get => GetValue(CharacterProperty); set => SetValue(CharacterProperty, value); }
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public Color? Lid { get => GetValue(LidProperty); set => SetValue(LidProperty, value); }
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
        else if (change.Property == CharacterProperty)
        {
            _art = CompanionArts.Find(Character);
            _drawn = _drawnStack = null;
            _stack.InvalidateVisual();
            Frame();
        }
        else if (change.Property == SampleClockProperty || change.Property == AccentProperty || change.Property == SideProperty
                 || change.Property == InkProperty || change.Property == LidProperty)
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
        var look = Signature(_pose, _art.Drifts(_pose.Activity));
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
        var interval = TimeSpan.FromMilliseconds(_pose.Busy ? 80 : _art.Drifts(_pose.Activity) ? 160 : 200);
        // Setting the interval restarts the timer: only when it changes.
        if (_frames.Interval != interval) _frames.Interval = interval;
    }

    /// <summary>What the character's frame would show, rounded to what the eye can tell apart at this size.</summary>
    private static (CompanionActivity, CompanionEyes, CompanionMouth, int, int, int, int, int, int, int, int, int, int, int, int, int, int, bool) Signature(CompanionPose p, bool drifting)
    {
        static int Q(double v, double step) => (int)Math.Round(v / step);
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

    private static readonly ImmutableSolidColorBrush White = Brush("#FFFFFF");
    private static readonly ImmutableSolidColorBrush HeartRed = Brush("#F27C8D");
    private static readonly ImmutableSolidColorBrush Label = new(Colors.White, 0.7);
    private static readonly ImmutableSolidColorBrush[] Covers =
        new[] { "#E8735A", "#6AA8E8", "#79C5A9", "#F2BE4A", "#B593F0", "#EC8DA6" }.Select(Brush).ToArray();
    private static readonly IPen OutlineThin = new ImmutablePen(Brush("#8A5A3C"), 1.1, lineJoin: PenLineJoin.Round);
    private static readonly Geometry HeartShape = Geometry.Parse("M 0 4.2 C -5.6 0 -5.6 -5.6 -2.1 -5.6 C -0.8 -5.6 0 -4.6 0 -3.6 C 0 -4.6 0.8 -5.6 2.1 -5.6 C 5.6 -5.6 5.6 0 0 4.2 Z");
    private static readonly Geometry Zed = Geometry.Parse("M 0 0 H 5.5 L 0 6.5 H 5.5");

    /// <summary>Puts the art's origin (its middle, on the seat) where it belongs, for a layer at <paramref name="layer"/>.</summary>
    private DrawingContext.PushedState Origin(DrawingContext ctx, Point layer)
        => ctx.PushTransform(Matrix.CreateTranslation(CharacterX - layer.X, SeatFromTop - Seat - layer.Y));

    private void RenderStack(DrawingContext ctx, Point layer)
    {
        if (!_art.HasStack) return;
        using var origin = Origin(ctx, layer);
        DrawStack(ctx, _pose);
    }

    private void RenderFlight(DrawingContext ctx, Point layer)
    {
        if (_pose.FlyingBook < 0 || !_art.HasStack) return;
        using var origin = Origin(ctx, layer);
        DrawFlyingBook(ctx, _pose);
    }

    private void RenderCharacter(DrawingContext ctx, Point layer)
    {
        using var origin = Origin(ctx, layer);
        _art.Draw(ctx, _pose, ArtColors.From(Ink, Lid));
        if (_pose.Activity == CompanionActivity.Asleep) DrawZeds(ctx, _pose.Clock, _art.ZedsAt);
        if (_pose.Heart >= 0) DrawHeart(ctx, _pose.Heart, _art.HeartAt);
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

    private void DrawZeds(DrawingContext ctx, double clock, Point from)
    {
        var brush = Accent ?? White;
        var pen = new ImmutablePen(brush is ISolidColorBrush s ? new ImmutableSolidColorBrush(s.Color) : White, 1.7, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        for (var k = 0; k < 2; k++)
        {
            var t = (clock / 2.6 + k * 0.5) % 1;
            var size = 0.7 + t * 0.6;
            using (ctx.PushOpacity(Math.Sin(t * Math.PI) * 0.8))
            using (ctx.PushTransform(Matrix.CreateScale(size, size) * Matrix.CreateTranslation(from.X + t * 12, from.Y - t * 18)))
                ctx.DrawGeometry(null, pen, Zed);
        }
    }

    private static void DrawHeart(DrawingContext ctx, double t, Point at)
    {
        var size = 0.7 + 0.4 * Math.Min(1, t * 3);
        using (ctx.PushOpacity(1 - t * t))
        using (ctx.PushTransform(Matrix.CreateScale(size, size) * Matrix.CreateTranslation(at.X, at.Y - t * 14)))
            ctx.DrawGeometry(HeartRed, null, HeartShape);
    }
}
