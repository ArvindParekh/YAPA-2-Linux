using System;
using System.Linq;
using System.Text.RegularExpressions;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Journal;

/// <summary>
/// Names the pomodoro under way, or else the last one done, for <c>yapa2 --title</c>. Titles are keyed
/// by the history row, and a pomodoro has none until it completes, so a title given while one runs is
/// held and stored when it completes; one that is stopped or reset instead takes its title with it.
/// </summary>
public sealed partial class PomodoroNamer
{
    public const int MaxLength = 120;

    private readonly IPomodoroEngine _engine;
    private readonly IPomodoroRepository _history;
    private readonly JournalService _journal;

    public PomodoroNamer(IPomodoroEngine engine, IPomodoroRepository history, JournalService journal)
    {
        _engine = engine;
        _history = history;
        _journal = journal;
        _engine.Transitioned += OnTransition;
    }

    /// <summary>The title waiting for the running pomodoro to complete.</summary>
    public string? Pending { get; private set; }

    private bool InPomodoro => _engine.Phase == PomodoroPhase.Work
                               || (_engine.Phase == PomodoroPhase.Pause && _engine.PausedPhase == PomodoroPhase.Work);

    /// <param name="title">Blank gives the pomodoro back to the write-up.</param>
    /// <returns>What was done, in a line; Ok false when there was nothing to name or the title won't do.</returns>
    public (bool Ok, string Message) Name(string title)
    {
        // One line, as the Day view shows it: a pasted newline must not split the title.
        title = Whitespace().Replace(title, " ").Trim();
        if (title.Length > MaxLength) return (false, $"A title can be at most {MaxLength} characters.");

        if (InPomodoro)
        {
            Pending = title.Length > 0 ? title : null;
            return (true, Pending != null
                ? $"Titled the running pomodoro \"{title}\"; the title is stored when it completes"
                : "Cleared the running pomodoro's title");
        }

        var last = _history.All().MaxBy(p => (p.DateTime, p.Id));
        if (last == null) return (false, "There is no pomodoro to title yet.");
        var ended = Store(last, title);
        return (true, title.Length > 0
            ? $"Titled the pomodoro that ended at {ended:HH:mm} \"{title}\""
            : $"Cleared the title of the pomodoro that ended at {ended:HH:mm}");
    }

    private void OnTransition(PomodoroTransition t)
    {
        if (Pending is not { } title) return;
        switch (t.Kind)
        {
            case PomodoroTransitionKind.Paused or PomodoroTransitionKind.Resumed or PomodoroTransitionKind.Adjusted:
                return; // still the same pomodoro
            case PomodoroTransitionKind.WorkCompleted:
                // The engine raises OnPomodoroCompleted, which records the row, before this transition:
                // the newest row is this pomodoro's.
                var now = DateTime.UtcNow;
                if (_history.Between(now.AddMinutes(-10), now.AddMinutes(1)).MaxBy(p => p.Id) is { } record)
                    Store(record, title);
                break;
        }
        Pending = null;
    }

    /// <returns>When the pomodoro ended, in local time.</returns>
    private DateTime Store(PomodoroEntity record, string title)
    {
        var ended = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(record.DateTime, DateTimeKind.Utc), TimeZoneInfo.Local);
        _journal.SetTitle(DateOnly.FromDateTime(ended), record.Id, title.Length > 0 ? title : null);
        return ended;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
