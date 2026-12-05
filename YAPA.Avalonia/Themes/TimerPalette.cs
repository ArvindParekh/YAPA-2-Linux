using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;

namespace YAPA.Avalonia.Themes;

/// <summary>
/// The colours of a timer theme, apart from its layout and type: a theme names one, and the user
/// can put any other on it ("Ring in Nord"). Every face draws only from these, so a palette is
/// all it takes for any layout to change colour.
/// </summary>
/// <param name="Light">Dark text on a light surface: shadows are softer, hover tints darken.</param>
/// <param name="Glow">The digits glow in the state's colour (neon, phosphor).</param>
/// <param name="FollowsState">The surface itself is the state's colour (Signal): ember in focus, mint on a break.</param>
public sealed record TimerPalette(
    string Key, string Name, bool Light,
    Color SurfaceTop, Color SurfaceBottom, Color BorderTop, Color BorderBottom,
    Color Text1, Color Text2, Color Text3, Color Track,
    Color Button, Color ButtonHover, Color ButtonText,
    Color Focus, Color Rest, Color Hold, Color Idle,
    bool Glow = false, bool FollowsState = false)
{
    /// <summary>Paints the surface itself, when two stops aren't enough (Prism's sweep).</summary>
    public Func<IBrush>? CustomSurface { get; init; }

    /// <summary>A soft light laid over the surface: a radial glow from one corner.</summary>
    public Func<IBrush>? Sheen { get; init; }

    /// <summary>Behind floating digits (no plate): what keeps them readable on any wallpaper.</summary>
    public Color FloatShadow { get; init; } = Color.FromArgb(0x99, 0, 0, 0);

    /// <summary>
    /// Meant for digits on the desktop: a Ring wearing it draws no plate either. (A Card still does:
    /// the surface colours are there for it.)
    /// </summary>
    public bool Bare { get; init; }

    /// <summary>Off the record: nothing is being kept.</summary>
    public Color Quiet { get; init; } = Color.Parse("#FF9B8AFB");

    /// <summary>The surface as the state paints it, for palettes whose surface follows the state.</summary>
    public (Color Top, Color Bottom) StateSurface(TimerState state) => state switch
    {
        TimerState.Focus => (Focus, Shade(Focus, 0.9)),
        TimerState.Rest => (Rest, Shade(Rest, 0.9)),
        TimerState.Hold => (Hold, Shade(Hold, 0.9)),
        _ => (SurfaceTop, SurfaceBottom),
    };

    public Color StateColor(TimerState state) => state switch
    {
        TimerState.Focus => Focus,
        TimerState.Rest => Rest,
        TimerState.Hold => Hold,
        TimerState.Quiet => Quiet,
        _ => Idle,
    };

    private static Color Shade(Color c, double f) => Color.FromArgb(c.A, (byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
}

/// <summary>What the timer is doing, as far as colour goes.</summary>
public enum TimerState { Idle, Focus, Rest, Hold, Quiet }

public static class TimerPalettes
{
    private static Color C(string hex) => Color.Parse(hex);

    private static IBrush Radial(string center, double radius, string color) => new RadialGradientBrush
    {
        Center = RelativePoint.Parse(center),
        GradientOrigin = RelativePoint.Parse(center),
        RadiusX = new RelativeScalar(radius, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(radius * 1.6, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse(color), 0), new GradientStop(Colors.Transparent, 1) },
    };

    private static IBrush Sweep(params (string Color, double Offset)[] stops)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        };
        foreach (var (color, offset) in stops) brush.GradientStops.Add(new GradientStop(Color.Parse(color), offset));
        return brush;
    }

    // Dark palettes share one set of hairlines: a little white at the top edge, less at the bottom.
    private static readonly Color DarkEdgeTop = Color.Parse("#26FFFFFF");
    private static readonly Color DarkEdgeBottom = Color.Parse("#0DFFFFFF");

    public static readonly IReadOnlyList<TimerPalette> All =
    [
        // ── Neutral darks ────────────────────────────────────────────────────
        // The Studio card: a zinc scale, colour only for the state.
        new("graphite", "Graphite", false, C("#FF1A1A1E"), C("#FF111114"), DarkEdgeTop, DarkEdgeBottom,
            C("#FFEDEDEF"), C("#FFA1A1AA"), C("#FF71717A"), C("#14FFFFFF"),
            C("#FFEDEDEF"), C("#FFFFFFFF"), C("#FF09090B"),
            C("#FFFF6A3D"), C("#FF34D3A0"), C("#FFF5B544"), C("#FF71717A")),

        // Deep blue-black with an indigo key: the issue-tracker look.
        new("midnight", "Midnight", false, C("#FF1A1B24"), C("#FF101117"), C("#29FFFFFF"), C("#0AFFFFFF"),
            C("#FFF7F8F8"), C("#FFB4BCD0"), C("#FF7C8293"), C("#16FFFFFF"),
            C("#FF5E6AD2"), C("#FF6E79E0"), C("#FFFFFFFF"),
            C("#FF8B92FF"), C("#FF4CB782"), C("#FFF2C94C"), C("#FF7C8293"))
        { Sheen = () => Radial("50%,0%", 0.75, "#265E6AD2") },

        // True black, white type, one accent per state: an OLED screen.
        new("obsidian", "Obsidian", false, C("#FF0B0B0B"), C("#FF000000"), C("#24FFFFFF"), C("#12FFFFFF"),
            C("#FFFFFFFF"), C("#FFA3A3A3"), C("#FF6B6B6B"), C("#1CFFFFFF"),
            C("#FFFFFFFF"), C("#FFE5E5E5"), C("#FF000000"),
            C("#FFFAFAFA"), C("#FF3DD68C"), C("#FFFFB224"), C("#FF5C5C5C")),

        // Warm black with a red glow in the corner.
        new("ember", "Ember", false, C("#FF1D1517"), C("#FF0F0B0C"), C("#29FFFFFF"), C("#0AFFFFFF"),
            C("#FFF4F4F5"), C("#FFBBA9AC"), C("#FF85747A"), C("#16FFFFFF"),
            C("#FFEC4848"), C("#FFFF5E5E"), C("#FFFFFFFF"),
            C("#FFFF6363"), C("#FF59D499"), C("#FFFFC531"), C("#FF85747A"))
        { Sheen = () => Radial("0%,0%", 0.9, "#38FF5A5A") },

        // Navy lit violet from above and teal from below.
        new("aurora", "Aurora", false, C("#FF0F1430"), C("#FF0A1A24"), C("#30FFFFFF"), C("#0DFFFFFF"),
            C("#FFF2F4FF"), C("#FFAFB8DB"), C("#FF7A84AD"), C("#1AFFFFFF"),
            C("#FFFFFFFF"), C("#FFEEF0FF"), C("#FF0B1020"),
            C("#FFFF7AB6"), C("#FF5EEAD4"), C("#FFFCD34D"), C("#FF7A84AD"))
        { Sheen = () => Radial("15%,0%", 0.95, "#667A5CFA") },

        // Smoked glass: the wallpaper shows through a little.
        new("glass", "Glass", false, C("#C71C1C22"), C("#BA121218"), C("#38FFFFFF"), C("#12FFFFFF"),
            C("#FFF4F4F5"), C("#FFB4B4BC"), C("#FF85858F"), C("#1AFFFFFF"),
            C("#FFF4F4F5"), C("#FFFFFFFF"), C("#FF09090B"),
            C("#FFFF7A59"), C("#FF3DDBA8"), C("#FFF7C04A"), C("#FF85858F")),

        // ── Colour ───────────────────────────────────────────────────────────
        // A gradient sweep, violet to pink to coral.
        new("prism", "Prism", false, C("#FF635BFF"), C("#FFFF7A59"), C("#4DFFFFFF"), C("#1AFFFFFF"),
            C("#FFFFFFFF"), C("#F2FFFFFF"), C("#D1FFFFFF"), C("#38FFFFFF"),
            C("#FFFFFFFF"), C("#FFF4F2FF"), C("#FF3B2BBF"),
            C("#FFFFFFFF"), C("#FFD9FFF1"), C("#FFFFF2BF"), C("#CCFFFFFF"))
        { CustomSurface = () => Sweep(("#FF635BFF", 0), ("#FFA35BEB", 0.42), ("#FFF2557F", 0.78), ("#FFFF7A59", 1)) },

        // Neon on a purple night: magenta, cyan, a glow.
        new("synth", "Synthwave", false, C("#FF26103B"), C("#FF140A22"), C("#55FF2BD6"), C("#2200F0FF"),
            C("#FFFFFFFF"), C("#FFE3B8FF"), C("#FFA27BC7"), C("#26FFFFFF"),
            C("#FFFF2BD6"), C("#FFFF55DF"), C("#FFFFFFFF"),
            C("#FFFF2BD6"), C("#FF00F0FF"), C("#FFFFD319"), C("#FFA27BC7"), Glow: true)
        { Sheen = () => Radial("50%,100%", 0.9, "#40FF2BD6"), FloatShadow = Color.Parse("#AA1A0230") },

        // The surface is the state: ember while focusing, green on a break, graphite when held. Deep
        // enough for white type on each (the brighter versions failed the contrast test).
        new("signal", "Signal", false, C("#FF2A2A2F"), C("#FF1D1D21"), C("#33FFFFFF"), C("#0DFFFFFF"),
            C("#FFFFFFFF"), C("#F2FFFFFF"), C("#D9FFFFFF"), C("#33000000"),
            C("#FFFFFFFF"), C("#FFF2F2F2"), C("#FF111111"),
            C("#FFD63F1C"), C("#FF0A855A"), C("#FF45454D"), C("#FF2A2A2F"), FollowsState: true),

        // Mint green, deep green numerals (white on mint is under 2:1).
        new("mint", "Mint", true, C("#FF2EDBA0"), C("#FF16C98B"), C("#40FFFFFF"), C("#1A003320"),
            C("#FF052A1B"), C("#FF0B3F2A"), C("#FF1D5C42"), C("#2B003320"),
            C("#FF052A1B"), C("#FF0E3D2A"), C("#FF2EDBA0"),
            C("#FF052A1B"), C("#FF0B5A3C"), C("#FF6B4A00"), C("#FF1D5C42")),

        // Sunflower yellow, black numerals.
        new("sunflower", "Sunflower", true, C("#FFFFD84D"), C("#FFFFCB2B"), C("#33000000"), C("#1A000000"),
            C("#FF141414"), C("#FF3F3510"), C("#FF6E5C17"), C("#24000000"),
            C("#FF141414"), C("#FF2B2B2B"), C("#FFFFD84D"),
            C("#FFD9480F"), C("#FF2B8A3E"), C("#FF141414"), C("#FF6E5C17")),

        // ── Lights ───────────────────────────────────────────────────────────
        // Warm paper and ink, a terracotta accent.
        new("paper", "Paper", true, C("#FFFDFCF9"), C("#FFF6F4EE"), C("#FFE6E1D6"), C("#FFD9D3C7"),
            C("#FF23211D"), C("#FF67625A"), C("#FF9C968B"), C("#14000000"),
            C("#FF23211D"), C("#FF3A3731"), C("#FFFDFCF9"),
            C("#FFD9573F"), C("#FF4D7C2A"), C("#FFC98A1B"), C("#FFA8A196")),

        // Crisp white and black.
        new("snow", "Snow", true, C("#FFFFFFFF"), C("#FFFAFAFA"), C("#FFEBEBEB"), C("#FFE0E0E0"),
            C("#FF0A0A0A"), C("#FF5C5C5C"), C("#FF8F8F8F"), C("#12000000"),
            C("#FF0A0A0A"), C("#FF262626"), C("#FFFFFFFF"),
            C("#FFFF3B30"), C("#FF30B158"), C("#FFFF9500"), C("#FFA3A3A3")),

        // Frosted, cool, slightly see-through.
        new("mist", "Mist", true, C("#EBF4F7FA"), C("#E0E6ECF2"), C("#B3FFFFFF"), C("#40FFFFFF"),
            C("#FF0F172A"), C("#FF475569"), C("#FF64748B"), C("#1A0F172A"),
            C("#FF0F172A"), C("#FF1E293B"), C("#FFFFFFFF"),
            C("#FFF43F5E"), C("#FF10B981"), C("#FFF59E0B"), C("#FF94A3B8")),

        // Off-white plastic and a signal-orange hand: a desk clock from 1970s Germany.
        new("braun", "Braun", true, C("#FFF5F3ED"), C("#FFECE9E1"), C("#FFDAD6CC"), C("#FFCCC8BD"),
            C("#FF1C1C1C"), C("#FF57554F"), C("#FF8E8B84"), C("#1C1C1C1C"),
            C("#FF1C1C1C"), C("#FF333333"), C("#FFF5F3ED"),
            C("#FFF26B21"), C("#FF3B8F5A"), C("#FFE8A90C"), C("#FFA09D96")),

        // Grey hardware with an orange key, lowercase and mono.
        new("field", "Field", true, C("#FFE6E5E1"), C("#FFD6D5D0"), C("#FFBDBCB6"), C("#FFA9A8A2"),
            C("#FF1A1A1A"), C("#FF4A4A48"), C("#FF7A7A76"), C("#1F000000"),
            C("#FFFF5A1F"), C("#FFFF6E3A"), C("#FFFFFFFF"),
            C("#FFFF5A1F"), C("#FF2F7D4F"), C("#FFDB9C00"), C("#FF8A8A86")),

        // ── Editor palettes (the open-source ones people already know) ──────
        new("nord", "Nord", false, C("#FF3B4252"), C("#FF2E3440"), C("#24ECEFF4"), C("#0AECEFF4"),
            C("#FFECEFF4"), C("#FFD8DEE9"), C("#FF8C9AB4"), C("#1FECEFF4"),
            C("#FF88C0D0"), C("#FF8FBCBB"), C("#FF2E3440"),
            C("#FFBF616A"), C("#FFA3BE8C"), C("#FFEBCB8B"), C("#FF8C9AB4")) { Quiet = Color.Parse("#FFB48EAD") },

        new("mocha", "Catppuccin Mocha", false, C("#FF1E1E2E"), C("#FF181825"), C("#26CDD6F4"), C("#0ACDD6F4"),
            C("#FFCDD6F4"), C("#FFBAC2DE"), C("#FF7F849C"), C("#1FCDD6F4"),
            C("#FFCBA6F7"), C("#FFD6B8FA"), C("#FF1E1E2E"),
            C("#FFF38BA8"), C("#FFA6E3A1"), C("#FFF9E2AF"), C("#FF7F849C")) { Quiet = Color.Parse("#FFB4BEFE") },

        new("latte", "Catppuccin Latte", true, C("#FFEFF1F5"), C("#FFE6E9EF"), C("#FFCCD0DA"), C("#FFBCC0CC"),
            C("#FF4C4F69"), C("#FF5C5F77"), C("#FF8C8FA1"), C("#1A4C4F69"),
            C("#FF8839EF"), C("#FF9A55F2"), C("#FFEFF1F5"),
            C("#FFD20F39"), C("#FF40A02B"), C("#FFDF8E1D"), C("#FF9CA0B0")) { Quiet = Color.Parse("#FF7287FD") },

        new("rose-pine", "Rosé Pine", false, C("#FF1F1D2E"), C("#FF191724"), C("#26E0DEF4"), C("#0AE0DEF4"),
            C("#FFE0DEF4"), C("#FF908CAA"), C("#FF6E6A86"), C("#1FE0DEF4"),
            C("#FFC4A7E7"), C("#FFD1BBEC"), C("#FF191724"),
            C("#FFEB6F92"), C("#FF9CCFD8"), C("#FFF6C177"), C("#FF6E6A86")) { Quiet = Color.Parse("#FFC4A7E7") },

        new("dawn", "Rosé Pine Dawn", true, C("#FFFFFAF3"), C("#FFFAF4ED"), C("#FFDFDAD9"), C("#FFCECACD"),
            C("#FF575279"), C("#FF797593"), C("#FF9893A5"), C("#1A575279"),
            C("#FF907AA9"), C("#FF9F8BB6"), C("#FFFFFAF3"),
            C("#FFB4637A"), C("#FF56949F"), C("#FFEA9D34"), C("#FF9893A5")) { Quiet = Color.Parse("#FF907AA9") },

        new("tokyo", "Tokyo Night", false, C("#FF1F2335"), C("#FF1A1B26"), C("#26C0CAF5"), C("#0AC0CAF5"),
            C("#FFC0CAF5"), C("#FFA9B1D6"), C("#FF737AA2"), C("#1FC0CAF5"),
            C("#FF7AA2F7"), C("#FF8DB0F8"), C("#FF1A1B26"),
            C("#FFF7768E"), C("#FF9ECE6A"), C("#FFE0AF68"), C("#FF737AA2")) { Quiet = Color.Parse("#FFBB9AF7") },

        new("gruvbox", "Gruvbox", false, C("#FF32302F"), C("#FF282828"), C("#26EBDBB2"), C("#0AEBDBB2"),
            C("#FFEBDBB2"), C("#FFD5C4A1"), C("#FFA89984"), C("#1FEBDBB2"),
            C("#FFFABD2F"), C("#FFFBC84F"), C("#FF282828"),
            C("#FFFB4934"), C("#FFB8BB26"), C("#FFFE8019"), C("#FF928374")) { Quiet = Color.Parse("#FFD3869B") },

        new("dracula", "Dracula", false, C("#FF2E303E"), C("#FF282A36"), C("#2EF8F8F2"), C("#0AF8F8F2"),
            C("#FFF8F8F2"), C("#FFC9CBDB"), C("#FF7D8BC0"), C("#1FF8F8F2"),
            C("#FFBD93F9"), C("#FFCAA6FA"), C("#FF282A36"),
            C("#FFFF79C6"), C("#FF50FA7B"), C("#FFF1FA8C"), C("#FF7D8BC0")) { Quiet = Color.Parse("#FF8BE9FD") },

        // ── Screens ──────────────────────────────────────────────────────────
        new("phosphor", "Phosphor", false, C("#FF07130C"), C("#FF030A06"), C("#2E39FF88"), C("#0D39FF88"),
            C("#FF4DFF9A"), C("#FF36C979"), C("#FF237A4B"), C("#1C39FF88"),
            C("#FF39FF88"), C("#FF6BFFA6"), C("#FF03140A"),
            C("#FF4DFF9A"), C("#FF7DF9FF"), C("#FFFFD166"), C("#FF237A4B"), Glow: true)
        { FloatShadow = Color.Parse("#AA001A0A") },

        new("amber", "Amber", false, C("#FF150E03"), C("#FF0B0702"), C("#2EFFB000"), C("#0DFFB000"),
            C("#FFFFB000"), C("#FFCC8D00"), C("#FF7F5800"), C("#1CFFB000"),
            C("#FFFFB000"), C("#FFFFC233"), C("#FF150E03"),
            C("#FFFFB000"), C("#FFFFD98A"), C("#FFFF7A00"), C("#FF7F5800"), Glow: true)
        { FloatShadow = Color.Parse("#AA1A0E00") },

        // ── For floating digits (no plate; the surface is never drawn) ──────
        new("ink", "Ink", false, C("#FF16161A"), C("#FF0E0E11"), DarkEdgeTop, DarkEdgeBottom,
            C("#FFFFFFFF"), C("#E6FFFFFF"), C("#B3FFFFFF"), C("#40FFFFFF"),
            C("#33FFFFFF"), C("#4DFFFFFF"), C("#FFFFFFFF"),
            C("#FFFF7A59"), C("#FF4BE0B0"), C("#FFF7C04A"), C("#B3FFFFFF")) { Bare = true },

        new("redline", "Redline", false, C("#FF1A1213"), C("#FF0F0A0B"), DarkEdgeTop, DarkEdgeBottom,
            C("#FFFF3B30"), C("#E6FF3B30"), C("#B3FF3B30"), C("#40FF3B30"),
            C("#33FF3B30"), C("#4DFF3B30"), C("#FFFF3B30"),
            C("#FFFF3B30"), C("#FF34D399"), C("#FFF5B544"), C("#B3FF3B30")) { Bare = true },
    ];

    public static TimerPalette Default => All[0];

    public static TimerPalette? Find(string? key)
        => string.IsNullOrWhiteSpace(key) ? null
            : All.FirstOrDefault(p => string.Equals(p.Key, key.Trim(), StringComparison.OrdinalIgnoreCase)
                                      || string.Equals(p.Name, key.Trim(), StringComparison.OrdinalIgnoreCase));
}
