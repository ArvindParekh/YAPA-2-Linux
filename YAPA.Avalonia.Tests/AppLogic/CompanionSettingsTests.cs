using Microsoft.VisualStudio.TestTools.UnitTesting;
using YAPA.Avalonia.Companion;
using YAPA.Avalonia.Companion.Art;
using YAPA.Shared.Common;

namespace YAPA.Avalonia.Tests.AppLogic;

/// <summary>Which companion it is, kept across restarts; nothing it doesn't know.</summary>
[TestClass]
public class CompanionSettingsTests
{
    private static CompanionSettings Open(MemoryEnvironment env) => new(new JsonYapaSettings(env, new NewtonsoftJson()));

    [TestMethod]
    public void A_new_companion_is_Line()
    {
        Assert.AreEqual("line", Open(new MemoryEnvironment()).Character);
    }

    [TestMethod]
    public void The_character_survives_a_restart_and_unknown_ones_fall_back()
    {
        var env = new MemoryEnvironment();
        Open(env).Character = "dog";
        Assert.AreEqual("dog", Open(env).Character);
        Open(env).Character = "dragon";
        Assert.AreEqual(CompanionArts.DefaultKey, Open(env).Character);
    }

    [TestMethod]
    public void Every_character_has_a_unique_key_and_a_name()
    {
        var keys = new System.Collections.Generic.HashSet<string>();
        foreach (var art in CompanionArts.All)
        {
            Assert.IsTrue(keys.Add(art.Key), art.Key);
            Assert.IsFalse(string.IsNullOrWhiteSpace(art.Name));
            Assert.IsFalse(string.IsNullOrWhiteSpace(art.Description));
        }
        Assert.AreEqual(5, keys.Count, "Line, Cat, Dog, Eyes and Pip");
    }
}
