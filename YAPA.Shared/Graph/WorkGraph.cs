#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace YAPA.Shared.Graph;

/// <summary>A written-up pomodoro, as the graph sees it.</summary>
public sealed record GraphPomodoro(int Id, DateTime StartUtc, int Minutes, string Title, string Detail, IReadOnlyList<string> Projects);

public enum GraphNodeKind { Project, Pomodoro }

/// <summary>A node of the graph, with its place in the layout (which the layout moves).</summary>
public sealed class GraphNode
{
    public required int Index { get; init; }
    public required GraphNodeKind Kind { get; init; }
    /// <summary>Stable across rebuilds: "p:yapa 2" for a project, "#123" for a pomodoro. Positions are kept by it.</summary>
    public required string Key { get; init; }
    public required string Label { get; set; }
    public double Minutes { get; set; }
    public DateTime FirstUtc { get; set; }
    public DateTime LastUtc { get; set; }
    /// <summary>For a pomodoro, its first project's node (its colour); for a project, itself; -1 for none.</summary>
    public int Home { get; set; } = -1;
    public int? PomodoroId { get; init; }
    public string Detail { get; init; } = "";
    public IReadOnlyList<int> Projects { get; set; } = [];
    public int Count { get; set; }
    public int Degree { get; set; }

    public double X, Y, Vx, Vy;
    /// <summary>Held in place (being dragged).</summary>
    public bool Pinned;
    /// <summary>In the layout and drawn: the growth replay reveals nodes one by one.</summary>
    public bool Visible = true;

    /// <summary>Hours as a size: projects by the square root of their hours, pomodoros small and nearly even.</summary>
    public double Radius => Kind == GraphNodeKind.Project
        ? 7 + Math.Sqrt(Math.Max(0, Minutes) / 60) * 3.1
        : 2.6 + Math.Sqrt(Math.Max(0, Minutes) / 50) * 1.4;
}

/// <param name="Similar">A link between two pomodoros whose titles share words: threads of work.</param>
public sealed record GraphEdge(int A, int B, bool Similar);

/// <summary>
/// What you worked on, as a graph: a node for each project (sized by its hours) and for each written-up
/// pomodoro, linked to its projects. Pomodoros that touch two projects bridge them, and pomodoros whose
/// titles share words are linked too, so threads of work hold together inside a project and loose
/// pomodoros (no project) still find their kind. Built fresh from the journal; positions are kept by key.
/// </summary>
public sealed class WorkGraph
{
    /// <summary>A pomodoro links to at most this many of its most similar others.</summary>
    public const int SimilarPerNode = 2;
    private const double SimilarAtLeast = 0.34;

    public IReadOnlyList<GraphNode> Nodes { get; }
    public IReadOnlyList<GraphEdge> Edges { get; }

    private WorkGraph(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges)
    {
        Nodes = nodes;
        Edges = edges;
    }

    public IEnumerable<GraphNode> Projects => Nodes.Where(n => n.Kind == GraphNodeKind.Project);
    public IEnumerable<GraphNode> Pomodoros => Nodes.Where(n => n.Kind == GraphNodeKind.Pomodoro);

    /// <summary>Indices of a node's neighbours.</summary>
    public IEnumerable<int> Neighbours(int index)
    {
        foreach (var e in Edges)
        {
            if (e.A == index) yield return e.B;
            else if (e.B == index) yield return e.A;
        }
    }

    public static WorkGraph Build(IEnumerable<GraphPomodoro> pomodoros)
    {
        var nodes = new List<GraphNode>();
        var edges = new List<GraphEdge>();
        var tally = new Dictionary<string, Tally>(StringComparer.Ordinal); // by project key, in order of first use
        var order = new List<string>();
        var homes = new Dictionary<int, List<string>>();

        foreach (var p in pomodoros.Where(p => p.Minutes > 0 && !string.IsNullOrWhiteSpace(p.Title)).OrderBy(p => p.StartUtc))
        {
            var node = new GraphNode
            {
                Index = nodes.Count, Kind = GraphNodeKind.Pomodoro, Key = "#" + p.Id, Label = p.Title.Trim(),
                Minutes = p.Minutes, FirstUtc = p.StartUtc, LastUtc = p.StartUtc.AddMinutes(p.Minutes), PomodoroId = p.Id,
                Detail = p.Detail?.Trim() ?? "", Count = 1,
            };
            nodes.Add(node);
            var mine = new List<string>();
            foreach (var raw in p.Projects)
            {
                var key = ProjectKey(raw);
                if (key.Length == 0 || mine.Contains(key) || mine.Count == 3) continue;
                mine.Add(key);
                if (!tally.TryGetValue(key, out var t))
                {
                    tally[key] = t = new Tally(node.FirstUtc);
                    order.Add(key);
                }
                t.Add(raw.Trim(), node);
            }
            homes[node.Index] = mine;
        }

        // Projects go after the pomodoros, in order of first use.
        var projectIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in order)
        {
            var t = tally[key];
            var node = new GraphNode
            {
                Index = nodes.Count, Kind = GraphNodeKind.Project, Key = "p:" + key, Label = t.Name,
                Minutes = t.Minutes, Count = t.Count, FirstUtc = t.First, LastUtc = t.Last,
            };
            node.Home = node.Index;
            projectIndex[key] = node.Index;
            nodes.Add(node);
        }
        foreach (var (index, keys) in homes)
        {
            var node = nodes[index];
            node.Projects = keys.Select(k => projectIndex[k]).ToList();
            node.Home = node.Projects.Count > 0 ? node.Projects[0] : -1;
            foreach (var project in node.Projects) edges.Add(new GraphEdge(index, project, false));
        }

        AddSimilarity(nodes, edges);
        foreach (var e in edges)
        {
            nodes[e.A].Degree++;
            nodes[e.B].Degree++;
        }
        return new WorkGraph(nodes, edges);
    }

    /// <summary>A project's running totals while the graph is built.</summary>
    private sealed class Tally(DateTime first)
    {
        private readonly Dictionary<string, int> _spellings = new(StringComparer.Ordinal);
        public double Minutes { get; private set; }
        public int Count { get; private set; }
        public DateTime First { get; } = first;
        public DateTime Last { get; private set; } = first;

        /// <summary>The spelling used most names it ("YAPA 2", not "yapa 2").</summary>
        public string Name => _spellings.OrderByDescending(s => s.Value).ThenBy(s => s.Key, StringComparer.Ordinal).First().Key;

        public void Add(string spelling, GraphNode pomodoro)
        {
            _spellings[spelling] = _spellings.GetValueOrDefault(spelling) + 1;
            Minutes += pomodoro.Minutes;
            Count++;
            if (pomodoro.LastUtc > Last) Last = pomodoro.LastUtc;
        }
    }

    /// <summary>"YAPA 2", "yapa2", "CS 6620 Cloud" and "CS6620-Cloud" are one project each: case, spaces and punctuation aside.</summary>
    public static string ProjectKey(string? name)
        => Regex.Replace((name ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}]+", "");

    // ── Threads: titles that share words ────────────────────────────────────

    /// <summary>Words that say nothing about what the work was ("the", "worked", "session").</summary>
    public static bool IsFiller(string lowerWord) => StopWords.Contains(lowerWord);

    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "the", "of", "to", "in", "on", "for", "with", "from", "at", "by", "into", "onto", "over",
        "up", "out", "off", "about", "after", "before", "more", "some", "new", "first", "next", "then", "also",
        "is", "was", "it", "its", "his", "her", "their", "my", "your", "this", "that", "these", "those",
        "work", "worked", "working", "started", "start", "finished", "finish", "continued", "kept", "did", "doing",
        "making", "made", "got", "get", "went", "time", "bit", "lot", "few", "small", "quick", "day", "session",
        "added", "fixed", "reviewed", "watched", "browsing", "browsed", "checked", "wrote", "planned", "looked", "read",
    };

    /// <summary>A title's words for comparing: lower case, no stop words, a crude stem so "fixes" meets "fixed".</summary>
    public static HashSet<string> Words(string title)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(title.ToLowerInvariant(), @"[\p{L}\p{N}]+"))
        {
            var w = m.Value;
            if (w.Length < 3 && !char.IsDigit(w[0]) || StopWords.Contains(w)) continue;
            words.Add(Stem(w));
        }
        return words;
    }

    /// <summary>A crude stem ("fixes", "fixed" → "fix"): good enough to tell titles about the same thing.</summary>
    public static string Stem(string w)
    {
        foreach (var suffix in new[] { "ing", "ed", "es", "s" })
            if (w.Length > suffix.Length + 3 && w.EndsWith(suffix, StringComparison.Ordinal)) return w[..^suffix.Length];
        return w;
    }

    private static void AddSimilarity(List<GraphNode> nodes, List<GraphEdge> edges)
    {
        var pomodoros = nodes.Where(n => n.Kind == GraphNodeKind.Pomodoro).ToList();
        var words = pomodoros.ToDictionary(n => n.Index, n => Words(n.Label));
        // Candidates share at least one word; words on a great many titles say little and are skipped.
        var postings = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var (index, set) in words)
            foreach (var w in set)
                (postings.TryGetValue(w, out var list) ? list : postings[w] = []).Add(index);
        var common = Math.Max(12, pomodoros.Count / 6);

        var linked = new HashSet<(int, int)>();
        foreach (var node in pomodoros)
        {
            var mine = words[node.Index];
            if (mine.Count == 0) continue;
            var scores = new Dictionary<int, int>();
            foreach (var w in mine)
            {
                if (!postings.TryGetValue(w, out var list) || list.Count > common) continue;
                foreach (var other in list)
                    if (other != node.Index) scores[other] = scores.GetValueOrDefault(other) + 1;
            }
            var best = scores
                .Select(s => (Other: s.Key, Score: s.Value / (double)(mine.Count + words[s.Key].Count - s.Value)))
                .Where(s => s.Score >= SimilarAtLeast)
                .OrderByDescending(s => s.Score).ThenBy(s => Math.Abs((nodes[s.Other].FirstUtc - node.FirstUtc).TotalHours))
                .Take(SimilarPerNode);
            foreach (var (other, _) in best)
            {
                var pair = node.Index < other ? (node.Index, other) : (other, node.Index);
                if (linked.Add(pair)) edges.Add(new GraphEdge(pair.Item1, pair.Item2, true));
            }
        }
    }
}
