using System;
using System.Linq;
using Avalonia.Threading;
using YAPA.Shared.Companion;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Companion;

/// <summary>
/// What the companion knows beyond the timer: all the focus ever recorded, which grows its sprout.
/// Summed once and kept up to date from the history's changes, so a frame never touches the database.
/// </summary>
public sealed class CompanionService
{
    private readonly IPomodoroRepository _history;
    private double _minutes;

    public CompanionService(IPomodoroRepository history, CompanionSettings settings)
    {
        _history = history;
        Settings = settings;
        Recount();
        _history.Changed += change => Dispatcher.UIThread.Post(() => Apply(change));
    }

    public CompanionSettings Settings { get; }

    /// <summary>Hours of focus in the whole history.</summary>
    public double LifetimeHours => _minutes / 60;

    public int Stage => CompanionGrowth.Stage(LifetimeHours);

    /// <summary>"a bud · 223 h of focus · in flower at 400 h", for settings and the assistant.</summary>
    public string GrowthSummary
    {
        get
        {
            var hours = LifetimeHours;
            var next = CompanionGrowth.NextAt(hours);
            var name = CompanionGrowth.Names[CompanionGrowth.Stage(hours)];
            var focus = $"{hours:0} h of focus";
            return next is { } at
                ? $"Its sprout is {name}: {focus}. It grows again at {at:0} h."
                : $"Its sprout is {name}: {focus}.";
        }
    }

    public event Action? Changed;

    private void Recount()
    {
        try
        {
            _minutes = _history.All().Sum(p => (double)Math.Max(0, p.Count) * Math.Max(0, p.DurationMin));
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine($"[companion] couldn't read the history: {e.Message}");
        }
    }

    private void Apply(HistoryChange change)
    {
        static double Minutes(PomodoroEntity? p) => p == null ? 0 : (double)Math.Max(0, p.Count) * Math.Max(0, p.DurationMin);
        _minutes = Math.Max(0, _minutes - Minutes(change.Before) + Minutes(change.After));
        Changed?.Invoke();
    }
}
