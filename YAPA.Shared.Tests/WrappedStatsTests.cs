#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YAPA.Shared.Wrapped;

namespace YAPA.Shared.Tests;

/// <summary>What Wrapped says about a month, worked out right.</summary>
[TestClass]
public class WrappedStatsTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    private static WrappedPomodoro P(int day, int hour, string? title = null, params string[] projects)
        => new(new DateTime(2026, 11, day, hour, 0, 0, DateTimeKind.Utc), 50, projects, title);

    private static WrappedStats November(params WrappedPomodoro[] pomodoros)
        => WrappedStats.Compute(WrappedPeriod.Month(2026, 11), pomodoros, Utc, today: new DateOnly(2026, 12, 5));

    [TestMethod]
    public void Totals_count_only_the_period()
    {
        var s = November(P(1, 9), P(1, 10), P(30, 22), new(new DateTime(2026, 10, 31, 9, 0, 0, DateTimeKind.Utc), 50, [], null));
        Assert.AreEqual(3, s.Pomodoros);
        Assert.AreEqual(150, s.Minutes);
        Assert.AreEqual(2, s.ActiveDays);
        Assert.AreEqual(30, s.DaysSoFar, "a finished month counts all its days");
        Assert.AreEqual(50, s.PreviousMinutes);
    }

    [TestMethod]
    public void A_pomodoro_on_two_projects_gives_each_half()
    {
        var s = November(P(2, 9, "x", "YAPA 2"), P(2, 10, "y", "YAPA 2", "TA grading"), P(3, 9, "z", "yapa2"));
        Assert.AreEqual("YAPA 2", s.Projects[0].Name);
        Assert.AreEqual(125, s.Projects[0].Minutes);
        Assert.AreEqual(25, s.Projects[1].Minutes);
        Assert.AreEqual(150, s.MinutesInProjects);
    }

    [TestMethod]
    public void Rhythm_streak_and_best_day()
    {
        var s = November(P(4, 9), P(5, 9), P(5, 10), P(5, 11), P(6, 14), P(9, 9));
        Assert.AreEqual(9, s.PeakHour);
        Assert.AreEqual(3, s.LongestStreak);
        Assert.AreEqual(new DateOnly(2026, 11, 4), s.StreakStart);
        Assert.AreEqual(new DateOnly(2026, 11, 5), s.BestDay!.Date);
        Assert.AreEqual(3, s.BestDay.Pomodoros);
        Assert.AreEqual(DayOfWeek.Thursday, s.BestWeekday, "5 Nov 2026 is a Thursday");
    }

    [TestMethod]
    public void The_late_evening_counts_as_late_not_early()
    {
        var s = November(P(10, 7), new(new DateTime(2026, 11, 11, 0, 10, 0, DateTimeKind.Utc), 50, [], null));
        Assert.AreEqual(new TimeOnly(7, 0), s.EarliestStart);
        Assert.AreEqual(new TimeOnly(1, 0), s.LatestFinish);
    }

    [TestMethod]
    public void Words_are_counted_by_stem_and_shown_as_written()
    {
        var s = November(P(1, 9, "Grading HW4 submissions"), P(1, 10, "Graded homework"), P(2, 9, "LeetCode intervals"), P(2, 10, "LeetCode trees"));
        var words = s.Words.ToDictionary(w => w.Word, w => w.Count);
        Assert.AreEqual(2, words["LeetCode"]);
        Assert.IsTrue(words.Keys.Any(k => k.StartsWith("Grad", StringComparison.Ordinal)));
        Assert.IsFalse(words.ContainsKey("trees"), "once isn't a theme");
    }

    [TestMethod]
    public void A_month_in_progress_counts_its_days_so_far()
    {
        var s = WrappedStats.Compute(WrappedPeriod.Month(2026, 12), [P(1, 9)], Utc, today: new DateOnly(2026, 12, 5));
        Assert.AreEqual(5, s.DaysSoFar);
        Assert.IsTrue(s.IsEmpty);
    }
}
