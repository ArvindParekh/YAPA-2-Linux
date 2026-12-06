#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using YAPA.Shared.Graph;

namespace YAPA.Shared.Wrapped;

/// <summary>A pomodoro as Wrapped counts it: when, how long, and what the journal said it was (if it did).</summary>
public sealed record WrappedPomodoro(DateTime StartUtc, int Minutes, IReadOnlyList<string> Projects, string? Title);

/// <summary>A stretch of time to look back on: a month or a year.</summary>
public sealed record WrappedPeriod(DateOnly Start, DateOnly EndExclusive, string Name, bool IsYear)
{
    public static WrappedPeriod Month(int year, int month)
    {
        var start = new DateOnly(year, month, 1);
        return new(start, start.AddMonths(1), start.ToString("MMMM", CultureInfo.CurrentCulture), false);
    }

    public static WrappedPeriod Year(int year) => new(new DateOnly(year, 1, 1), new DateOnly(year + 1, 1, 1), year.ToString(CultureInfo.InvariantCulture), true);

    /// <summary>The same length of time just before (the month or year before).</summary>
    public WrappedPeriod Previous => IsYear ? Year(Start.Year - 1) : Month(Start.AddMonths(-1).Year, Start.AddMonths(-1).Month);

    public int Days => EndExclusive.DayNumber - Start.DayNumber;

    public bool Contains(DateOnly day) => day >= Start && day < EndExclusive;
}

public sealed record WrappedProject(string Name, string Key, double Minutes);

public sealed record WrappedDay(DateOnly Date, int Pomodoros, double Minutes, string? Headline);

/// <summary>
/// Everything Wrapped says about a period, worked out from the history (times and lengths) and the
/// journal (projects, titles, each day's headline). Days are local calendar days, the way Your day files
/// them (by the day a pomodoro ended on).
/// </summary>
public sealed class WrappedStats
{
    public required WrappedPeriod Period { get; init; }
    public double Minutes { get; init; }
    public int Pomodoros { get; init; }
    public int ActiveDays { get; init; }
    /// <summary>Days of the period so far: a month still running counts only the days it has had.</summary>
    public int DaysSoFar { get; init; }
    public IReadOnlyList<WrappedProject> Projects { get; init; } = [];
    /// <summary>Of the minutes, how many the journal put in a project (the share the projects add up to).</summary>
    public double MinutesInProjects { get; init; }
    /// <summary>Minutes started in each hour of the day, 0–23.</summary>
    public double[] ByHour { get; init; } = new double[24];
    /// <summary>Minutes on each day of the week, Monday first.</summary>
    public double[] ByWeekday { get; init; } = new double[7];
    public int PeakHour { get; init; }
    public DayOfWeek BestWeekday { get; init; }
    public WrappedDay? BestDay { get; init; }
    public int LongestStreak { get; init; }
    public DateOnly? StreakStart { get; init; }
    public TimeOnly? EarliestStart { get; init; }
    public TimeOnly? LatestFinish { get; init; }
    public IReadOnlyList<(string Word, int Count)> Words { get; init; } = [];
    /// <summary>The period before's minutes, for the comparison; null when there was nothing then.</summary>
    public double? PreviousMinutes { get; init; }

    public bool IsEmpty => Pomodoros == 0;

    public static WrappedStats Compute(WrappedPeriod period, IEnumerable<WrappedPomodoro> all, TimeZoneInfo zone,
        IReadOnlyDictionary<DateOnly, string>? headlines = null, DateOnly? today = null)
    {
        var list = all.Select(p => (P: p, End: TimeZoneInfo.ConvertTimeFromUtc(p.StartUtc.AddMinutes(p.Minutes), zone),
            Start: TimeZoneInfo.ConvertTimeFromUtc(p.StartUtc, zone))).ToList();
        var mine = list.Where(x => period.Contains(DateOnly.FromDateTime(x.End))).ToList();
        var previous = list.Where(x => period.Previous.Contains(DateOnly.FromDateTime(x.End))).Sum(x => (double)x.P.Minutes);
        var now = today ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        var daysSoFar = Math.Clamp(now.DayNumber - period.Start.DayNumber + 1, 0, period.Days);

        var byHour = new double[24];
        var byWeekday = new double[7];
        foreach (var (p, _, start) in mine)
        {
            byHour[start.Hour] += p.Minutes;
            byWeekday[((int)start.DayOfWeek + 6) % 7] += p.Minutes;
        }

        // Projects: names as the journal spelled them most, merged the way the graph merges them.
        var projects = new Dictionary<string, (Dictionary<string, int> Spellings, double Minutes)>(StringComparer.Ordinal);
        double inProjects = 0;
        foreach (var (p, _, _) in mine)
        {
            var keys = p.Projects.Select(n => (Name: n.Trim(), Key: WorkGraph.ProjectKey(n))).Where(n => n.Key.Length > 0).DistinctBy(n => n.Key).ToList();
            if (keys.Count == 0) continue;
            inProjects += p.Minutes;
            // A pomodoro on two projects gives each half: the shares then add up to the hours.
            foreach (var (name, key) in keys)
            {
                if (!projects.TryGetValue(key, out var entry)) entry = (new Dictionary<string, int>(StringComparer.Ordinal), 0);
                entry.Spellings[name] = entry.Spellings.GetValueOrDefault(name) + 1;
                projects[key] = (entry.Spellings, entry.Minutes + p.Minutes / (double)keys.Count);
            }
        }
        var ranked = projects.Select(kv => new WrappedProject(
                kv.Value.Spellings.OrderByDescending(s => s.Value).ThenBy(s => s.Key, StringComparer.Ordinal).First().Key, "p:" + kv.Key, kv.Value.Minutes))
            .OrderByDescending(p => p.Minutes).ToList();

        var days = mine.GroupBy(x => DateOnly.FromDateTime(x.End))
            .Select(g => new WrappedDay(g.Key, g.Count(), g.Sum(x => (double)x.P.Minutes), headlines?.GetValueOrDefault(g.Key)))
            .OrderBy(d => d.Date).ToList();
        var best = days.OrderByDescending(d => d.Minutes).ThenBy(d => d.Date).FirstOrDefault();

        // The longest run of days in a row with at least one pomodoro.
        int longest = 0, run = 0;
        DateOnly? streakStart = null, runStart = null, previousDay = null;
        foreach (var d in days)
        {
            if (previousDay is { } last && d.Date.DayNumber == last.DayNumber + 1) run++;
            else { run = 1; runStart = d.Date; }
            if (run > longest) { longest = run; streakStart = runStart; }
            previousDay = d.Date;
        }

        // Earliest start and latest finish count the evening as running past midnight until 4 am.
        static double Clock(DateTime t) => t.Hour < 4 ? t.TimeOfDay.TotalHours + 24 : t.TimeOfDay.TotalHours;
        var earliest = mine.Count == 0 ? (TimeOnly?)null : TimeOnly.FromDateTime(mine.MinBy(x => Clock(x.Start)).Start);
        var latest = mine.Count == 0 ? (TimeOnly?)null : TimeOnly.FromDateTime(mine.MaxBy(x => Clock(x.End)).End);

        // The words of the titles: counted by stem, shown the way they were written most often.
        var forms = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        foreach (var (p, _, _) in mine)
        {
            if (string.IsNullOrWhiteSpace(p.Title)) continue;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(p.Title, @"[\p{L}][\p{L}\p{N}+#.-]*[\p{L}\p{N}+#]|[\p{L}]{3,}"))
            {
                var surface = m.Value;
                var lower = surface.ToLowerInvariant();
                if (lower.Length < 3 || WorkGraph.IsFiller(lower)) continue;
                var stem = WorkGraph.Stem(lower);
                if (!forms.TryGetValue(stem, out var f)) forms[stem] = f = new Dictionary<string, int>(StringComparer.Ordinal);
                f[surface] = f.GetValueOrDefault(surface) + 1;
            }
        }
        var words = forms.Select(f => (Word: f.Value.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).First().Key, Count: f.Value.Values.Sum()))
            .Where(w => w.Count >= 2).OrderByDescending(w => w.Count).ThenBy(w => w.Word, StringComparer.Ordinal).Take(18).ToList();

        return new WrappedStats
        {
            Period = period,
            Minutes = mine.Sum(x => (double)x.P.Minutes),
            Pomodoros = mine.Count,
            ActiveDays = days.Count,
            DaysSoFar = daysSoFar,
            Projects = ranked,
            MinutesInProjects = inProjects,
            ByHour = byHour,
            ByWeekday = byWeekday,
            PeakHour = Array.IndexOf(byHour, byHour.Max()),
            BestWeekday = (DayOfWeek)((Array.IndexOf(byWeekday, byWeekday.Max()) + 1) % 7),
            BestDay = best,
            LongestStreak = longest,
            StreakStart = streakStart,
            EarliestStart = earliest,
            LatestFinish = latest,
            Words = words,
            PreviousMinutes = previous > 0 ? previous : null,
        };
    }
}
