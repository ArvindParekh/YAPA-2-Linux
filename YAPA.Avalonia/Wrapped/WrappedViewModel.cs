using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YAPA.Avalonia.Graph;
using YAPA.Avalonia.Journal;
using YAPA.Shared.Wrapped;

namespace YAPA.Avalonia.Wrapped;

public sealed record WrappedChoice(WrappedPeriod Period, string Label)
{
    public override string ToString() => Label;
}

public sealed record WrappedBar(double Height, IBrush Fill, string Label, string Tip);

public sealed record WrappedProjectRow(string Name, IBrush Hue, string Hours, double Width);

public sealed record WrappedWord(string Text, double Size, double Opacity);

public sealed record WrappedCalendarDay(string Number, bool Active, bool InMonth, bool Streak);

/// <summary>
/// Wrapped: a month or a year told in eight cards (the hours, where they went, the hour and the day of the
/// week you work best, your biggest day, your longest streak, your words, then a send-off). Worked out
/// locally from the history and the journal's write-ups: no requests, nothing sent.
/// </summary>
public sealed partial class WrappedViewModel : ObservableObject
{
    public const int CardCount = 8;

    private readonly JournalService _journal;
    private IReadOnlyList<WrappedPomodoro> _pomodoros = [];
    private IReadOnlyDictionary<DateOnly, string> _headlines = new Dictionary<DateOnly, string>();
    private IReadOnlyDictionary<string, Color> _hues = new Dictionary<string, Color>();

    public WrappedViewModel(JournalService journal) => _journal = journal;

    [ObservableProperty] private WrappedStats? _stats;
    [ObservableProperty] private int _card;
    [ObservableProperty] private WrappedChoice? _choice;
    [ObservableProperty] private IReadOnlyList<WrappedChoice> _choices = [];
    [ObservableProperty] private string _savedTo = "";
    [ObservableProperty] private bool _loading = true;

    public async Task LoadAsync()
    {
        Loading = true;
        var (pomodoros, headlines) = await Task.Run(_journal.WrappedMaterial);
        _pomodoros = pomodoros;
        _headlines = headlines;
        _hues = GraphViewModel.ColourProjects(pomodoros.Select(p => new YAPA.Shared.Graph.GraphPomodoro(0, p.StartUtc, p.Minutes, p.Title ?? "", "", p.Projects)));
        Choices = BuildChoices();
        Loading = false;
        Choice = DefaultChoice();
    }

    /// <summary>Months with pomodoros, newest first (this one "so far"), then each year.</summary>
    private IReadOnlyList<WrappedChoice> BuildChoices()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var months = _pomodoros.Select(p => p.StartUtc.AddMinutes(p.Minutes).ToLocalTime())
            .Select(t => (t.Year, t.Month)).Distinct().OrderByDescending(m => m.Year).ThenByDescending(m => m.Month).ToList();
        var choices = months.Select(m =>
        {
            var period = WrappedPeriod.Month(m.Year, m.Month);
            var label = period.Contains(today) ? $"{period.Name} so far"
                : m.Year == today.Year ? period.Name : $"{period.Name} {m.Year}";
            return new WrappedChoice(period, label);
        }).ToList();
        foreach (var year in months.Select(m => m.Year).Distinct())
            choices.Add(new WrappedChoice(WrappedPeriod.Year(year), year == today.Year ? $"{year} so far" : year.ToString(CultureInfo.InvariantCulture)));
        return choices;
    }

    /// <summary>Early in a month, the month just gone; later, this month so far.</summary>
    private WrappedChoice? DefaultChoice()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var last = today.AddMonths(-1);
        if (today.Day <= 7 && Choices.FirstOrDefault(c => !c.Period.IsYear && c.Period.Start == new DateOnly(last.Year, last.Month, 1)) is { } previous)
            return previous;
        return Choices.FirstOrDefault();
    }

    partial void OnChoiceChanged(WrappedChoice? value)
    {
        if (value == null) return;
        Stats = WrappedStats.Compute(value.Period, _pomodoros, TimeZoneInfo.Local, _headlines);
        SavedTo = "";
        Card = 0;
        OnPropertyChanged(string.Empty);
    }

    partial void OnCardChanged(int value)
    {
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(IsLast));
    }

    // ── Moving through the cards ────────────────────────────────────────────

    public bool IsLast => Card == CardCount - 1;

    /// <summary>One flag per card for the bars along the top: seen, current, ahead.</summary>
    public IReadOnlyList<double> Progress => Enumerable.Range(0, CardCount).Select(i => i < Card ? 1.0 : i == Card ? 0.5 : 0).ToList();

    [RelayCommand] public void Next() { if (Card < CardCount - 1) Card++; }
    [RelayCommand] public void Previous() { if (Card > 0) Card--; }

    // ── 1. The hours ────────────────────────────────────────────────────────

    private string Name => Choice?.Period.IsYear == true ? Choice.Period.Name : Choice?.Period.Name ?? "";

    public string HeroEyebrow => Choice == null ? "" : Choice.Period.IsYear ? $"Your {Choice.Period.Name}" : $"Your {Choice.Label}";
    public string HeroHours => Stats == null ? "" : (Stats.Minutes / 60).ToString(Stats.Minutes >= 6000 ? "0" : "0.#", CultureInfo.CurrentCulture);
    public string HeroUnit => Stats is { Minutes: < 90 } ? "hour of focus" : "hours of focus";
    public string HeroPomodoros => Stats == null ? "" : $"{Stats.Pomodoros}";
    public string HeroDays => Stats == null ? "" : $"{Stats.ActiveDays} of {Stats.DaysSoFar}";
    /// <summary>Against the period before; with nothing then, hours per day worked instead.</summary>
    public string HeroCompare
    {
        get
        {
            if (Stats == null) return "";
            if (Stats.PreviousMinutes is not { } before) return GraphCanvas.Hours(Stats.ActiveDays > 0 ? Stats.Minutes / Stats.ActiveDays : 0);
            var change = (Stats.Minutes - before) / before;
            return change >= 0 ? $"+{change:P0}" : $"{change:P0}";
        }
    }
    public string HeroCompareLabel => Stats?.PreviousMinutes == null || Choice == null ? "a day worked" : $"on {Choice.Period.Previous.Name}";

    // ── 2. Where it went ────────────────────────────────────────────────────

    private IReadOnlyList<WrappedProject> Top => Stats?.Projects ?? [];
    public bool HasProjects => Top.Count > 0;
    public string TopName => Top.FirstOrDefault()?.Name ?? "";
    public IBrush TopHue => Top.Count > 0 ? new SolidColorBrush(HueOf(Top[0].Key)) : Brushes.White;
    public string TopHours => Top.Count > 0 ? GraphCanvas.Hours(Top[0].Minutes) : "";
    public string TopShare => Top.Count > 0 && Stats!.Minutes > 0 ? $"{Top[0].Minutes / Stats.Minutes:P0} of all your focus" : "";
    public IReadOnlyList<WrappedProjectRow> RunnersUp => Top.Skip(1).Take(5)
        .Select(p => new WrappedProjectRow(p.Name, new SolidColorBrush(HueOf(p.Key)), GraphCanvas.Hours(p.Minutes), Math.Max(6, 300 * p.Minutes / Top[0].Minutes))).ToList();
    public string ProjectsNote => Stats == null ? "" : Stats.MinutesInProjects < Stats.Minutes * 0.6
        ? "From the pomodoros Your day wrote up with a project." : $"{Top.Count} projects in all.";

    private Color HueOf(string key) => _hues.TryGetValue(key, out var c) ? c : Color.Parse("#EDEDEF");

    // ── 3. The hour ─────────────────────────────────────────────────────────

    public string PeakHour => Stats == null ? "" : HourName(Stats.PeakHour);
    public IReadOnlyList<WrappedBar> Hours
    {
        get
        {
            if (Stats == null) return [];
            var max = Math.Max(1, Stats.ByHour.Max());
            // From 5 am to 4 am: the day as it's lived.
            return Enumerable.Range(0, 24).Select(i => (i + 5) % 24).Select(h => new WrappedBar(
                Math.Max(2, 150 * Stats.ByHour[h] / max),
                new SolidColorBrush(h == Stats.PeakHour ? Colors.White : Color.FromArgb(90, 255, 255, 255)),
                h % 6 == 0 ? HourName(h) : "", $"{HourName(h)}: {GraphCanvas.Hours(Stats.ByHour[h])}")).ToList();
        }
    }
    public string EarlyLate => Stats?.EarliestStart is { } early && Stats.LatestFinish is { } late
        ? $"Earliest start {early.ToString("H:mm", CultureInfo.CurrentCulture)}  ·  latest finish {late.ToString("H:mm", CultureInfo.CurrentCulture)}" : "";

    private static string HourName(int hour) => hour switch
    {
        0 => "midnight",
        12 => "noon",
        < 12 => $"{hour} am",
        _ => $"{hour - 12} pm",
    };

    // ── 4. The day of the week ──────────────────────────────────────────────

    public string BestWeekday => Stats == null ? "" : CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(Stats.BestWeekday) + "s";
    public IReadOnlyList<WrappedBar> Weekdays
    {
        get
        {
            if (Stats == null) return [];
            var max = Math.Max(1, Stats.ByWeekday.Max());
            var best = ((int)Stats.BestWeekday + 6) % 7;
            return Enumerable.Range(0, 7).Select(i => new WrappedBar(
                Math.Max(3, 190 * Stats.ByWeekday[i] / max),
                new SolidColorBrush(i == best ? Colors.White : Color.FromArgb(80, 255, 255, 255)),
                CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)((i + 1) % 7))[..1],
                GraphCanvas.Hours(Stats.ByWeekday[i]))).ToList();
        }
    }
    public string WeekdayNote => Stats == null || Stats.ByWeekday.Sum() <= 0 ? ""
        : $"{GraphCanvas.Hours(Stats.ByWeekday.Max())} on {BestWeekday}, more than any other day.";

    // ── 5. The biggest day ──────────────────────────────────────────────────

    public string BestDate => Stats?.BestDay is { } d ? d.Date.ToString("dddd d MMMM", CultureInfo.CurrentCulture) : "";
    public string BestNumbers => Stats?.BestDay is { } d ? $"{d.Pomodoros} pomodoros  ·  {GraphCanvas.Hours(d.Minutes)}" : "";
    public string BestHeadline => Stats?.BestDay?.Headline is { Length: > 0 } h ? $"“{h}”" : "";
    public bool HasBestHeadline => BestHeadline.Length > 0;

    // ── 6. The streak ───────────────────────────────────────────────────────

    public string Streak => Stats == null ? "" : Stats.LongestStreak.ToString(CultureInfo.CurrentCulture);
    public string StreakUnit => Stats?.LongestStreak == 1 ? "day in a row" : "days in a row";
    public string StreakDates => Stats?.StreakStart is { } s && Stats.LongestStreak > 1
        ? $"{s.ToString("d MMM", CultureInfo.CurrentCulture)} – {s.AddDays(Stats.LongestStreak - 1).ToString("d MMM", CultureInfo.CurrentCulture)}" : "";

    /// <summary>The month as a calendar (a month's Wrapped) with the days worked lit and the streak brightest.</summary>
    public IReadOnlyList<WrappedCalendarDay> Calendar
    {
        get
        {
            if (Stats == null || Choice == null || Choice.Period.IsYear) return [];
            var active = _pomodoros.Select(p => DateOnly.FromDateTime(p.StartUtc.AddMinutes(p.Minutes).ToLocalTime())).Where(Choice.Period.Contains).ToHashSet();
            var start = Choice.Period.Start;
            var lead = ((int)start.DayOfWeek + 6) % 7;
            var streak = Stats.StreakStart is { } ss ? (ss, ss.AddDays(Stats.LongestStreak - 1)) : (DateOnly.MinValue, DateOnly.MinValue);
            var days = new List<WrappedCalendarDay>();
            for (var i = 0; i < lead; i++) days.Add(new("", false, false, false));
            for (var d = start; d < Choice.Period.EndExclusive; d = d.AddDays(1))
                days.Add(new(d.Day.ToString(CultureInfo.CurrentCulture), active.Contains(d), true, d >= streak.Item1 && d <= streak.Item2));
            return days;
        }
    }
    public bool HasCalendar => Choice?.Period.IsYear == false;

    public IReadOnlyList<string> WeekdayInitials { get; } = Enumerable.Range(0, 7)
        .Select(i => CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)((i + 1) % 7))[..1]).ToList();

    // ── 7. Words ────────────────────────────────────────────────────────────

    public IReadOnlyList<WrappedWord> Words
    {
        get
        {
            var words = Stats?.Words ?? [];
            if (words.Count == 0) return [];
            var max = words.Max(w => w.Count);
            var min = words.Min(w => w.Count);
            return words.Select(w =>
            {
                var t = max == min ? 1 : (w.Count - min) / (double)(max - min);
                return new WrappedWord(w.Word, 15 + 25 * t, 0.55 + 0.45 * t);
            }).OrderBy(w => w.Text.Sum(c => c) % 7).ToList(); // mixed, not ranked; the same each time
        }
    }
    public bool HasWords => Words.Count > 0;

    // ── 8. Send-off ─────────────────────────────────────────────────────────

    public string OutroTitle => Choice == null ? "" : Choice.Label.EndsWith("so far", StringComparison.Ordinal) ? $"{Choice.Label}." : $"That was {Name}.";
    public string OutroNext => Choice == null ? "" : Choice.Period.IsYear ? $"On to {Choice.Period.Start.Year + 1}."
        : Choice.Label.EndsWith("so far", StringComparison.Ordinal) ? "Plenty of month left."
        : $"See you in {Choice.Period.EndExclusive.ToString("MMMM", CultureInfo.CurrentCulture)}.";
    public Color OutroGlowColor => Top.Count > 0 ? WithAlpha(HueOf(Top[0].Key), 110) : Color.FromArgb(70, 255, 255, 255);
    public Color OutroGlowFade => WithAlpha(OutroGlowColor, 0);

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
}
