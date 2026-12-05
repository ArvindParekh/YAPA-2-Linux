using System.ComponentModel;
using YAPA.Avalonia.Themes;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Specifics;

/// <summary>Which timer theme is on, and the palette the user has put on it (if not its own).</summary>
public sealed class AvaloniaThemeSettings : IPluginSettings, INotifyPropertyChanged
{
    private readonly ISettingsForComponent _s;

    public AvaloniaThemeSettings(ISettings settings)
    {
        _s = settings.GetSettingsForComponent("ThemeManager");
        // Before the redesign the classic timer was the default, and profiles from then hold it
        // as their choice whether or not anyone chose it. Moved to Studio once; a theme picked
        // since (which records the flag too) sticks. Nothing is written for a profile with no
        // stored theme, so a settings file that failed to load is never saved over at launch.
        var stored = _s.Get(nameof(ActiveTheme), "");
        if (stored.Length > 0 && !_s.Get(StudioIntroduced, false))
        {
            if (stored == TimerThemes.ClassicStored)
                _s.Update(nameof(ActiveTheme), TimerThemes.StudioStored);
            _s.Update(StudioIntroduced, true);
        }
    }

    private const string StudioIntroduced = "StudioIntroduced";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The stored name of the theme (<see cref="TimerTheme.Stored"/>).</summary>
    public string ActiveTheme
    {
        get => _s.Get(nameof(ActiveTheme), TimerThemes.StudioStored);
        set
        {
            if (value == ActiveTheme) return;
            _s.Update(nameof(ActiveTheme), value);
            _s.Update(StudioIntroduced, true);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActiveTheme)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Theme)));
        }
    }

    public TimerTheme Theme
    {
        get => TimerThemes.Find(ActiveTheme);
        set => ActiveTheme = value.Stored;
    }

    /// <summary>A palette put on whatever theme is on; "" for each theme's own.</summary>
    public string Palette
    {
        get => _s.Get(nameof(Palette), "");
        set
        {
            value = TimerPalettes.Find(value)?.Key ?? "";
            if (value == Palette) return;
            _s.Update(nameof(Palette), value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Palette)));
        }
    }

    /// <summary>The palette the timer wears: the user's choice, else the theme's own.</summary>
    public TimerPalette EffectivePalette => TimerPalettes.Find(Palette) ?? Theme.DefaultPalette;

    /// <summary>Picks a theme as it was designed: its own palette, not one put on the last.</summary>
    public void Choose(TimerTheme theme)
    {
        Palette = "";
        Theme = theme;
    }

    public void ResetToDefaults()
    {
        ActiveTheme = TimerThemes.StudioStored;
        Palette = "";
    }

    public void DeferChanges() => _s.DeferChanges();
}
