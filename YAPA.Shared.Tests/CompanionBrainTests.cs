using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YAPA.Shared.Companion;
using YAPA.Shared.Contracts;

namespace YAPA.Shared.Tests;

/// <summary>The companion does what the timer is doing, and grows with the focus recorded.</summary>
[TestClass]
public class CompanionBrainTests
{
    private static readonly DateTime Afternoon = new(2026, 12, 5, 14, 0, 0);

    private static CompanionInputs In(PomodoroPhase phase, double progress = 0.5, int done = 3, bool brk = false, bool alert = false,
        DateTime? now = null, bool still = false, double hours = 100)
        => new(phase, brk, alert, progress, done, hours, false, now ?? Afternoon, still);

    [TestMethod]
    public void Each_phase_has_its_activity()
    {
        Assert.AreEqual(CompanionActivity.Idle, new CompanionBrain(1).Update(In(PomodoroPhase.NotStarted), 1).Activity);
        Assert.AreEqual(CompanionActivity.Writing, new CompanionBrain(1).Update(In(PomodoroPhase.Work), 1).Activity);
        Assert.AreEqual(CompanionActivity.Holding, new CompanionBrain(1).Update(In(PomodoroPhase.Pause), 1).Activity);
        Assert.AreEqual(CompanionActivity.Tea, new CompanionBrain(1).Update(In(PomodoroPhase.Pause, brk: true), 1).Activity);
        Assert.AreEqual(CompanionActivity.Tea, new CompanionBrain(1).Update(In(PomodoroPhase.Break, brk: true), 1).Activity);
        Assert.AreEqual(CompanionActivity.Cheer, new CompanionBrain(1).Update(In(PomodoroPhase.WorkEnded, alert: true), 1).Activity);
        Assert.AreEqual(CompanionActivity.Cheer, new CompanionBrain(1).Update(In(PomodoroPhase.BreakEnded, alert: true), 1).Activity);
        Assert.AreEqual(CompanionActivity.Holding, new CompanionBrain(1).Update(In(PomodoroPhase.WorkEnded), 1).Activity);
    }

    [TestMethod]
    public void It_sleeps_at_night_but_never_through_a_running_pomodoro()
    {
        var night = new DateTime(2026, 12, 5, 23, 30, 0);
        Assert.AreEqual(CompanionActivity.Asleep, new CompanionBrain(1).Update(In(PomodoroPhase.NotStarted, now: night), 1).Activity);
        Assert.AreEqual(CompanionActivity.Writing, new CompanionBrain(1).Update(In(PomodoroPhase.Work, now: night), 1).Activity);

        var hovered = new CompanionBrain(1) { Hovered = true };
        Assert.AreEqual(CompanionActivity.Idle, hovered.Update(In(PomodoroPhase.NotStarted, now: night), 1).Activity, "the pointer on it wakes it");
    }

    [TestMethod]
    public void It_nods_off_when_the_timer_sits_idle_long_enough()
    {
        var brain = new CompanionBrain(1);
        Assert.AreEqual(CompanionActivity.Idle, brain.Update(In(PomodoroPhase.NotStarted), 1).Activity);
        Assert.AreEqual(CompanionActivity.Idle, brain.Update(In(PomodoroPhase.NotStarted, now: Afternoon.AddMinutes(30)), 30 * 60).Activity);
        Assert.AreEqual(CompanionActivity.Asleep, brain.Update(In(PomodoroPhase.NotStarted, now: Afternoon.AddMinutes(41)), 41 * 60).Activity);
        Assert.AreEqual(CompanionActivity.Writing, brain.Update(In(PomodoroPhase.Work, now: Afternoon.AddMinutes(42)), 42 * 60).Activity);
    }

    [TestMethod]
    public void The_notebook_fills_with_the_pomodoro()
    {
        var early = new CompanionBrain(1).Update(In(PomodoroPhase.Work, progress: 0.1), 1);
        var late = new CompanionBrain(1).Update(In(PomodoroPhase.Work, progress: 0.95), 1);
        Assert.AreEqual(1, early.LinesDone);
        Assert.AreEqual(CompanionBrain.Lines - 1, late.LinesDone);
        Assert.IsTrue(late.LineWritten is > 0 and <= 1);
        Assert.AreEqual(CompanionBrain.Lines - 1, new CompanionBrain(1).Update(In(PomodoroPhase.Work, progress: 1), 1).LinesDone, "never past the last line");
    }

    [TestMethod]
    public void A_finished_pomodoro_flies_to_the_stack_before_it_counts()
    {
        var brain = new CompanionBrain(1);
        Assert.AreEqual(3, brain.Update(In(PomodoroPhase.Work, done: 3), 1).Stack);
        var landing = brain.Update(In(PomodoroPhase.WorkEnded, done: 4, alert: true), 2);
        Assert.AreEqual(3, landing.Stack, "the stack waits for the book");
        Assert.IsTrue(landing.FlyingBook >= 0);
        var landed = brain.Update(In(PomodoroPhase.WorkEnded, done: 4, alert: true), 3.5);
        Assert.AreEqual(4, landed.Stack);
        Assert.IsTrue(landed.FlyingBook < 0);
        Assert.AreEqual(0, brain.Update(In(PomodoroPhase.NotStarted, done: 0), 4).Stack, "a new day starts an empty stack");
    }

    [TestMethod]
    public void The_cheer_holds_still_when_pulsing_is_off()
    {
        var moving = new CompanionBrain(1).Update(In(PomodoroPhase.WorkEnded, alert: true), 0.119);
        var still = new CompanionBrain(1).Update(In(PomodoroPhase.WorkEnded, alert: true, still: true), 0.119);
        Assert.AreNotEqual(0, moving.Wave);
        Assert.AreEqual(0, still.Wave);
    }

    [TestMethod]
    public void A_poke_makes_it_hop_and_shows_a_heart()
    {
        var brain = new CompanionBrain(1);
        brain.Update(In(PomodoroPhase.NotStarted), 10);
        brain.Poke();
        var hop = brain.Update(In(PomodoroPhase.NotStarted), 10.25);
        Assert.IsTrue(hop.Bob < -3, $"bob {hop.Bob}");
        Assert.IsTrue(hop.Heart >= 0);
        Assert.IsTrue(brain.Update(In(PomodoroPhase.NotStarted), 12).Heart < 0);
    }

    [TestMethod]
    public void Eyes_follow_the_pointer_when_idle()
    {
        var brain = new CompanionBrain(1) { LookTarget = (200, 0) };
        var pose = brain.Update(In(PomodoroPhase.NotStarted), 0.5);
        Assert.IsTrue(pose.LookX > 2, $"look {pose.LookX}");
        brain.LookTarget = (-200, 0);
        Assert.IsTrue(brain.Update(In(PomodoroPhase.NotStarted), 0.6).LookX < -2);
    }

    [TestMethod]
    public void The_sprout_grows_with_all_the_focus_ever_recorded()
    {
        Assert.AreEqual(0, CompanionGrowth.Stage(0));
        Assert.AreEqual(0, CompanionGrowth.Stage(9.9));
        Assert.AreEqual(1, CompanionGrowth.Stage(10));
        Assert.AreEqual(3, CompanionGrowth.Stage(223));
        Assert.AreEqual(4, CompanionGrowth.Stage(400));
        Assert.AreEqual(400, CompanionGrowth.NextAt(223));
        Assert.IsNull(CompanionGrowth.NextAt(1000));
        Assert.AreEqual(3, new CompanionBrain(1).Update(In(PomodoroPhase.Work, hours: 223), 1).Sprout);
    }
}
