using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YAPA.Shared.Graph;

namespace YAPA.Shared.Tests;

/// <summary>The graph of what was worked on: projects as hubs, pomodoros linked to them and to their kind.</summary>
[TestClass]
public class WorkGraphTests
{
    private static readonly DateTime Monday = new(2026, 11, 30, 14, 0, 0, DateTimeKind.Utc);

    private static GraphPomodoro P(int id, string title, params string[] projects)
        => new(id, Monday.AddHours(id), 50, title, "", projects);

    [TestMethod]
    public void Projects_are_merged_by_name_and_sized_by_their_hours()
    {
        var g = WorkGraph.Build([P(1, "Added timer themes", "YAPA 2"), P(2, "Fixed quit errors", "yapa2"), P(3, "Graded homework", "TA grading", "YAPA 2")]);
        var yapa = g.Projects.Single(p => p.Key == "p:yapa2");
        Assert.AreEqual("YAPA 2", yapa.Label, "the spelling used most");
        Assert.AreEqual(150, yapa.Minutes);
        Assert.AreEqual(3, yapa.Count);
        Assert.AreEqual(2, g.Projects.Count());
        var bridge = g.Nodes.Single(n => n.PomodoroId == 3);
        CollectionAssert.AreEquivalent(new[] { g.Projects.Single(p => p.Label == "TA grading").Index, yapa.Index }, bridge.Projects.ToList());
        Assert.AreEqual(bridge.Projects[0], bridge.Home, "coloured by its first project");
    }

    [TestMethod]
    public void Pomodoros_without_a_title_are_left_out()
    {
        var g = WorkGraph.Build([P(1, "", "YAPA 2"), P(2, "  ", "YAPA 2"), P(3, "Wrote the graph", "YAPA 2")]);
        Assert.AreEqual(1, g.Pomodoros.Count());
    }

    [TestMethod]
    public void Titles_that_share_words_are_linked_and_others_are_not()
    {
        var g = WorkGraph.Build([
            P(1, "Grading HW4 submissions"), P(2, "Grading homework 4 submissions"), P(3, "Watched YouTube"),
            P(4, "Watched YouTube videos"), P(5, "Solved interval problems on LeetCode"),
        ]);
        bool Linked(int a, int b) => g.Edges.Any(e => e.Similar
            && new[] { g.Nodes[e.A].PomodoroId, g.Nodes[e.B].PomodoroId }.OrderBy(x => x).SequenceEqual(new int?[] { a, b }));
        Assert.IsTrue(Linked(1, 2));
        Assert.IsTrue(Linked(3, 4));
        Assert.IsFalse(Linked(1, 3));
        Assert.IsFalse(g.Edges.Any(e => g.Nodes[e.A].PomodoroId == 5 || g.Nodes[e.B].PomodoroId == 5));
    }

    [TestMethod]
    public void Similar_links_stay_few_even_when_everything_is_alike()
    {
        var g = WorkGraph.Build(Enumerable.Range(1, 60).Select(i => P(i, $"Grading homework batch {i % 3}", "TA grading")));
        var similar = g.Edges.Count(e => e.Similar);
        Assert.IsTrue(similar <= 60 * WorkGraph.SimilarPerNode, $"{similar} similar links");
    }

    [TestMethod]
    public void Words_drop_filler_and_meet_across_endings()
    {
        var a = WorkGraph.Words("Fixed the timer's quit errors");
        var b = WorkGraph.Words("Fixing quit error");
        Assert.IsTrue(a.Overlaps(b));
        Assert.IsFalse(a.Contains("the"));
    }

    [TestMethod]
    public void The_layout_settles_with_projects_pulling_their_pomodoros_close()
    {
        var pomodoros = Enumerable.Range(1, 40).Select(i => P(i, $"Task {i}", i % 2 == 0 ? "Alpha" : "Beta")).ToList();
        var g = WorkGraph.Build(pomodoros);
        var layout = new ForceLayout(g);
        layout.Seed();
        layout.Warm(600);
        Assert.IsTrue(layout.Settled);
        Assert.IsTrue(g.Nodes.All(n => double.IsFinite(n.X) && double.IsFinite(n.Y)));
        double Distance(GraphNode a, GraphNode b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
        var alpha = g.Projects.Single(p => p.Label == "Alpha");
        var beta = g.Projects.Single(p => p.Label == "Beta");
        var own = g.Pomodoros.Where(n => n.Home == alpha.Index).Average(n => Distance(n, alpha));
        var other = g.Pomodoros.Where(n => n.Home == beta.Index).Average(n => Distance(n, alpha));
        Assert.IsTrue(own < other, $"own {own:0} vs other {other:0}");
    }

    [TestMethod]
    public void Known_places_are_kept_when_the_graph_is_rebuilt()
    {
        var g = WorkGraph.Build([P(1, "A thing", "Alpha")]);
        var layout = new ForceLayout(g);
        layout.Seed(new System.Collections.Generic.Dictionary<string, (double, double)> { ["#1"] = (123, -45) });
        var node = g.Nodes.Single(n => n.PomodoroId == 1);
        Assert.AreEqual((123.0, -45.0), (node.X, node.Y));
    }
}
