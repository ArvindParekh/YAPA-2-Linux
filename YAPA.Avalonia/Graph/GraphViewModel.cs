using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YAPA.Avalonia.Journal;
using YAPA.Shared.Graph;

namespace YAPA.Avalonia.Graph;

public enum GraphRange { Week, Month, All }

/// <summary>A project chip in the side panel: its colour, name and a number.</summary>
public sealed record GraphChip(GraphNode Node, IBrush Hue, string Name, string Aside);

/// <summary>A pomodoro row in the side panel.</summary>
public sealed record GraphRow(GraphNode Node, IBrush Hue, string Title, string When);

/// <summary>A week's bar in a project's little chart.</summary>
public sealed record GraphBar(double Height, string Tip, bool Current);

/// <summary>
/// The graph page: reads every written-up pomodoro from the journal (off the UI thread), keeps one colour
/// per project over the whole history, builds the graph for the range shown, and describes whatever is
/// selected in the side panel. It reloads when the journal writes or forgets something, if it's showing.
/// </summary>
public sealed partial class GraphViewModel : ObservableObject
{
    /// <summary>One hue per project, in the order projects first appeared; muted enough to sit on near-black.</summary>
    public static readonly Color[] Palette =
        new[] { "#FF7A4D", "#3DD6A3", "#F5B544", "#9B8AFB", "#4DB5F5", "#F2789F", "#9BD65A", "#3ECFCF", "#D08BF5", "#E3C085", "#7FA7FF", "#FF9E7A" }
            .Select(Color.Parse).ToArray();

    private readonly JournalService _journal;
    private IReadOnlyList<GraphPomodoro> _material = [];
    private bool _stale = true;
    private bool _loading;

    public GraphViewModel(JournalService journal)
    {
        _journal = journal;
        _journal.DayChanged += _ => Dispatcher.UIThread.Post(MarkStale);
        _journal.Forgotten += _ => Dispatcher.UIThread.Post(MarkStale);
    }

    /// <summary>Open a day in Your day (a pomodoro's).</summary>
    public event Action<DateOnly>? OpenDay;

    [ObservableProperty] private WorkGraph? _graph;
    [ObservableProperty] private IReadOnlyDictionary<string, Color>? _hues;
    [ObservableProperty] private string? _search;
    [ObservableProperty] private GraphNode? _selected;
    [ObservableProperty] private GraphRange _range = GraphRange.All;
    [ObservableProperty] private string _replayDate = "";
    [ObservableProperty] private bool _isReplaying;

    /// <summary>Whether the page is on screen: a journal change reloads at once when it is, on the next visit otherwise.</summary>
    public bool Showing { get; set; }

    public bool IsWeek => Range == GraphRange.Week;
    public bool IsMonth => Range == GraphRange.Month;
    public bool IsAll => Range == GraphRange.All;

    public bool IsEmpty => !_loading && (Graph == null || !Graph.Pomodoros.Any());
    public bool HasGraph => Graph != null && Graph.Pomodoros.Any();

    public string EmptyTitle => _material.Count == 0 ? "Your graph grows from Your day" : "Nothing written up in this range";
    public string EmptyText => _material.Count == 0
        ? "Each pomodoro Your day writes up becomes a node here, linked to its projects. Open Today once a pomodoro is done, and it starts to grow."
        : "Try a longer range.";

    // ── Totals ──────────────────────────────────────────────────────────────

    private (double Minutes, int Pomodoros, int Projects)? _replayed;

    public string TotalHours => Graph == null ? "" : GraphCanvas.Hours(_replayed?.Minutes ?? Graph.Pomodoros.Sum(n => n.Minutes));
    public string Counts
    {
        get
        {
            if (Graph == null) return "";
            var pomodoros = _replayed?.Pomodoros ?? Graph.Pomodoros.Count();
            var projects = _replayed?.Projects ?? Graph.Projects.Count();
            return $"{pomodoros} pomodoro{(pomodoros == 1 ? "" : "s")} · {projects} project{(projects == 1 ? "" : "s")}";
        }
    }

    /// <summary>The replay's date, and the totals counting up with it.</summary>
    public void ShowReplay(DateTime date, double minutes, int pomodoros, int projects)
    {
        ReplayDate = date.ToString("ddd d MMMM", CultureInfo.CurrentCulture);
        _replayed = (minutes, pomodoros, projects);
        OnPropertyChanged(nameof(TotalHours));
        OnPropertyChanged(nameof(Counts));
    }

    public void EndReplay()
    {
        _replayed = null;
        OnPropertyChanged(nameof(TotalHours));
        OnPropertyChanged(nameof(Counts));
    }
    public string Span
    {
        get
        {
            var nodes = Graph?.Pomodoros.ToList();
            if (nodes == null || nodes.Count == 0) return "";
            var (first, last) = (nodes.Min(n => n.FirstUtc).ToLocalTime(), nodes.Max(n => n.FirstUtc).ToLocalTime());
            return first.Date == last.Date ? first.ToString("d MMMM", CultureInfo.CurrentCulture)
                : $"{first.ToString("d MMM", CultureInfo.CurrentCulture)} – {last.ToString("d MMM", CultureInfo.CurrentCulture)}";
        }
    }

    // ── Loading ─────────────────────────────────────────────────────────────

    private void MarkStale()
    {
        _stale = true;
        if (Showing && !IsReplaying) _ = LoadAsync();
    }

    public async Task LoadAsync(bool force = false)
    {
        if (_loading || (!_stale && !force)) return;
        _loading = true;
        try
        {
            _material = await Task.Run(_journal.GraphMaterial);
            _stale = false;
            Hues = ColourProjects(_material);
            Rebuild();
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine($"[graph] couldn't load: {e.Message}");
        }
        finally
        {
            _loading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    /// <summary>Colours by first appearance over everything, so a project keeps its colour in any range and from day to day.</summary>
    public static IReadOnlyDictionary<string, Color> ColourProjects(IEnumerable<GraphPomodoro> material)
    {
        var hues = new Dictionary<string, Color>(StringComparer.Ordinal);
        foreach (var p in material.OrderBy(p => p.StartUtc))
            foreach (var project in p.Projects)
            {
                var key = "p:" + WorkGraph.ProjectKey(project);
                if (key.Length > 2 && !hues.ContainsKey(key)) hues[key] = Palette[hues.Count % Palette.Length];
            }
        return hues;
    }

    private void Rebuild()
    {
        var from = Range switch
        {
            GraphRange.Week => DateTime.UtcNow.AddDays(-7),
            GraphRange.Month => DateTime.UtcNow.AddDays(-30),
            _ => DateTime.MinValue,
        };
        var selectedKey = Selected?.Key;
        Graph = WorkGraph.Build(_material.Where(p => p.StartUtc >= from));
        Selected = selectedKey == null ? null : Graph.Nodes.FirstOrDefault(n => n.Key == selectedKey);
        OnPropertyChanged(nameof(TotalHours));
        OnPropertyChanged(nameof(Counts));
        OnPropertyChanged(nameof(Span));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasGraph));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyText));
    }

    partial void OnRangeChanged(GraphRange value)
    {
        OnPropertyChanged(nameof(IsWeek));
        OnPropertyChanged(nameof(IsMonth));
        OnPropertyChanged(nameof(IsAll));
        Rebuild();
    }

    [RelayCommand] private void ShowWeek() => Range = GraphRange.Week;
    [RelayCommand] private void ShowMonth() => Range = GraphRange.Month;
    [RelayCommand] private void ShowAll() => Range = GraphRange.All;

    // ── The side panel ──────────────────────────────────────────────────────

    public bool HasSelection => Selected != null;
    public bool SelectedIsProject => Selected?.Kind == GraphNodeKind.Project;
    public bool SelectedIsPomodoro => Selected?.Kind == GraphNodeKind.Pomodoro;
    public string SelectedTitle => Selected?.Label ?? "";
    public string SelectedMeta => Selected == null ? "" : GraphCanvas.Describe(Selected);
    public string SelectedDetail => Selected?.Detail ?? "";
    public bool HasSelectedDetail => SelectedDetail.Length > 0;

    public IBrush SelectedHue => Selected == null ? Brushes.Transparent : new SolidColorBrush(HueOf(Selected));

    /// <summary>A project's neighbours by shared pomodoros; a pomodoro's own projects.</summary>
    public IReadOnlyList<GraphChip> Related
    {
        get
        {
            if (Selected is not { } node || Graph is not { } graph) return [];
            if (node.Kind == GraphNodeKind.Pomodoro)
                return node.Projects.Select(i => graph.Nodes[i]).Select(p => new GraphChip(p, new SolidColorBrush(HueOf(p)), p.Label, GraphCanvas.Hours(p.Minutes))).ToList();
            var shared = new Dictionary<int, int>();
            foreach (var pomodoro in graph.Pomodoros.Where(p => p.Projects.Contains(node.Index)))
                foreach (var other in pomodoro.Projects.Where(i => i != node.Index))
                    shared[other] = shared.GetValueOrDefault(other) + 1;
            return shared.OrderByDescending(s => s.Value).Take(6)
                .Select(s => graph.Nodes[s.Key])
                .Select(p => new GraphChip(p, new SolidColorBrush(HueOf(p)), p.Label, $"{shared[p.Index]} together")).ToList();
        }
    }
    public bool HasRelated => Related.Count > 0;
    public string RelatedTitle => SelectedIsProject ? "Often with" : "Projects";

    /// <summary>A project's latest pomodoros.</summary>
    public IReadOnlyList<GraphRow> Recent
    {
        get
        {
            if (Selected is not { Kind: GraphNodeKind.Project } node || Graph is not { } graph) return [];
            return graph.Pomodoros.Where(p => p.Projects.Contains(node.Index)).OrderByDescending(p => p.FirstUtc).Take(8)
                .Select(p => new GraphRow(p, new SolidColorBrush(HueOf(p)), p.Label, p.FirstUtc.ToLocalTime().ToString("ddd d MMM", CultureInfo.CurrentCulture)))
                .ToList();
        }
    }

    /// <summary>A project's hours a week over the last twelve weeks, for its little chart.</summary>
    public IReadOnlyList<GraphBar> Weeks
    {
        get
        {
            if (Selected is not { Kind: GraphNodeKind.Project } node || Graph is not { } graph) return [];
            var today = DateTime.Today;
            var start = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddDays(-7 * 11); // twelve Mondays back
            var minutes = new double[12];
            foreach (var p in graph.Pomodoros.Where(p => p.Projects.Contains(node.Index)))
            {
                var week = (int)Math.Floor((p.FirstUtc.ToLocalTime().Date - start).TotalDays / 7);
                if (week is >= 0 and < 12) minutes[week] += p.Minutes;
            }
            var max = Math.Max(60, minutes.Max());
            return minutes.Select((m, i) => new GraphBar(Math.Max(2, 34 * m / max),
                $"Week of {start.AddDays(7 * i):d MMM}: {GraphCanvas.Hours(m)}", i == 11)).ToList();
        }
    }

    private Color HueOf(GraphNode n)
    {
        if (Graph == null || n.Home < 0) return Color.Parse("#8C8C96");
        return Hues != null && Hues.TryGetValue(Graph.Nodes[n.Home].Key, out var c) ? c : Color.Parse("#8C8C96");
    }

    partial void OnSelectedChanged(GraphNode? value)
    {
        foreach (var name in new[] { nameof(HasSelection), nameof(SelectedIsProject), nameof(SelectedIsPomodoro), nameof(SelectedTitle),
                     nameof(SelectedMeta), nameof(SelectedDetail), nameof(HasSelectedDetail), nameof(SelectedHue), nameof(Related),
                     nameof(HasRelated), nameof(RelatedTitle), nameof(Recent), nameof(Weeks) })
            OnPropertyChanged(name);
    }

    [RelayCommand] private void Select(GraphNode? node) => Selected = node;

    [RelayCommand] private void ClearSelection() => Selected = null;

    [RelayCommand]
    private void Open(GraphNode? node)
    {
        // Your day files a pomodoro under the day it ended on, as the history does.
        if (node is { Kind: GraphNodeKind.Pomodoro }) OpenDay?.Invoke(DateOnly.FromDateTime(node.LastUtc.ToLocalTime().Date));
    }
}
