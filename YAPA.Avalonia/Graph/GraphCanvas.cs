using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using YAPA.Shared.Graph;

namespace YAPA.Avalonia.Graph;

/// <summary>
/// The work graph, drawn and handled: pan by dragging the background, zoom with the wheel (about the
/// pointer), drag a node and the rest follows, hover for a card, click to select (its neighbours light
/// up and the rest steps back). Zoomed out it's projects and their size; zoomed in, every pomodoro's
/// title. The layout runs only while it's settling, being dragged or replaying, so a still graph costs
/// nothing.
/// </summary>
public sealed class GraphCanvas : Control
{
    public static readonly StyledProperty<WorkGraph?> GraphProperty =
        AvaloniaProperty.Register<GraphCanvas, WorkGraph?>(nameof(Graph));

    /// <summary>Each project's colour, by key ("p:yapa 2"): assigned over the whole history so a range keeps them.</summary>
    public static readonly StyledProperty<IReadOnlyDictionary<string, Color>?> HuesProperty =
        AvaloniaProperty.Register<GraphCanvas, IReadOnlyDictionary<string, Color>?>(nameof(Hues));

    public static readonly StyledProperty<string?> SearchProperty =
        AvaloniaProperty.Register<GraphCanvas, string?>(nameof(Search));

    public static readonly StyledProperty<GraphNode?> SelectedProperty =
        AvaloniaProperty.Register<GraphCanvas, GraphNode?>(nameof(Selected), defaultBindingMode: global::Avalonia.Data.BindingMode.TwoWay);

    static GraphCanvas()
    {
        AffectsRender<GraphCanvas>(HuesProperty, SearchProperty, SelectedProperty);
        FocusableProperty.OverrideDefaultValue<GraphCanvas>(true);
    }

    public WorkGraph? Graph { get => GetValue(GraphProperty); set => SetValue(GraphProperty, value); }
    public IReadOnlyDictionary<string, Color>? Hues { get => GetValue(HuesProperty); set => SetValue(HuesProperty, value); }
    public string? Search { get => GetValue(SearchProperty); set => SetValue(SearchProperty, value); }
    public GraphNode? Selected { get => GetValue(SelectedProperty); set => SetValue(SelectedProperty, value); }

    /// <summary>A pomodoro was double-clicked: open its day.</summary>
    public event Action<GraphNode>? Opened;

    /// <summary>The replay moved on (its date, and the minutes, pomodoros and projects shown so far), or ended (null).</summary>
    public event Action<DateTime?, double, int, int>? ReplayProgress;

    private const double MinZoom = 0.06, MaxZoom = 6;
    private const double PomodoroLabelsFrom = 1.55; // zoom at which every pomodoro shows its title

    private readonly DispatcherTimer _frames;
    private ForceLayout? _layout;
    private List<int>[] _neighbours = [];
    private Dictionary<string, (double X, double Y)> _places = new(StringComparer.Ordinal);

    // The camera: world point at the middle of the view, and pixels per world unit.
    private double _cx, _cy, _zoom = 1;
    private double _toCx, _toCy, _toZoom = 1;
    private bool _flying;

    private GraphNode? _hover;
    private GraphNode? _dragged;
    private Point _pressAt, _lastPointer;
    private bool _panning, _moved;

    // The replay: pomodoros revealed in the order they happened.
    private List<GraphNode>? _replayOrder;
    private int _revealed;
    private DateTime _replayStart;
    private TimeSpan _replayLength;
    private readonly Dictionary<int, double> _shownMinutes = [];

    public GraphCanvas()
    {
        ClipToBounds = true;
        _frames = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _frames.Tick += (_, _) => Step();
    }

    public bool Replaying => _replayOrder != null;

    // ── Graph in, layout running ────────────────────────────────────────────

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == GraphProperty) Load(change.GetNewValue<WorkGraph?>());
        else if (change.Property == SelectedProperty && change.GetNewValue<GraphNode?>() is { } node && !IsOnScreen(node)) FlyTo(node.X, node.Y, _zoom);
    }

    private void Load(WorkGraph? graph)
    {
        StopReplay();
        _hover = _dragged = null;
        if (graph == null)
        {
            _layout = null;
            InvalidateVisual();
            return;
        }
        _neighbours = new List<int>[graph.Nodes.Count];
        for (var i = 0; i < _neighbours.Length; i++) _neighbours[i] = [];
        foreach (var e in graph.Edges)
        {
            _neighbours[e.A].Add(e.B);
            _neighbours[e.B].Add(e.A);
        }
        var known = _places.Count > 0 && graph.Nodes.Any(n => _places.ContainsKey(n.Key));
        _layout = new ForceLayout(graph);
        _layout.Seed(_places);
        if (known) _layout.Reheat(0.25);
        else _layout.Warm(graph.Nodes.Count < 2500 ? 140 : 60); // the first chaos happens out of sight
        if (!known || !Graph!.Nodes.Any(IsOnScreen)) Fit(animate: known);
        Run();
    }

    private void Run()
    {
        if (!_frames.IsEnabled && IsEffectivelyVisible) _frames.Start();
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Run();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _frames.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.PreviousSize.Width < 1 && Graph != null) Fit(animate: false);
    }

    /// <summary>One frame: a step of the layout, the camera's flight, the replay. Stops when there's nothing left to move.</summary>
    private void Step()
    {
        if (Graph is not { } graph || _layout is not { } layout || !IsEffectivelyVisible)
        {
            _frames.Stop();
            return;
        }
        if (_replayOrder != null) AdvanceReplay(layout);
        if (!layout.Settled) layout.Tick();
        if (_flying)
        {
            const double ease = 0.16;
            _cx += (_toCx - _cx) * ease;
            _cy += (_toCy - _cy) * ease;
            _zoom *= Math.Pow(_toZoom / _zoom, ease);
            if (Math.Abs(_toCx - _cx) * _zoom < 0.5 && Math.Abs(_toCy - _cy) * _zoom < 0.5 && Math.Abs(_toZoom / _zoom - 1) < 0.002)
            {
                (_cx, _cy, _zoom) = (_toCx, _toCy, _toZoom);
                _flying = false;
            }
        }
        InvalidateVisual();
        if (layout.Settled && !_flying && _replayOrder == null && _dragged == null)
        {
            _frames.Stop();
            foreach (var n in graph.Nodes) _places[n.Key] = (n.X, n.Y);
        }
    }

    // ── Camera ──────────────────────────────────────────────────────────────

    private Point ToScreen(double x, double y) => new((x - _cx) * _zoom + Bounds.Width / 2, (y - _cy) * _zoom + Bounds.Height / 2);

    private (double X, double Y) ToWorld(Point p) => ((p.X - Bounds.Width / 2) / _zoom + _cx, (p.Y - Bounds.Height / 2) / _zoom + _cy);

    private bool IsOnScreen(GraphNode n)
    {
        var p = ToScreen(n.X, n.Y);
        return p.X > 0 && p.Y > 0 && p.X < Bounds.Width && p.Y < Bounds.Height;
    }

    private void FlyTo(double x, double y, double zoom)
    {
        (_toCx, _toCy, _toZoom) = (x, y, Math.Clamp(zoom, MinZoom, MaxZoom));
        _flying = true;
        Run();
    }

    /// <summary>Everything shown, in view.</summary>
    public void Fit(bool animate = true) => FitTo(Graph?.Nodes.Where(n => n.Visible), animate);

    /// <summary>A project and everything linked to it, in view.</summary>
    public void FocusOn(GraphNode node)
    {
        var around = new[] { node }.Concat(_neighbours.Length > node.Index ? _neighbours[node.Index].Select(i => Graph!.Nodes[i]) : []);
        FitTo(around, animate: true, padding: 0.75);
    }

    private void FitTo(IEnumerable<GraphNode>? nodes, bool animate, double padding = 0.86)
    {
        var list = nodes?.ToList();
        if (list == null || list.Count == 0 || Bounds.Width < 10) return;
        var x0 = list.Min(n => n.X - n.Radius); var x1 = list.Max(n => n.X + n.Radius);
        var y0 = list.Min(n => n.Y - n.Radius); var y1 = list.Max(n => n.Y + n.Radius + 18);
        var zoom = Math.Min(Bounds.Width / Math.Max(60, x1 - x0), Bounds.Height / Math.Max(60, y1 - y0)) * padding;
        zoom = Math.Clamp(zoom, MinZoom, 2.4);
        if (animate) FlyTo((x0 + x1) / 2, (y0 + y1) / 2, zoom);
        else
        {
            (_cx, _cy, _zoom) = ((x0 + x1) / 2, (y0 + y1) / 2, zoom);
            (_toCx, _toCy, _toZoom) = (_cx, _cy, _zoom);
            InvalidateVisual();
        }
    }

    /// <summary>What the search found (or the selection and its neighbours), in view.</summary>
    public void FitLit()
    {
        if (Lit() is { Count: > 0 } lit && Graph is { } graph) FitTo(lit.Select(i => graph.Nodes[i]), animate: true, padding: 0.8);
    }

    public void ZoomBy(double factor) => FlyTo(_flying ? _toCx : _cx, _flying ? _toCy : _cy, (_flying ? _toZoom : _zoom) * factor);

    // ── Replay ──────────────────────────────────────────────────────────────

    /// <summary>Plays the graph growing: every pomodoro in the order it happened, its project appearing with the first.</summary>
    public void Play()
    {
        if (Graph is not { } graph || _layout is not { } layout) return;
        _replayOrder = graph.Pomodoros.OrderBy(n => n.FirstUtc).ToList();
        if (_replayOrder.Count == 0) { _replayOrder = null; return; }
        foreach (var n in graph.Nodes) n.Visible = false;
        _shownMinutes.Clear();
        _revealed = 0;
        _replayStart = DateTime.UtcNow;
        _replayLength = TimeSpan.FromSeconds(Math.Clamp(_replayOrder.Count * 0.035, 6, 16));
        Selected = null;
        (_cx, _cy, _zoom) = (0, 0, 1.4);
        (_toCx, _toCy, _toZoom) = (_cx, _cy, _zoom);
        layout.Reheat(0.6);
        Run();
    }

    public void StopReplay()
    {
        if (_replayOrder == null) return;
        foreach (var n in Graph?.Nodes ?? []) n.Visible = true;
        _replayOrder = null;
        _shownMinutes.Clear();
        _layout?.Reheat(0.2);
        ReplayProgress?.Invoke(null, 0, 0, 0);
        Fit();
    }

    private void AdvanceReplay(ForceLayout layout)
    {
        var order = _replayOrder!;
        var t = Math.Clamp((DateTime.UtcNow - _replayStart) / _replayLength, 0, 1);
        // Gently in and out, so the first pomodoros and the last ones can be watched.
        var eased = t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2;
        var target = (int)Math.Round(eased * order.Count);
        var nodes = Graph!.Nodes;
        while (_revealed < target)
        {
            var n = order[_revealed++];
            foreach (var p in n.Projects)
            {
                var project = nodes[p];
                if (!project.Visible)
                {
                    project.Visible = true;
                    layout.PlaceNear(project);
                }
                _shownMinutes[p] = _shownMinutes.GetValueOrDefault(p) + n.Minutes;
            }
            n.Visible = true;
            layout.PlaceNear(n);
            layout.Reheat(0.35);
        }
        if (_revealed > 0)
            ReplayProgress?.Invoke(order[_revealed - 1].FirstUtc.ToLocalTime(), order.Take(_revealed).Sum(n => n.Minutes), _revealed, _shownMinutes.Count);
        // The camera keeps everything shown in view as it grows.
        if (_revealed % 6 == 0 || t >= 1) FitTo(nodes.Where(x => x.Visible), animate: true);
        if (t >= 1)
        {
            _replayOrder = null;
            _shownMinutes.Clear();
            ReplayProgress?.Invoke(null, 0, 0, 0);
        }
    }

    // ── Pointer ─────────────────────────────────────────────────────────────

    private GraphNode? HitTest(Point p)
    {
        if (Graph is not { } graph) return null;
        GraphNode? best = null;
        var bestDistance = double.MaxValue;
        foreach (var n in graph.Nodes)
        {
            if (!n.Visible) continue;
            var s = ToScreen(n.X, n.Y);
            var reach = Math.Max(PixelRadius(n), 4) + 4;
            var d = Math.Sqrt((s.X - p.X) * (s.X - p.X) + (s.Y - p.Y) * (s.Y - p.Y));
            // Projects win ties: they sit under their pomodoros' edges.
            var score = d - (n.Kind == GraphNodeKind.Project ? 2 : 0);
            if (d <= reach && score < bestDistance)
            {
                best = n;
                bestDistance = score;
            }
        }
        return best;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed) return;
        _pressAt = _lastPointer = point.Position;
        _moved = false;
        if (e.ClickCount == 2 && HitTest(point.Position) is { } twice)
        {
            if (twice.Kind == GraphNodeKind.Project) FocusOn(twice);
            else Opened?.Invoke(twice);
            e.Handled = true;
            return;
        }
        _dragged = HitTest(point.Position);
        if (_dragged != null)
        {
            _dragged.Pinned = true;
            if (_layout != null) _layout.AlphaTarget = 0.25;
            _layout?.Reheat(0.25);
            Run();
        }
        else _panning = true;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (!_moved && (Math.Abs(p.X - _pressAt.X) > 3 || Math.Abs(p.Y - _pressAt.Y) > 3)) _moved = true;
        if (_dragged != null)
        {
            (_dragged.X, _dragged.Y) = ToWorld(p);
            Cursor = new Cursor(StandardCursorType.SizeAll);
        }
        else if (_panning)
        {
            _cx -= (p.X - _lastPointer.X) / _zoom;
            _cy -= (p.Y - _lastPointer.Y) / _zoom;
            (_toCx, _toCy) = (_cx, _cy);
            _flying = false;
            Cursor = new Cursor(StandardCursorType.DragMove);
            InvalidateVisual();
        }
        else
        {
            var hover = HitTest(p);
            if (!ReferenceEquals(hover, _hover))
            {
                _hover = hover;
                Cursor = hover != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
                InvalidateVisual();
            }
            else if (hover != null) InvalidateVisual(); // the card follows the pointer
        }
        _lastPointer = p;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragged != null)
        {
            _dragged.Pinned = false;
            if (_layout != null) _layout.AlphaTarget = 0;
            if (!_moved) Selected = _dragged;
            _dragged = null;
        }
        else if (_panning && !_moved) Selected = null;
        _panning = false;
        Cursor = _hover != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        e.Pointer.Capture(null);
        Run();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover == null) return;
        _hover = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var p = e.GetPosition(this);
        var (wx, wy) = ToWorld(p);
        var zoom = Math.Clamp(_zoom * Math.Pow(1.18, e.Delta.Y), MinZoom, MaxZoom);
        // The point under the pointer stays under it.
        _zoom = zoom;
        _cx = wx - (p.X - Bounds.Width / 2) / _zoom;
        _cy = wy - (p.Y - Bounds.Height / 2) / _zoom;
        (_toCx, _toCy, _toZoom) = (_cx, _cy, _zoom);
        _flying = false;
        InvalidateVisual();
        e.Handled = true;
    }

    // ── Drawing ─────────────────────────────────────────────────────────────

    private static readonly ImmutableSolidColorBrush Text1 = new(Color.Parse("#EDEDEF"));
    private static readonly ImmutableSolidColorBrush Text2 = new(Color.Parse("#A1A1AA"));
    private static readonly ImmutableSolidColorBrush Text3 = new(Color.Parse("#71717A"));
    private static readonly ImmutableSolidColorBrush CardFill = new(Color.Parse("#F21E1E23"));
    private static readonly ImmutablePen CardEdge = new(new ImmutableSolidColorBrush(Color.Parse("#26FFFFFF")), 1);
    private static readonly Color Loose = Color.Parse("#8C8C96");
    private static readonly ImmutableSolidColorBrush LabelPlate = new(Color.Parse("#B80D0D10"));
    private static readonly ImmutablePen EdgePen = new(new ImmutableSolidColorBrush(Color.FromArgb(70, 160, 160, 172)), 1);
    private static readonly ImmutablePen SimilarPen = new(new ImmutableSolidColorBrush(Color.FromArgb(46, 160, 160, 172)), 0.8);
    private static readonly IBrush Backdrop = new RadialGradientBrush
    {
        Center = new RelativePoint(0.5, 0.45, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(0.5, 0.45, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.75, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.75, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#FF15151A"), 0), new GradientStop(Color.Parse("#FF0B0B0E"), 1) },
    }.ToImmutable();

    private readonly Dictionary<Color, (IBrush Fill, IBrush Glow, IPen Edge)> _paint = [];
    private readonly Dictionary<(string, double, int), FormattedText> _text = [];

    private Color HueOf(GraphNode n)
    {
        if (n.Home < 0 || Graph == null) return Loose;
        var home = Graph.Nodes[n.Home];
        return Hues != null && Hues.TryGetValue(home.Key, out var hue) ? hue : Loose;
    }

    private (IBrush Fill, IBrush Glow, IPen Edge) Paint(Color c)
    {
        if (_paint.TryGetValue(c, out var p)) return p;
        p = (new ImmutableSolidColorBrush(c),
            new RadialGradientBrush
            {
                GradientStops = { new GradientStop(Color.FromArgb(90, c.R, c.G, c.B), 0), new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1) },
            }.ToImmutable(),
            new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(200, c.R, c.G, c.B)), 1.4));
        return _paint[c] = p;
    }

    private FormattedText Text(string text, double size, FontWeight weight, IBrush brush)
    {
        var key = (text, size, (int)weight * 31 + brush.GetHashCode());
        if (_text.TryGetValue(key, out var t)) return t;
        if (_text.Count > 6000) _text.Clear();
        t = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, weight), size, brush);
        return _text[key] = t;
    }

    /// <summary>
    /// A node's size on screen. It grows more slowly than the zoom, so zoomed in a big project doesn't
    /// swallow its pomodoros and zoomed out a small one doesn't vanish.
    /// </summary>
    private double PixelRadius(GraphNode n)
        => n.Kind == GraphNodeKind.Project
            ? Math.Max(3, Radius(n) * Math.Pow(_zoom, 0.6))
            : Math.Max(1.6, n.Radius * Math.Pow(_zoom, 0.75)) * (n.Home < 0 ? 0.8 : 1);

    private double Radius(GraphNode n)
    {
        if (n.Kind == GraphNodeKind.Project && _replayOrder != null)
            return 7 + Math.Sqrt(_shownMinutes.GetValueOrDefault(n.Index) / 60) * 3.1;
        return n.Radius;
    }

    /// <summary>What's lit: the selection (or hover) and its neighbours, or what the search finds. Null: everything.</summary>
    private HashSet<int>? Lit()
    {
        if (Graph is not { } graph) return null;
        if (Search is { Length: > 0 } query)
        {
            var lit = new HashSet<int>();
            foreach (var n in graph.Nodes)
                if (n.Visible && n.Label.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase))
                {
                    lit.Add(n.Index);
                    if (n.Kind == GraphNodeKind.Project) foreach (var i in _neighbours[n.Index]) lit.Add(i);
                    else foreach (var p in n.Projects) lit.Add(p);
                }
            return lit;
        }
        var focus = Selected ?? _hover;
        if (focus == null || focus.Index >= _neighbours.Length) return null;
        var set = new HashSet<int> { focus.Index };
        foreach (var i in _neighbours[focus.Index]) set.Add(i);
        return set;
    }

    public override void Render(DrawingContext ctx)
    {
        var bounds = new Rect(Bounds.Size);
        ctx.DrawRectangle(Backdrop, null, bounds);
        if (Graph is not { } graph) return;
        var nodes = graph.Nodes;
        var lit = Lit();
        bool IsLit(int i) => lit == null || lit.Contains(i);

        // Edges: the quiet ones in two strokes, the lit ones in their colour.
        var plain = new StreamGeometry();
        var similar = new StreamGeometry();
        using (var p = plain.Open())
        using (var s = similar.Open())
        {
            foreach (var e in graph.Edges)
            {
                var (a, b) = (nodes[e.A], nodes[e.B]);
                if (!a.Visible || !b.Visible) continue;
                if (lit != null && lit.Contains(e.A) && lit.Contains(e.B)) continue; // drawn lit below
                var g = e.Similar ? s : p;
                g.BeginFigure(ToScreen(a.X, a.Y), false);
                g.LineTo(ToScreen(b.X, b.Y));
                g.EndFigure(false);
            }
        }
        using (ctx.PushOpacity(lit == null ? 1 : 0.35))
        {
            ctx.DrawGeometry(null, SimilarPen, similar);
            ctx.DrawGeometry(null, EdgePen, plain);
        }
        if (lit != null)
            foreach (var e in graph.Edges)
            {
                if (!lit.Contains(e.A) || !lit.Contains(e.B)) continue;
                var (a, b) = (nodes[e.A], nodes[e.B]);
                if (!a.Visible || !b.Visible) continue;
                var hue = HueOf(a.Kind == GraphNodeKind.Project ? a : b);
                ctx.DrawLine(Paint(hue).Edge, ToScreen(a.X, a.Y), ToScreen(b.X, b.Y));
            }

        // Pomodoros, then projects on top with their glow.
        foreach (var n in nodes)
        {
            if (!n.Visible || n.Kind != GraphNodeKind.Pomodoro) continue;
            var c = ToScreen(n.X, n.Y);
            var r = PixelRadius(n);
            if (c.X < -r || c.Y < -r || c.X > bounds.Width + r || c.Y > bounds.Height + r) continue;
            // Pomodoros with no project are the background: smaller (PixelRadius) and quieter.
            var loose = n.Home < 0;
            using (ctx.PushOpacity(IsLit(n.Index) ? (loose && lit == null ? 0.5 : 0.92) : 0.16))
                ctx.DrawEllipse(Paint(HueOf(n)).Fill, null, c, r, r);
        }
        foreach (var n in nodes)
        {
            if (!n.Visible || n.Kind != GraphNodeKind.Project) continue;
            var c = ToScreen(n.X, n.Y);
            var r = PixelRadius(n);
            var paint = Paint(HueOf(n));
            using (ctx.PushOpacity(IsLit(n.Index) ? 1 : 0.25))
            {
                ctx.DrawEllipse(paint.Glow, null, c, r * 2.6, r * 2.6);
                ctx.DrawEllipse(paint.Fill, null, c, r, r);
                if (ReferenceEquals(n, Selected)) ctx.DrawEllipse(null, new ImmutablePen(Text1, 1.5), c, r + 3.5, r + 3.5);
            }
        }
        if (Selected is { Kind: GraphNodeKind.Pomodoro } chosen && chosen.Visible)
        {
            var c = ToScreen(chosen.X, chosen.Y);
            var r = PixelRadius(chosen) + 3;
            ctx.DrawEllipse(null, new ImmutablePen(Text1, 1.4), c, r, r);
        }

        DrawLabels(ctx, graph, lit, bounds);
        // No card for what's selected: its panel already says it.
        if (_hover != null && _dragged == null && !ReferenceEquals(_hover, Selected)) DrawCard(ctx, _hover, bounds);
    }

    /// <summary>
    /// Projects always say their name and hours (the smaller ones give way when they'd overlap); zoomed in,
    /// or lit, pomodoros say their titles. Larger first, and nothing is written over something already written.
    /// </summary>
    private void DrawLabels(DrawingContext ctx, WorkGraph graph, HashSet<int>? lit, Rect bounds)
    {
        var placed = new List<Rect>();
        bool Free(Rect r)
        {
            foreach (var p in placed) if (p.Intersects(r)) return false;
            return true;
        }

        foreach (var n in graph.Nodes.Where(n => n.Visible && n.Kind == GraphNodeKind.Project).OrderByDescending(n => n.Minutes))
        {
            if (lit != null && !lit.Contains(n.Index)) continue;
            var c = ToScreen(n.X, n.Y);
            var r = PixelRadius(n);
            var minutes = _replayOrder != null ? _shownMinutes.GetValueOrDefault(n.Index) : n.Minutes;
            var name = Text(n.Label, 12.5, FontWeight.SemiBold, Text1);
            var hours = Text(Hours(minutes), 11, FontWeight.Normal, Text3);
            var width = name.Width + 6 + hours.Width;
            var at = new Point(c.X - width / 2, c.Y + r + 6);
            var rect = new Rect(at, new Size(width, name.Height)).Inflate(new Thickness(3, 1));
            if (!bounds.Intersects(rect) || !Free(rect)) continue;
            placed.Add(rect);
            // A soft plate behind the name, so the lines and dots under it don't make it hard to read.
            ctx.DrawRectangle(LabelPlate, null, rect.Inflate(new Thickness(4, 2)), 7, 7);
            ctx.DrawText(name, at);
            ctx.DrawText(hours, new Point(at.X + name.Width + 6, at.Y + (name.Height - hours.Height) / 2 + 0.5));
        }

        var showAll = _zoom >= PomodoroLabelsFrom;
        foreach (var n in graph.Nodes.Where(n => n.Visible && n.Kind == GraphNodeKind.Pomodoro).OrderByDescending(n => n.Minutes))
        {
            var isLit = lit != null && lit.Contains(n.Index);
            // Search hits say what they are at any zoom; otherwise titles wait until there's room.
            if (!showAll && !(isLit && (_zoom >= 0.8 || Search is { Length: > 0 }))) continue;
            if (lit != null && !isLit) continue;
            var c = ToScreen(n.X, n.Y);
            if (c.X < -200 || c.X > bounds.Width + 200 || c.Y < -20 || c.Y > bounds.Height + 20) continue;
            var label = Text(Shorten(n.Label, 44), 11, FontWeight.Normal, isLit ? Text1 : Text2);
            var r = PixelRadius(n);
            var at = new Point(c.X + r + 5, c.Y - label.Height / 2);
            var rect = new Rect(at, new Size(label.Width, label.Height)).Inflate(new Thickness(2, 0));
            if (!Free(rect)) continue;
            placed.Add(rect);
            ctx.DrawText(label, at);
        }
    }

    /// <summary>The hover card: what it is, when, how long.</summary>
    private void DrawCard(DrawingContext ctx, GraphNode n, Rect bounds)
    {
        var title = Text(Shorten(n.Label, 60), 12.5, FontWeight.Medium, Text1);
        var meta = Text(Describe(n), 11, FontWeight.Normal, Text3);
        var detail = n.Kind == GraphNodeKind.Pomodoro && n.Detail.Length > 0 ? Text(Shorten(n.Detail, 70), 11, FontWeight.Normal, Text2) : null;
        var width = Math.Max(title.Width, Math.Max(meta.Width, detail?.Width ?? 0)) + 24;
        var height = 12 + title.Height + 3 + meta.Height + (detail != null ? 4 + detail.Height : 0) + 12;
        var at = new Point(_lastPointer.X + 16, _lastPointer.Y + 14);
        if (at.X + width > bounds.Width - 8) at = at.WithX(_lastPointer.X - width - 12);
        if (at.Y + height > bounds.Height - 8) at = at.WithY(_lastPointer.Y - height - 10);
        var card = new Rect(at, new Size(width, height));
        ctx.DrawRectangle(CardFill, CardEdge, card, 10, 10, new BoxShadows(new BoxShadow { OffsetY = 8, Blur = 24, Color = Color.FromArgb(120, 0, 0, 0) }));
        var y = at.Y + 12;
        ctx.DrawEllipse(Paint(HueOf(n)).Fill, null, new Point(at.X + 14, y + title.Height / 2), 3.5, 3.5);
        ctx.DrawText(title, new Point(at.X + 24, y));
        y += title.Height + 3;
        ctx.DrawText(meta, new Point(at.X + 24, y));
        if (detail != null) ctx.DrawText(detail, new Point(at.X + 24, y + meta.Height + 4));
    }

    public static string Hours(double minutes) => minutes >= 60 ? $"{minutes / 60:0.#} h" : $"{minutes:0} min";

    public static string Describe(GraphNode n)
    {
        if (n.Kind == GraphNodeKind.Project)
            return $"{Hours(n.Minutes)} · {n.Count} pomodoro{(n.Count == 1 ? "" : "s")} · since {n.FirstUtc.ToLocalTime():d MMM}";
        var start = n.FirstUtc.ToLocalTime();
        return $"{start:ddd d MMM · HH:mm} · {n.Minutes:0} min";
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 1)].TrimEnd() + "…";
}
