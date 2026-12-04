using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YAPA.Avalonia.Persistence;
using YAPA.Avalonia.Services;
using YAPA.Shared.Common;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Tests.AppLogic;

/// <summary>Opening the app: the same day carries on; an earlier day's session waits for the user's choice.</summary>
[TestClass]
[DoNotParallelize]
public class NewDayTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;

    /// <summary>Works 18 minutes of a pomodoro and "quits" at <paramref name="quitUtc"/>, leaving its snapshot on disk.</summary>
    private static void WorkThenQuit(DateTime quitUtc)
    {
        var first = new Rig();
        first.Clock.UtcNow = quitUtc.AddMinutes(-18);
        using var snapshots = new SnapshotService(first.Engine, first.Clock, new NewtonsoftJson(), Utc);
        first.Engine.Start();
        first.Elapse(18 * 60);
        snapshots.Save();
    }

    private static (Rig Rig, SnapshotService Snapshots) Open(DateTime nowUtc)
    {
        var rig = new Rig();
        rig.Clock.UtcNow = nowUtc;
        return (rig, new SnapshotService(rig.Engine, rig.Clock, new NewtonsoftJson(), Utc));
    }

    [TestMethod]
    public void The_same_day_carries_on_without_asking()
    {
        WorkThenQuit(new DateTime(2026, 12, 3, 14, 0, 0, DateTimeKind.Utc));
        var (rig, snapshots) = Open(new DateTime(2026, 12, 3, 16, 0, 0, DateTimeKind.Utc));
        using (snapshots)
        {
            Assert.IsTrue(snapshots.Restore(resume: false));
            Assert.IsNull(snapshots.Waiting);
            Assert.AreEqual(PomodoroPhase.Pause, rig.Engine.Phase);
        }
    }

    [TestMethod]
    public void Past_midnight_is_still_the_same_night()
    {
        WorkThenQuit(new DateTime(2026, 12, 4, 0, 30, 0, DateTimeKind.Utc));
        var (_, snapshots) = Open(new DateTime(2026, 12, 4, 0, 45, 0, DateTimeKind.Utc));
        using (snapshots)
        {
            Assert.IsTrue(snapshots.Restore(resume: false), "the day turns over at 4 am, not midnight");
            Assert.IsNull(snapshots.Waiting);
        }
    }

    [TestMethod]
    public void A_new_day_asks_and_shows_a_fresh_timer_meanwhile()
    {
        WorkThenQuit(new DateTime(2026, 12, 2, 22, 40, 0, DateTimeKind.Utc));
        var (rig, snapshots) = Open(new DateTime(2026, 12, 3, 7, 35, 0, DateTimeKind.Utc));
        using (snapshots)
        {
            Assert.IsFalse(snapshots.Restore(resume: false));
            Assert.AreEqual(PomodoroPhase.NotStarted, rig.Engine.Phase, "fresh until the user chooses");
            var waiting = snapshots.Waiting!;
            Assert.AreEqual(new DateOnly(2026, 12, 2), waiting.Day);
            Assert.AreEqual(PomodoroPhase.Pause, waiting.Phase);
            Assert.AreEqual(PomodoroPhase.Work, waiting.PausedPhase);
            Assert.AreEqual(18, waiting.Minutes);
        }
    }

    [TestMethod]
    public void Continue_brings_the_session_back_paused()
    {
        WorkThenQuit(new DateTime(2026, 12, 2, 22, 40, 0, DateTimeKind.Utc));
        var (rig, snapshots) = Open(new DateTime(2026, 12, 3, 7, 35, 0, DateTimeKind.Utc));
        using (snapshots)
        {
            snapshots.Restore(resume: false);
            var resolved = 0;
            snapshots.WaitingResolved += () => resolved++;
            Assert.IsTrue(snapshots.ContinueEarlier());
            Assert.AreEqual(PomodoroPhase.Pause, rig.Engine.Phase);
            Assert.AreEqual(18 * 60, rig.Engine.Elapsed);
            Assert.IsNull(snapshots.Waiting);
            Assert.AreEqual(1, resolved);
        }
    }

    [TestMethod]
    public void Start_fresh_lets_it_go_for_good()
    {
        WorkThenQuit(new DateTime(2026, 12, 2, 22, 40, 0, DateTimeKind.Utc));
        var (rig, snapshots) = Open(new DateTime(2026, 12, 3, 7, 35, 0, DateTimeKind.Utc));
        using (snapshots)
        {
            snapshots.Restore(resume: false);
            snapshots.StartFresh();
            Assert.IsNull(snapshots.Waiting);
            Assert.AreEqual(PomodoroPhase.NotStarted, rig.Engine.Phase);
        }
        var (_, again) = Open(new DateTime(2026, 12, 3, 7, 40, 0, DateTimeKind.Utc));
        using (again)
        {
            Assert.IsFalse(again.Restore(resume: false));
            Assert.IsNull(again.Waiting, "nothing left to ask about");
        }
    }

    [TestMethod]
    public void Starting_a_pomodoro_while_it_asks_is_starting_fresh()
    {
        WorkThenQuit(new DateTime(2026, 12, 2, 22, 40, 0, DateTimeKind.Utc));
        var (rig, snapshots) = Open(new DateTime(2026, 12, 3, 7, 35, 0, DateTimeKind.Utc));
        using (snapshots)
        {
            snapshots.Restore(resume: false);
            var resolved = 0;
            snapshots.WaitingResolved += () => resolved++;
            rig.Engine.Start();
            Assert.IsNull(snapshots.Waiting);
            Assert.AreEqual(1, resolved, "the question goes away");
            Assert.AreEqual(0, rig.Engine.Elapsed);
        }
    }

    [TestMethod]
    public void Quitting_before_choosing_asks_again_next_time()
    {
        WorkThenQuit(new DateTime(2026, 12, 2, 22, 40, 0, DateTimeKind.Utc));
        var (_, snapshots) = Open(new DateTime(2026, 12, 3, 7, 35, 0, DateTimeKind.Utc));
        using (snapshots)
        {
            snapshots.Restore(resume: false);
            snapshots.Save(); // quit without answering
        }
        var (_, again) = Open(new DateTime(2026, 12, 3, 8, 0, 0, DateTimeKind.Utc));
        using (again)
        {
            again.Restore(resume: false);
            Assert.IsNotNull(again.Waiting, "the earlier session was kept, not overwritten by the fresh timer");
        }
    }

    [TestMethod]
    public void Started_to_resume_carries_straight_on()
    {
        WorkThenQuit(new DateTime(2026, 12, 2, 22, 40, 0, DateTimeKind.Utc));
        var (rig, snapshots) = Open(new DateTime(2026, 12, 3, 7, 35, 0, DateTimeKind.Utc));
        using (snapshots)
        {
            Assert.IsTrue(snapshots.Restore(resume: true), "--start (the installer restarting it) never asks");
            Assert.AreEqual(PomodoroPhase.Work, rig.Engine.Phase);
        }
    }

    [TestMethod]
    public void A_week_old_session_starts_fresh_without_asking()
    {
        WorkThenQuit(new DateTime(2026, 11, 20, 22, 40, 0, DateTimeKind.Utc));
        var (_, snapshots) = Open(new DateTime(2026, 12, 3, 7, 35, 0, DateTimeKind.Utc));
        using (snapshots)
        {
            Assert.IsFalse(snapshots.Restore(resume: false));
            Assert.IsNull(snapshots.Waiting);
        }
    }

    [TestMethod]
    public void The_question_says_where_it_stopped_in_plain_words()
    {
        var today = new DateOnly(2026, 12, 3);
        Assert.AreEqual("Yesterday you stopped 18 min into pomodoro 2 of 4. Pick up where you left off, or start the day fresh?",
            NewDayPrompt.Describe(new EarlierSession(today.AddDays(-1), PomodoroPhase.Pause, PomodoroPhase.Work, 2, 18), today, 4));
        StringAssert.StartsWith(NewDayPrompt.Describe(new EarlierSession(today.AddDays(-1), PomodoroPhase.WorkEnded, PomodoroPhase.Work, 3, 50), today, 4),
            "Yesterday you finished pomodoro 3 of 4, before its break.");
        StringAssert.StartsWith(NewDayPrompt.Describe(new EarlierSession(new DateOnly(2026, 11, 30), PomodoroPhase.Pause, PomodoroPhase.Break, 2, 4), today, 4),
            "On Monday you were at pomodoro 2 of 4 in the cycle.");
    }
}
