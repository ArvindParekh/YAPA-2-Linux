using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;

namespace YAPA.Avalonia.Themes;

/// <summary>How a theme lays the timer out. Each is one face (a UserControl under Themes/Faces).</summary>
public enum FaceLayout
{
    /// <summary>The Studio card: status line, the time and one round button, the note, a hairline of progress.</summary>
    Card,
    /// <summary>A pill: the time and one button, with the progress as a ring around the button.</summary>
    Capsule,
    /// <summary>A tile with the time inside a progress ring.</summary>
    Ring,
    /// <summary>Digits on the desktop, no plate.</summary>
    Float,
    /// <summary>A slim bar the progress fills.</summary>
    Strip,
    /// <summary>A colour block: big numerals over a row of segments.</summary>
    Blocks,
    /// <summary>A prompt, the time and an ASCII progress bar.</summary>
    Terminal,
    /// <summary>The original YAPA 1.0 window (its own looks, not a palette).</summary>
    Classic,
    /// <summary>The timer with a motivational quote (its own window).</summary>
    Motivational,
}

/// <summary>How the Ring face draws its progress.</summary>
public enum RingStyle { Solid, Ticks, Dots }

/// <summary>The fonts a theme can set its digits or labels in. All bundled, all OFL.</summary>
public enum ThemeFont { Geist, Inter, GeistMono, InstrumentSerif, GeistPixel, JetBrainsMono, BigShoulders, Bricolage, DMMono }

/// <summary>How a theme sets its words: as written, all lower case (terminals, hardware), or all caps (posters).</summary>
public enum LabelCase { Normal, Lower, Upper }

/// <summary>
/// One design of the timer: a layout, a palette and a type treatment, tuned together. The user
/// picks one in the gallery (or with T on the timer), and may put another palette on it.
/// </summary>
/// <param name="Key">Stable id: what is stored, and what the assistant's catalog uses.</param>
/// <param name="DigitSize">The digits' size at the default timer size; 0 takes the layout's own.</param>
/// <param name="Radius">The surface's corner radius; negative takes the layout's own.</param>
public sealed record TimerTheme(
    string Key, string Name, string Description, FaceLayout Layout, string Palette,
    ThemeFont Digits = ThemeFont.Geist, FontWeight DigitWeight = FontWeight.Light, bool DigitItalic = false,
    double DigitSize = 0, double DigitSpacing = double.NaN,
    ThemeFont Labels = ThemeFont.Geist, ThemeFont Mono = ThemeFont.GeistMono, LabelCase Case = LabelCase.Normal,
    RingStyle Ring = RingStyle.Solid, double Radius = -1)
{
    /// <summary>What AvaloniaThemeSettings.ActiveTheme holds: the old names for the three themes that had them.</summary>
    public string Stored => Key switch
    {
        "studio" => TimerThemes.StudioStored,
        "classic" => TimerThemes.ClassicStored,
        "motivational" => TimerThemes.MotivationalStored,
        _ => Key,
    };

    /// <summary>Drawn by the shared themed window (palettes apply); Classic and Motivational have windows of their own.</summary>
    public bool IsThemed => Layout is not (FaceLayout.Classic or FaceLayout.Motivational);

    public TimerPalette DefaultPalette => TimerPalettes.Find(Palette) ?? TimerPalettes.Default;

    public string LayoutName => TimerThemes.LayoutName(Layout);

    /// <summary>The Ring face's stroke: a solid arc's width, a tick's base length, a dot's diameter.</summary>
    public double RingThickness => Ring switch { RingStyle.Ticks => 6, RingStyle.Dots => 7, _ => 6 };
}

public static class TimerThemes
{
    // The stored names of the themes that predate this list, kept so profiles (and older builds) agree.
    public const string StudioStored = "Studio";
    public const string ClassicStored = "YAPA 1.0";
    public const string MotivationalStored = "Motivational";

    private const FontWeight Thin = FontWeight.Thin;
    private const FontWeight ExtraLight = FontWeight.ExtraLight;
    private const FontWeight Light = FontWeight.Light;
    private const FontWeight Regular = FontWeight.Regular;
    private const FontWeight Medium = FontWeight.Medium;
    private const FontWeight SemiBold = FontWeight.SemiBold;
    private const FontWeight Bold = FontWeight.Bold;

    /// <summary>Every theme, in the gallery's order: grouped by layout, the quieter ones first in each group.</summary>
    public static readonly IReadOnlyList<TimerTheme> All =
    [
        // ── Cards ────────────────────────────────────────────────────────────
        new("studio", "Studio", "The default: a graphite card, colour only for the state.", FaceLayout.Card, "graphite"),
        new("midnight", "Midnight", "Blue-black with an indigo button and a glow from above.", FaceLayout.Card, "midnight"),
        new("paper", "Paper", "Warm paper, ink-black serif numerals.", FaceLayout.Card, "paper",
            Digits: ThemeFont.InstrumentSerif, DigitWeight: Regular, DigitSize: 56, DigitSpacing: -0.5),
        new("snow", "Snow", "Crisp white and black.", FaceLayout.Card, "snow", DigitWeight: Regular, DigitSpacing: -2),
        new("aurora", "Aurora", "Navy lit violet, pink in focus, teal on a break.", FaceLayout.Card, "aurora", DigitWeight: ExtraLight),
        new("prism", "Prism", "A violet-to-coral sweep with bold white numerals.", FaceLayout.Card, "prism", DigitWeight: Medium, DigitSize: 46),
        new("ember", "Ember", "Warm black with a red glow in the corner.", FaceLayout.Card, "ember"),
        new("glass", "Glass", "Smoked glass: your wallpaper shows through a little.", FaceLayout.Card, "glass", DigitWeight: ExtraLight),
        new("rose-pine", "Rosé Pine", "Soho-at-night purples, serif italic numerals.", FaceLayout.Card, "rose-pine",
            Digits: ThemeFont.InstrumentSerif, DigitWeight: Regular, DigitItalic: true, DigitSize: 56, DigitSpacing: 0),
        new("nord", "Nord", "Arctic blue-greys.", FaceLayout.Card, "nord"),
        new("catppuccin", "Catppuccin", "Soft pastels on deep blue (Mocha).", FaceLayout.Card, "mocha"),

        // ── Capsules ─────────────────────────────────────────────────────────
        new("island", "Island", "A black pill: the time and one button, ringed by the progress.", FaceLayout.Capsule, "obsidian", DigitWeight: Medium),
        new("pebble", "Pebble", "A white pill.", FaceLayout.Capsule, "snow", DigitWeight: Medium),
        new("latte", "Latte", "A cream pill in Catppuccin Latte.", FaceLayout.Capsule, "latte", DigitWeight: Medium),
        new("tokyo-night", "Tokyo Night", "A night-blue pill, mono numerals.", FaceLayout.Capsule, "tokyo", Digits: ThemeFont.JetBrainsMono, DigitWeight: Regular, DigitSpacing: -0.5),

        // ── Rings ────────────────────────────────────────────────────────────
        new("halo", "Halo", "The time inside a ring that fills in the state's colour.", FaceLayout.Ring, "graphite", DigitWeight: ExtraLight),
        new("loop", "Loop", "Just the ring and the time, floating on your desktop.", FaceLayout.Ring, "ink", DigitWeight: Light),
        new("dial", "Dial", "Off-white, sixty ticks, an orange hand: a desk clock.", FaceLayout.Ring, "braun", DigitWeight: Light, Ring: RingStyle.Ticks),
        new("orbit", "Orbit", "Dots around the time, indigo on blue-black.", FaceLayout.Ring, "midnight", DigitWeight: ExtraLight, Ring: RingStyle.Dots),
        new("dawn", "Dawn", "Rosé Pine Dawn: ticks and serif numerals on cream.", FaceLayout.Ring, "dawn",
            Digits: ThemeFont.InstrumentSerif, DigitWeight: Regular, DigitSize: 44, DigitSpacing: 0, Ring: RingStyle.Ticks),
        new("dracula", "Dracula", "A pink ring on Dracula's grey-violet.", FaceLayout.Ring, "dracula", DigitWeight: Light),

        // ── Floating ─────────────────────────────────────────────────────────
        new("serif", "Serif", "Large italic serif numerals right on the desktop.", FaceLayout.Float, "ink",
            Digits: ThemeFont.InstrumentSerif, DigitWeight: Regular, DigitItalic: true, DigitSize: 96, DigitSpacing: 0),
        new("pixel", "Pixel", "Red dot-matrix numerals, like a phone's glyph screen.", FaceLayout.Float, "redline",
            Digits: ThemeFont.GeistPixel, DigitWeight: Regular, DigitSize: 78, DigitSpacing: 1, Labels: ThemeFont.GeistMono, Case: LabelCase.Upper),
        new("hairline", "Hairline", "The thinnest numerals, white on the desktop.", FaceLayout.Float, "ink", DigitWeight: Thin, DigitSize: 90, DigitSpacing: -2),
        new("poster", "Poster", "Tall bold numerals, caps above.", FaceLayout.Float, "ink",
            Digits: ThemeFont.BigShoulders, DigitWeight: Bold, DigitSize: 104, DigitSpacing: 0, Case: LabelCase.Upper),
        new("neon", "Neon", "Thin white tubes with a magenta glow.", FaceLayout.Float, "synth", DigitWeight: ExtraLight, DigitSize: 88, DigitSpacing: -1),

        // ── Bars ─────────────────────────────────────────────────────────────
        new("line", "Line", "A slim graphite bar that fills as you go.", FaceLayout.Strip, "graphite", DigitWeight: Medium),
        new("frost", "Frost", "A slim frosted bar.", FaceLayout.Strip, "mist", DigitWeight: Medium),
        new("gruvbox", "Gruvbox", "A slim bar in Gruvbox's warm retro tones, mono throughout.", FaceLayout.Strip, "gruvbox",
            Digits: ThemeFont.JetBrainsMono, DigitWeight: Bold, DigitSpacing: -0.5, Labels: ThemeFont.JetBrainsMono, Mono: ThemeFont.JetBrainsMono, Case: LabelCase.Lower),

        // ── Blocks ───────────────────────────────────────────────────────────
        new("signal", "Signal", "The whole block turns ember in focus, green on a break, graphite when held.", FaceLayout.Blocks, "signal",
            Digits: ThemeFont.Bricolage, DigitWeight: Bold, DigitSpacing: -2),
        new("sunflower", "Sunflower", "Sunflower yellow, black numerals.", FaceLayout.Blocks, "sunflower",
            Digits: ThemeFont.Bricolage, DigitWeight: Bold, DigitSpacing: -2),
        new("mint", "Mint", "Mint green, deep green numerals.", FaceLayout.Blocks, "mint", DigitWeight: SemiBold, DigitSpacing: -2.5),
        new("field", "Field", "Grey hardware, an orange key, lowercase mono.", FaceLayout.Blocks, "field",
            Digits: ThemeFont.DMMono, DigitWeight: Regular, DigitSpacing: -2, Labels: ThemeFont.DMMono, Mono: ThemeFont.DMMono, Case: LabelCase.Lower, Radius: 10),

        // ── Terminal ─────────────────────────────────────────────────────────
        new("shell", "Shell", "A prompt, the time and an ASCII progress bar.", FaceLayout.Terminal, "graphite",
            Digits: ThemeFont.JetBrainsMono, DigitWeight: Regular, Labels: ThemeFont.JetBrainsMono, Mono: ThemeFont.JetBrainsMono, Case: LabelCase.Lower),
        new("phosphor", "Phosphor", "Green phosphor that glows.", FaceLayout.Terminal, "phosphor",
            Digits: ThemeFont.JetBrainsMono, DigitWeight: Regular, Labels: ThemeFont.JetBrainsMono, Mono: ThemeFont.JetBrainsMono, Case: LabelCase.Lower),
        new("amber", "Amber", "An amber screen from the eighties.", FaceLayout.Terminal, "amber",
            Digits: ThemeFont.DMMono, DigitWeight: Regular, Labels: ThemeFont.DMMono, Mono: ThemeFont.DMMono, Case: LabelCase.Lower),

        // ── The originals ────────────────────────────────────────────────────
        new("classic", "Classic", "The original YAPA: big digits and a column of buttons. Dressed by looks, not palettes.", FaceLayout.Classic, ""),
        new("motivational", "Motivational", "The timer with a quote under it.", FaceLayout.Motivational, ""),
    ];

    public static TimerTheme Studio => All[0];

    /// <summary>The theme a stored value names: by key, display name or the old stored names; Studio if none.</summary>
    public static TimerTheme Find(string? stored) => TryFind(stored) ?? Studio;

    public static TimerTheme? TryFind(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return All.FirstOrDefault(t => string.Equals(t.Stored, v, StringComparison.OrdinalIgnoreCase)
                                       || string.Equals(t.Key, v, StringComparison.OrdinalIgnoreCase)
                                       || string.Equals(t.Name, v, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The next theme in the gallery's order (or the previous one), wrapping round.</summary>
    public static TimerTheme Next(TimerTheme current, int step = 1)
    {
        var i = IndexOf(current);
        var n = All.Count;
        return All[((i + step) % n + n) % n];
    }

    private static int IndexOf(TimerTheme theme)
    {
        for (var i = 0; i < All.Count; i++) if (All[i].Key == theme.Key) return i;
        return 0;
    }

    public static string LayoutName(FaceLayout layout) => layout switch
    {
        FaceLayout.Card => "Cards",
        FaceLayout.Capsule => "Capsules",
        FaceLayout.Ring => "Rings",
        FaceLayout.Float => "Floating",
        FaceLayout.Strip => "Bars",
        FaceLayout.Blocks => "Blocks",
        FaceLayout.Terminal => "Terminal",
        _ => "The originals",
    };
}
