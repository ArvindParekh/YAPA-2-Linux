#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace YAPA.Shared.Graph;

/// <summary>
/// Lays the graph out the way d3-force does: links pull connected nodes to a resting length, every node
/// pushes every other away (Barnes–Hut, so thousands of nodes stay cheap), and a weak pull toward the
/// middle keeps loose pieces in view. It cools as it settles (alpha falls to nothing) and then stops,
/// so a still graph costs nothing; a drag or new nodes warm it up again.
/// </summary>
public sealed class ForceLayout
{
    public const double AlphaMin = 0.001;
    private static readonly double AlphaDecay = 1 - Math.Pow(AlphaMin, 1.0 / 300);
    private const double VelocityDecay = 0.42;
    private const double Theta2 = 0.81;
    private const double Gravity = 0.028;

    private readonly WorkGraph _graph;
    private readonly double[] _strength;
    private readonly double[] _linkStrength;
    private readonly double[] _linkDistance;
    private readonly double[] _bias;
    private readonly Random _random = new(7);

    public ForceLayout(WorkGraph graph)
    {
        _graph = graph;
        _strength = graph.Nodes.Select(n => n.Kind == GraphNodeKind.Project ? -140 - 9 * Math.Sqrt(n.Minutes / 60) : -16.0).ToArray();
        _linkStrength = new double[graph.Edges.Count];
        _linkDistance = new double[graph.Edges.Count];
        _bias = new double[graph.Edges.Count];
        for (var i = 0; i < graph.Edges.Count; i++)
        {
            var e = graph.Edges[i];
            var (a, b) = (graph.Nodes[e.A], graph.Nodes[e.B]);
            _linkStrength[i] = (e.Similar ? 0.5 : 1) / Math.Max(1, Math.Min(a.Degree, b.Degree));
            _linkDistance[i] = e.Similar ? 20 : 26 + (b.Kind == GraphNodeKind.Project ? b.Radius : 0) + (a.Kind == GraphNodeKind.Project ? a.Radius : 0);
            _bias[i] = a.Degree / (double)Math.Max(1, a.Degree + b.Degree);
        }
    }

    public double Alpha { get; private set; } = 1;

    /// <summary>Held above zero while something is being dragged, so the rest follows smoothly.</summary>
    public double AlphaTarget { get; set; }

    public bool Settled => Alpha < AlphaMin && AlphaTarget <= 0;

    /// <summary>Warms the layout so it moves again (a drag, new nodes, a different range).</summary>
    public void Reheat(double alpha = 0.3) => Alpha = Math.Max(Alpha, alpha);

    /// <summary>
    /// Starting places: projects on a sunflower spiral, the largest in the middle; each pomodoro close to
    /// its project; loose ones around the edge. Anything given in <paramref name="known"/> keeps its place.
    /// </summary>
    public void Seed(IReadOnlyDictionary<string, (double X, double Y)>? known = null)
    {
        var projects = _graph.Projects.OrderByDescending(p => p.Minutes).ToList();
        for (var i = 0; i < projects.Count; i++)
        {
            var p = projects[i];
            if (known != null && known.TryGetValue(p.Key, out var at)) { (p.X, p.Y) = at; continue; }
            var r = 70 * Math.Sqrt(i + 0.5);
            var a = i * Math.PI * (3 - Math.Sqrt(5));
            (p.X, p.Y) = (r * Math.Cos(a), r * Math.Sin(a));
        }
        foreach (var n in _graph.Pomodoros)
        {
            if (known != null && known.TryGetValue(n.Key, out var at)) { (n.X, n.Y) = at; continue; }
            var angle = _random.NextDouble() * Math.Tau;
            if (n.Home >= 0)
            {
                var home = _graph.Nodes[n.Home];
                var r = home.Radius + 12 + _random.NextDouble() * 30;
                (n.X, n.Y) = (home.X + r * Math.Cos(angle), home.Y + r * Math.Sin(angle));
            }
            else
            {
                var r = 260 + _random.NextDouble() * 160;
                (n.X, n.Y) = (r * Math.Cos(angle), r * Math.Sin(angle));
            }
        }
    }

    /// <summary>Puts a node that just appeared next to its project, so the replay grows outward.</summary>
    public void PlaceNear(GraphNode node)
    {
        var angle = _random.NextDouble() * Math.Tau;
        if (node.Home >= 0 && node.Home != node.Index && _graph.Nodes[node.Home] is { Visible: true } home)
        {
            var r = home.Radius + 8 + _random.NextDouble() * 10;
            (node.X, node.Y) = (home.X + r * Math.Cos(angle), home.Y + r * Math.Sin(angle));
        }
        else
        {
            var r = 30 + _random.NextDouble() * 60;
            (node.X, node.Y) = (r * Math.Cos(angle), r * Math.Sin(angle));
        }
        node.Vx = node.Vy = 0;
    }

    /// <summary>One step of the simulation.</summary>
    public void Tick()
    {
        Alpha += (AlphaTarget - Alpha) * AlphaDecay;
        var nodes = _graph.Nodes;
        Links(nodes);
        Charge(nodes);
        foreach (var n in nodes)
        {
            if (!n.Visible) continue;
            if (n.Pinned)
            {
                n.Vx = n.Vy = 0;
                continue;
            }
            n.Vx += -n.X * Gravity * Alpha;
            n.Vy += -n.Y * Gravity * Alpha;
            n.Vx *= 1 - VelocityDecay;
            n.Vy *= 1 - VelocityDecay;
            n.X += n.Vx;
            n.Y += n.Vy;
        }
    }

    /// <summary>Runs <paramref name="ticks"/> steps at once (the first moments, before anything is shown).</summary>
    public void Warm(int ticks)
    {
        for (var i = 0; i < ticks && !Settled; i++) Tick();
    }

    private void Links(IReadOnlyList<GraphNode> nodes)
    {
        for (var i = 0; i < _graph.Edges.Count; i++)
        {
            var e = _graph.Edges[i];
            var (s, t) = (nodes[e.A], nodes[e.B]);
            if (!s.Visible || !t.Visible) continue;
            var dx = t.X + t.Vx - s.X - s.Vx;
            var dy = t.Y + t.Vy - s.Y - s.Vy;
            if (dx == 0) dx = Jiggle();
            if (dy == 0) dy = Jiggle();
            var l = Math.Sqrt(dx * dx + dy * dy);
            l = (l - _linkDistance[i]) / l * Alpha * _linkStrength[i];
            dx *= l;
            dy *= l;
            var b = _bias[i];
            t.Vx -= dx * b;
            t.Vy -= dy * b;
            s.Vx += dx * (1 - b);
            s.Vy += dy * (1 - b);
        }
    }

    private double Jiggle() => (_random.NextDouble() - 0.5) * 1e-6;

    // ── Many-body, Barnes–Hut ───────────────────────────────────────────────

    /// <summary>A square of the quadtree: either one node, or four children with their total charge and its centre.</summary>
    private sealed class Quad
    {
        public double X0, Y0, Size;
        public double Charge, Cx, Cy;
        public int Node = -1;
        public Quad?[]? Kids;
    }

    private void Charge(IReadOnlyList<GraphNode> nodes)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        var any = false;
        foreach (var n in nodes)
        {
            if (!n.Visible) continue;
            any = true;
            x0 = Math.Min(x0, n.X); y0 = Math.Min(y0, n.Y);
            x1 = Math.Max(x1, n.X); y1 = Math.Max(y1, n.Y);
        }
        if (!any) return;
        var root = new Quad { X0 = x0 - 1, Y0 = y0 - 1, Size = Math.Max(x1 - x0, y1 - y0) + 2 };
        foreach (var n in nodes)
            if (n.Visible) Insert(root, n.Index, nodes, 0);
        Accumulate(root, nodes);
        foreach (var n in nodes)
            if (n.Visible && !n.Pinned) Apply(root, n, nodes);
    }

    private void Insert(Quad q, int index, IReadOnlyList<GraphNode> nodes, int depth)
    {
        if (q.Kids == null)
        {
            if (q.Node < 0) { q.Node = index; return; }
            // Two nodes on the same spot (or nearly): keep both in this leaf rather than split forever.
            if (depth > 24)
            {
                nodes[index].X += Jiggle() * 1e6;
                return;
            }
            var existing = q.Node;
            q.Node = -1;
            q.Kids = new Quad?[4];
            Insert(q, existing, nodes, depth);
        }
        var n = nodes[index];
        var half = q.Size / 2;
        var right = n.X >= q.X0 + half ? 1 : 0;
        var below = n.Y >= q.Y0 + half ? 1 : 0;
        var k = right + 2 * below;
        q.Kids![k] ??= new Quad { X0 = q.X0 + right * half, Y0 = q.Y0 + below * half, Size = half };
        Insert(q.Kids[k]!, index, nodes, depth + 1);
    }

    private void Accumulate(Quad q, IReadOnlyList<GraphNode> nodes)
    {
        if (q.Kids == null)
        {
            if (q.Node < 0) return;
            var n = nodes[q.Node];
            q.Charge = _strength[q.Node];
            (q.Cx, q.Cy) = (n.X, n.Y);
            return;
        }
        double charge = 0, weight = 0, cx = 0, cy = 0;
        foreach (var kid in q.Kids)
        {
            if (kid == null) continue;
            Accumulate(kid, nodes);
            var w = Math.Abs(kid.Charge);
            charge += kid.Charge;
            weight += w;
            cx += kid.Cx * w;
            cy += kid.Cy * w;
        }
        q.Charge = charge;
        (q.Cx, q.Cy) = weight > 0 ? (cx / weight, cy / weight) : (q.X0 + q.Size / 2, q.Y0 + q.Size / 2);
    }

    private void Apply(Quad q, GraphNode n, IReadOnlyList<GraphNode> nodes)
    {
        if (q.Kids == null && (q.Node < 0 || q.Node == n.Index)) return;
        var dx = q.Cx - n.X;
        var dy = q.Cy - n.Y;
        var l = dx * dx + dy * dy;
        // Far enough away (or a single node): the square acts as one charge at its centre.
        if (q.Kids == null || q.Size * q.Size / Math.Max(l, 1e-9) < Theta2)
        {
            if (dx == 0) { dx = Jiggle(); l += dx * dx; }
            if (dy == 0) { dy = Jiggle(); l += dy * dy; }
            if (l < 1) l = Math.Sqrt(l);
            var w = q.Charge * Alpha / l;
            n.Vx += dx * w;
            n.Vy += dy * w;
            return;
        }
        foreach (var kid in q.Kids)
            if (kid != null) Apply(kid, n, nodes);
    }
}
