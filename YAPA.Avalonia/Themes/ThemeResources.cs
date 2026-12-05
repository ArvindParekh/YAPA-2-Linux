using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace YAPA.Avalonia.Themes;

/// <summary>
/// Turns a theme and a palette into the resources a face draws from (<c>{DynamicResource TText1}</c>
/// and so on). Set on the face's host, so swapping theme or palette is one dictionary, no new window.
/// </summary>
public static class ThemeResources
{
    /// <summary>A layout's own digit size, corner radius and digit tracking, for themes that don't set them.</summary>
    public static (double DigitSize, double Radius, double Spacing) LayoutDefaults(FaceLayout layout) => layout switch
    {
        FaceLayout.Capsule => (24, 28, -0.5),
        FaceLayout.Ring => (38, 28, -1),
        FaceLayout.Float => (84, 0, -1.5),
        FaceLayout.Strip => (20, 13, -0.3),
        FaceLayout.Blocks => (60, 24, -2),
        FaceLayout.Terminal => (40, 10, -1),
        _ => (48, 18, -1.5),
    };

    public static ResourceDictionary Build(TimerTheme theme, TimerPalette palette)
    {
        var (size, radius, spacing) = LayoutDefaults(theme.Layout);
        var light = palette.Light;
        var d = new ResourceDictionary
        {
            ["TText1"] = Brush(palette.Text1),
            ["TText2"] = Brush(palette.Text2),
            ["TText3"] = Brush(palette.Text3),
            ["TTrack"] = Brush(palette.Track),
            ["TButton"] = Brush(palette.Button),
            ["TButtonHover"] = Brush(palette.ButtonHover),
            ["TButtonText"] = Brush(palette.ButtonText),
            ["THold"] = Brush(palette.Hold),
            // Icon buttons tint on hover: darker on light surfaces, lighter on dark ones.
            ["THover"] = Brush(light ? Color.FromArgb(0x14, 0, 0, 0) : Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF)),
            ["TBorder"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(palette.BorderTop, 0), new GradientStop(palette.BorderBottom, 1) },
            },
            ["TSheen"] = palette.Sheen?.Invoke() ?? Brushes.Transparent,
            ["TShadow"] = BoxShadows.Parse(light
                ? "0 12 28 -10 #48000000, 0 1 3 0 #22000000"
                : "0 14 32 -10 #C0000000, 0 2 6 0 #50000000"),
            ["TRadius"] = new CornerRadius(theme.Radius >= 0 ? theme.Radius : radius),
            ["TDigitFont"] = Font(theme.Digits),
            ["TDigitWeight"] = theme.DigitWeight,
            ["TDigitStyle"] = theme.DigitItalic ? FontStyle.Italic : FontStyle.Normal,
            ["TDigitSize"] = theme.DigitSize > 0 ? theme.DigitSize : size,
            ["TDigitSpacing"] = double.IsNaN(theme.DigitSpacing) ? spacing : theme.DigitSpacing,
            ["TLabelFont"] = Font(theme.Labels),
            ["TMonoFont"] = Font(theme.Mono),
        };
        return d;
    }

    public static FontFamily Font(ThemeFont font)
    {
        var key = font switch
        {
            ThemeFont.Inter => "TimerFont",
            ThemeFont.GeistMono => "MonoFont",
            ThemeFont.InstrumentSerif => "SerifFont",
            ThemeFont.GeistPixel => "PixelFont",
            ThemeFont.JetBrainsMono => "JetBrainsFont",
            ThemeFont.BigShoulders => "PosterFont",
            ThemeFont.Bricolage => "GrotesqueFont",
            ThemeFont.DMMono => "DMMonoFont",
            _ => "UiFont",
        };
        return Application.Current?.TryFindResource(key, out var f) == true && f is FontFamily family
            ? family
            : FontFamily.Default;
    }

    private static IBrush Brush(Color c) => new SolidColorBrush(c);
}
