using System;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YAPA.Avalonia.Assistant;
using YAPA.Avalonia.Audio;
using YAPA.Avalonia.Companion;
using YAPA.Avalonia.Companion.Art;
using YAPA.Avalonia.Journal;
using YAPA.Avalonia.Specifics;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Tests.Assistant;

/// <summary>What `yapa2 --title` and `--settings --json` do in the running instance.</summary>
[TestClass]
public class ScriptingTests
{
    [TestMethod]
    public void Title_names_the_last_pomodoro_when_none_is_running()
    {
        using var rig = new AssistantRig(withJournal: true);
        var namer = new PomodoroNamer(rig.Engine, rig.History, rig.Day!);
        Assert.IsFalse(namer.Name("anything").Ok, "nothing to name yet");

        var older = new PomodoroEntity { DateTime = rig.Clock.UtcNow.AddHours(-3), Count = 1, DurationMin = 50, ProfileName = "Pomodoro" };
        var last = new PomodoroEntity { DateTime = rig.Clock.UtcNow.AddHours(-1), Count = 1, DurationMin = 50, ProfileName = "Pomodoro" };
        rig.History.Add(last);
        rig.History.Add(older); // a later id, but it ended earlier

        var (ok, message) = namer.Name("  AWS\nlab  ");
        Assert.IsTrue(ok, message);
        Assert.AreEqual("AWS lab", rig.Day!.UserTitle(last.Id));
        Assert.IsNull(rig.Day.UserTitle(older.Id));

        Assert.IsTrue(namer.Name("").Ok);
        Assert.IsNull(rig.Day.UserTitle(last.Id), "an empty title gives it back to the write-up");
        Assert.IsFalse(namer.Name(new string('x', PomodoroNamer.MaxLength + 1)).Ok);
    }

    [TestMethod]
    public void Title_given_while_a_pomodoro_runs_is_stored_when_it_completes()
    {
        using var rig = new AssistantRig(withJournal: true);
        var namer = new PomodoroNamer(rig.Engine, rig.History, rig.Day!);
        var before = new PomodoroEntity { DateTime = rig.Clock.UtcNow.AddHours(-1), Count = 1, DurationMin = 50, ProfileName = "Pomodoro" };
        rig.History.Add(before);

        rig.Engine.Start();
        Assert.IsTrue(namer.Name("Parser fix").Ok);
        Assert.IsNull(rig.Day!.UserTitle(before.Id), "not the previous pomodoro's title");
        rig.Engine.Pause();
        rig.Engine.Start();
        rig.Elapse(50 * 60);

        Assert.AreEqual(PomodoroPhase.WorkEnded, rig.Engine.Phase);
        var done = rig.History.All().MaxBy(p => p.Id)!;
        Assert.AreNotEqual(before.Id, done.Id);
        Assert.AreEqual("Parser fix", rig.Day.UserTitle(done.Id));
        Assert.IsNull(namer.Pending);
    }

    [TestMethod]
    public void A_stopped_pomodoro_takes_its_pending_title_with_it()
    {
        using var rig = new AssistantRig(withJournal: true);
        var namer = new PomodoroNamer(rig.Engine, rig.History, rig.Day!);

        rig.Engine.Start();
        namer.Name("Abandoned");
        rig.Engine.Stop();
        Assert.IsNull(namer.Pending);

        rig.Engine.Start();
        rig.Elapse(50 * 60);
        Assert.IsNull(rig.Day!.UserTitle(rig.History.All().MaxBy(p => p.Id)!.Id), "the next pomodoro isn't given it");
    }

    [TestMethod]
    public void Settings_for_scripts_carry_ranges_and_choices_as_data()
    {
        using var rig = new AssistantRig();
        var catalog = new SettingsCatalog(rig.EngineSettings, rig.General, rig.Look, new AvaloniaThemeSettings(rig.Settings), rig.Ambience,
            new SoundSettings(rig.Settings), new AssistantSettings(rig.Settings), rig.Music, rig.Texts, new CompanionSettings(rig.Settings));
        var all = catalog.DescribeForScripts().Select(n => n!.AsObject()).ToDictionary(o => o["key"]!.GetValue<string>());

        Assert.AreEqual(catalog.Entries.Count, all.Count);
        var work = all["timer.work_minutes"];
        Assert.AreEqual("integer", work["type"]!.GetValue<string>());
        Assert.AreEqual(50, work["value"]!.GetValue<int>());
        CollectionAssert.AreEqual(CompanionArts.All.Select(a => a.Key).ToList(),
            all["companion.character"]["choices"]!.AsArray().Select(c => c!["value"]!.GetValue<string>()).ToList());
        Assert.AreEqual((1, 240), (work["min"]!.GetValue<int>(), work["max"]!.GetValue<int>()));
        Assert.AreEqual((0, 100), (all["sound.volume"]["min"]!.GetValue<int>(), all["sound.volume"]["max"]!.GetValue<int>()));

        // Every listed choice is one the setting accepts, so a script can offer them as they are.
        foreach (var setting in all.Values.Where(o => o["type"]!.GetValue<string>() == "choice"))
        {
            var key = setting["key"]!.GetValue<string>();
            var choices = setting["choices"]!.AsArray().Select(c => c!["value"]!.GetValue<string>()).ToList();
            Assert.IsTrue(choices.Count > 1, key);
            CollectionAssert.Contains(choices, setting["value"]!.GetValue<string>(), key);
            Assert.IsTrue(setting["choices"]!.AsArray().All(c => c!["meaning"] != null), $"{key}: a meaning split into a choice of its own");
            foreach (var choice in choices) catalog.Validate(new JsonObject { [key] = choice });
        }
        Assert.IsTrue(all["text.quote"]["maxLength"]!.GetValue<int>() > 0);
    }
}
