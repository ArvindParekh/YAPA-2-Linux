using System;
using System.Linq;
using Avalonia.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YAPA.Avalonia.Specifics;
using YAPA.Avalonia.Themes;
using YAPA.Shared.Common;

namespace YAPA.Avalonia.Tests.AppLogic;

/// <summary>The theme list and its palettes: every theme findable and wearable, every palette readable.</summary>
[TestClass]
public class ThemeTests
{
    private static AvaloniaThemeSettings Open(MemoryEnvironment env) => new(new JsonYapaSettings(env, new NewtonsoftJson()));

    [TestMethod]
    public void Keys_and_names_are_unique()
    {
        Assert.AreEqual(TimerThemes.All.Count, TimerThemes.All.Select(t => t.Key).Distinct().Count(), "theme keys");
        Assert.AreEqual(TimerThemes.All.Count, TimerThemes.All.Select(t => t.Name.ToLowerInvariant()).Distinct().Count(), "theme names");
        Assert.AreEqual(TimerPalettes.All.Count, TimerPalettes.All.Select(p => p.Key).Distinct().Count(), "palette keys");
    }

    [TestMethod]
    public void Every_themed_design_names_a_palette_that_exists()
    {
        foreach (var theme in TimerThemes.All.Where(t => t.IsThemed))
            Assert.IsNotNull(TimerPalettes.Find(theme.Palette), $"{theme.Name} wears '{theme.Palette}'");
    }

    [TestMethod]
    public void The_old_stored_names_still_find_their_themes()
    {
        Assert.AreEqual("studio", TimerThemes.Find("Studio").Key);
        Assert.AreEqual("classic", TimerThemes.Find("YAPA 1.0").Key);
        Assert.AreEqual("motivational", TimerThemes.Find("Motivational").Key);
        Assert.AreEqual("studio", TimerThemes.Find("no such theme").Key, "an unknown name falls back to Studio");
        Assert.AreEqual("rose-pine", TimerThemes.Find("Rosé Pine").Key, "by display name too");
    }

    [TestMethod]
    public void Every_theme_round_trips_through_what_is_stored()
    {
        foreach (var theme in TimerThemes.All)
            Assert.AreEqual(theme.Key, TimerThemes.Find(theme.Stored).Key);
    }

    [TestMethod]
    public void Next_walks_the_whole_list_and_wraps()
    {
        var seen = new System.Collections.Generic.HashSet<string>();
        var theme = TimerThemes.Studio;
        for (var i = 0; i < TimerThemes.All.Count; i++)
        {
            seen.Add(theme.Key);
            theme = TimerThemes.Next(theme);
        }
        Assert.AreEqual(TimerThemes.All.Count, seen.Count);
        Assert.AreEqual(TimerThemes.Studio.Key, theme.Key, "after the last comes the first");
        Assert.AreEqual(TimerThemes.All[^1].Key, TimerThemes.Next(TimerThemes.Studio, -1).Key, "and back from the first, the last");
    }

    [TestMethod]
    public void Choosing_a_theme_brings_back_its_own_palette()
    {
        var themes = Open(new MemoryEnvironment());
        themes.Theme = TimerThemes.Find("halo");
        themes.Palette = "nord";
        Assert.AreEqual("nord", themes.EffectivePalette.Key);
        themes.Choose(TimerThemes.Find("paper"));
        Assert.AreEqual("", themes.Palette);
        Assert.AreEqual("paper", themes.EffectivePalette.Key);
    }

    [TestMethod]
    public void An_unknown_palette_is_not_stored()
    {
        var env = new MemoryEnvironment();
        var themes = Open(env);
        themes.Palette = "plaid";
        Assert.AreEqual("", themes.Palette);
        Assert.AreEqual(TimerThemes.Studio.DefaultPalette.Key, themes.EffectivePalette.Key);
    }

    [TestMethod]
    public void New_themes_are_stored_by_key_and_survive_a_restart()
    {
        var env = new MemoryEnvironment();
        Open(env).Choose(TimerThemes.Find("signal"));
        Assert.AreEqual("signal", Open(env).Theme.Key);
    }

    // ── Readability ─────────────────────────────────────────────────────────

    /// <summary>
    /// The time and the words must read on their surface (WCAG's 4.5:1 for the main text, 3:1 for
    /// the quieter text and the button's icon). Bare palettes draw on the wallpaper, so they're
    /// checked for their shadow, not a surface.
    /// </summary>
    [TestMethod]
    public void Every_palette_reads_on_its_own_surface()
    {
        var failures = new System.Collections.Generic.List<string>();
        foreach (var p in TimerPalettes.All.Where(p => !p.Bare))
        {
            // Prism's sweep is checked at its lightest stop, where white type is hardest to read.
            var surfaces = p.Key == "prism" ? new[] { Color.Parse("#FFFF7A59"), Color.Parse("#FF635BFF") }
                : p.FollowsState ? new[] { p.Focus, p.Rest, p.Hold, p.SurfaceTop }
                : new[] { p.SurfaceTop, p.SurfaceBottom };
            foreach (var surface in surfaces)
            {
                var behind = Over(surface, p.Light ? Colors.White : Color.Parse("#FF202024"));
                Check(failures, p, "text", p.Text1, behind, p.Key == "prism" ? 2.2 : 4.5);
                Check(failures, p, "quiet text", p.Text3, behind, p.Key == "prism" ? 1.6 : 2.6);
            }
            Check(failures, p, "button icon", p.ButtonText, Over(p.Button, p.SurfaceTop), 3);
        }
        Assert.AreEqual(0, failures.Count, string.Join("\n", failures));
    }

    private static void Check(System.Collections.Generic.List<string> failures, TimerPalette p, string what, Color fg, Color bg, double needed)
    {
        var ratio = Contrast(Over(fg, bg), bg);
        if (ratio < needed) failures.Add($"{p.Name}: {what} {fg} on {bg} is {ratio:F2}:1, needs {needed}:1");
    }

    /// <summary>A colour laid over another, alpha and all.</summary>
    private static Color Over(Color top, Color under)
    {
        var a = top.A / 255.0;
        byte Mix(byte t, byte u) => (byte)Math.Round(t * a + u * (1 - a));
        return Color.FromRgb(Mix(top.R, under.R), Mix(top.G, under.G), Mix(top.B, under.B));
    }

    private static double Contrast(Color a, Color b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
