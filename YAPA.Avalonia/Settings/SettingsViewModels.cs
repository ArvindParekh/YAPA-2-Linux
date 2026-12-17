using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using YAPA.Avalonia.Platform;
using YAPA.Avalonia.Services;
using YAPA.Avalonia.Specifics;
using YAPA.Shared.Common;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Settings;

/// <summary>
/// Settings pages read and write the settings objects directly, and every
/// change applies at once; there is no Save. Each page exposes Reset to put
/// its own values back to defaults.
/// </summary>
public abstract class SettingsPageViewModel : ObservableObject
{
    public abstract string Title { get; }

    /// <summary>One line under the title: what the page is for.</summary>
    public abstract string Subtitle { get; }

    public abstract SettingsPage Page { get; }
    public virtual bool CanReset => true;

    public global::Avalonia.Media.Geometry Icon => SettingsIcons.For(Page);

    public void Reset()
    {
        ResetToDefaults();
        OnPropertyChanged(string.Empty); // everything on the page may have changed
    }

    protected abstract void ResetToDefaults();

    /// <summary>Re-reads every value; they may have been changed from outside the page.</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);

    protected void Changed([CallerMemberName] string? name = null) => OnPropertyChanged(name);
}

public sealed class TimerPageViewModel(PomodoroEngineSettings s, GeneralSettings g) : SettingsPageViewModel
{
    public override string Title => "Timer";
    public override string Subtitle => "How long you work and rest, and what happens in between.";
    public override SettingsPage Page => SettingsPage.Timer;

    /// <summary>"One cycle · 3 h 50 min of which 3 h 20 min focused".</summary>
    public string CycleSummary
    {
        get
        {
            var count = Math.Max(1, s.PomodorosBeforeLongBreak);
            var work = s.WorkTime / 60 * count;
            var total = work + s.BreakTime / 60 * (count - 1) + s.LongBreakTime / 60;
            return $"One cycle takes {Duration(total)}: {count} × {s.WorkTime / 60} min of focus, then the long break";
        }
    }

    private static string Duration(int minutes) => minutes < 60 ? $"{minutes} min" : minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";

    public double StripWork => s.WorkTime / 60.0;
    public double StripShortBreak => s.BreakTime / 60.0;
    public double StripLongBreak => s.LongBreakTime / 60.0;
    public int StripCount => Math.Max(1, s.PomodorosBeforeLongBreak);

    public decimal? DailyGoal { get => g.DailyGoal; set { if (value is { } v) { g.DailyGoal = (int)v; Changed(); } } }
    public bool ShowGoalForecast { get => g.ShowGoalForecast; set { g.ShowGoalForecast = value; Changed(); } }

    // NumericUpDown binds to decimal?; a cleared box comes through as null and is ignored.
    public decimal? WorkMinutes { get => s.WorkTime / 60; set { if (value is { } v) { s.WorkTime = (int)v * 60; Changed(); Shape(); } } }
    public decimal? BreakMinutes { get => s.BreakTime / 60; set { if (value is { } v) { s.BreakTime = (int)v * 60; Changed(); Shape(); } } }
    public decimal? LongBreakMinutes { get => s.LongBreakTime / 60; set { if (value is { } v) { s.LongBreakTime = (int)v * 60; Changed(); Shape(); } } }
    public decimal? PomodorosBeforeLongBreak { get => s.PomodorosBeforeLongBreak; set { if (value is { } v) { s.PomodorosBeforeLongBreak = (int)v; Changed(); Shape(); } } }

    /// <summary>The cycle strip and its line follow every length.</summary>
    private void Shape()
    {
        Changed(nameof(CycleSummary));
        Changed(nameof(StripWork));
        Changed(nameof(StripShortBreak));
        Changed(nameof(StripLongBreak));
        Changed(nameof(StripCount));
    }

    public bool AutoStartBreak { get => s.AutoStartBreak; set { s.AutoStartBreak = value; Changed(); } }
    public bool AutoStartWork { get => s.AutoStartWork; set { s.AutoStartWork = value; Changed(); } }
    public bool CountBackwards { get => s.CountBackwards; set { s.CountBackwards = value; Changed(); } }

    public IReadOnlyList<string> CounterOptions { get; } = ["Position in the cycle", "Completed today", "Completed since launch"];

    public int CounterIndex
    {
        get => (int)s.Counter;
        set { if (value >= 0) { s.Counter = (CounterEnum)value; Changed(); } }
    }

    protected override void ResetToDefaults()
    {
        s.ResetToDefaults();
        g.DailyGoal = 8;
        g.ShowGoalForecast = true;
    }
}

public sealed record Swatch(string Value, IBrush Brush, bool IsAuto);

public sealed record LookChip(string Name, string Description, bool BuiltIn, bool IsCurrent);

/// <summary>A theme in the gallery.</summary>
public sealed partial class ThemeTile(YAPA.Avalonia.Themes.TimerTheme theme) : ObservableObject
{
    public YAPA.Avalonia.Themes.TimerTheme Theme { get; } = theme;
    public string Name => Theme.Name;
    public string Description => Theme.Description;
    [ObservableProperty] private bool _isCurrent;
}

/// <summary>The gallery's themes for one layout ("Rings"), under a heading.</summary>
public sealed record ThemeSection(string Title, IReadOnlyList<ThemeTile> Tiles);

/// <summary>A companion character to choose, drawn waiting.</summary>
public sealed record CompanionChoice(string Key, string Name, bool IsSelected)
{
    /// <summary>Waiting on an afternoon, a few notebooks done, its growth well along: how it looks most of the time.</summary>
    public YAPA.Shared.Companion.CompanionInputs Sample { get; } =
        new(YAPA.Shared.Contracts.PomodoroPhase.NotStarted, false, false, 0, 2, 220, false, new DateTime(2026, 1, 1, 14, 0, 0), false);
}

/// <summary>A palette to put on the theme: its surface, with the accent and the text as two dots.</summary>
public sealed partial class PaletteChip(string key, string name, IBrush surface, IBrush accent, IBrush text) : ObservableObject
{
    /// <summary>"" for the theme's own palette.</summary>
    public string Key { get; } = key;
    public string Name { get; } = name;
    public IBrush Surface { get; } = surface;
    public IBrush Accent { get; } = accent;
    public IBrush Text { get; } = text;
    public bool IsOwn => Key.Length == 0;
    [ObservableProperty] private bool _isCurrent;
}

public sealed class AppearancePageViewModel : SettingsPageViewModel
{
    private readonly AvaloniaYapaThemeSettings s;
    private readonly AvaloniaThemeSettings themes;
    private readonly YAPA.Avalonia.Assistant.TimerLooks? _looks;
    private readonly TimerTexts? _texts;

    private readonly YAPA.Avalonia.Companion.CompanionService? _companion;

    public AppearancePageViewModel(AvaloniaYapaThemeSettings s, AvaloniaThemeSettings themes,
        YAPA.Avalonia.Assistant.TimerLooks? looks = null, TimerTexts? texts = null,
        YAPA.Avalonia.Companion.CompanionService? companion = null, YAPA.Avalonia.ViewModels.TimerViewModel? timer = null)
    {
        this.s = s;
        _companion = companion;
        CompanionTimer = timer;
        if (_companion != null)
        {
            _companionName = _companion.Settings.Name;
            _companion.Settings.PropertyChanged += OnCompanionChanged;
            _companion.Changed += OnCompanionGrew;
        }
        this.themes = themes;
        _looks = looks;
        _texts = texts;
        if (_looks != null) _looks.Changed += RefreshLooks;
        themes.PropertyChanged += OnThemeChanged;
        ThemeSections = YAPA.Avalonia.Themes.TimerThemes.All
            .GroupBy(t => t.LayoutName)
            .Select(g => new ThemeSection(g.Key, g.Select(t => new ThemeTile(t)).ToList()))
            .ToList();
        Palettes = [new PaletteChip("", "The theme's own", Brushes.Transparent, Brushes.Transparent, Brushes.Transparent),
            .. YAPA.Avalonia.Themes.TimerPalettes.All.Select(p => new PaletteChip(p.Key, p.Name,
                p.CustomSurface?.Invoke() ?? new SolidColorBrush(p.SurfaceTop), new SolidColorBrush(p.Focus), new SolidColorBrush(p.Text1)))];
        ChooseThemeCommand = new CommunityToolkit.Mvvm.Input.RelayCommand<ThemeTile>(tile =>
        {
            if (tile != null) themes.Choose(tile.Theme);
        });
        ChoosePaletteCommand = new CommunityToolkit.Mvvm.Input.RelayCommand<PaletteChip>(chip =>
        {
            if (chip != null) themes.Palette = chip.Key;
        });
        MarkCurrent();
        ApplyLookCommand = new CommunityToolkit.Mvvm.Input.RelayCommand<string>(name =>
        {
            if (name != null && _looks?.Find(name) is { } look) { _looks.Apply(look); Refresh(); RefreshLooks(); }
        });
        DeleteLookCommand = new CommunityToolkit.Mvvm.Input.RelayCommand<string>(name => { if (name != null) _looks?.Delete(name); });
        SaveLookCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(SaveLook);
        RefreshLooks();
    }

    // ── Looks ────────────────────────────────────────────────────────────
    public System.Collections.ObjectModel.ObservableCollection<LookChip> Looks { get; } = [];
    public CommunityToolkit.Mvvm.Input.IRelayCommand<string> ApplyLookCommand { get; }
    public CommunityToolkit.Mvvm.Input.IRelayCommand<string> DeleteLookCommand { get; }
    public CommunityToolkit.Mvvm.Input.IRelayCommand SaveLookCommand { get; }

    private string _newLookName = "";
    public string NewLookName { get => _newLookName; set { _newLookName = value; Changed(); } }

    private string _lookError = "";
    public string LookError { get => _lookError; private set { _lookError = value; Changed(); Changed(nameof(HasLookError)); } }
    public bool HasLookError => LookError.Length > 0;

    private void SaveLook()
    {
        if (_looks == null || string.IsNullOrWhiteSpace(NewLookName)) return;
        try
        {
            _looks.Save(NewLookName, null, null);
            NewLookName = "";
            LookError = "";
        }
        catch (YAPA.Avalonia.Assistant.ToolException e)
        {
            LookError = e.Message;
        }
    }

    public void RefreshLooks()
    {
        if (_looks == null) return;
        var current = _looks.Matching();
        Looks.Clear();
        foreach (var l in _looks.All) Looks.Add(new LookChip(l.Name, l.Description, l.BuiltIn, l.Name == current));
    }

    public void Detach()
    {
        if (_looks != null) _looks.Changed -= RefreshLooks;
        themes.PropertyChanged -= OnThemeChanged;
        if (_companion != null)
        {
            _companion.Settings.PropertyChanged -= OnCompanionChanged;
            _companion.Changed -= OnCompanionGrew;
        }
    }

    // ── Companion ────────────────────────────────────────────────────────
    private string _companionName = "";

    public bool HasCompanion => _companion != null;

    /// <summary>The live timer, so the preview is the same companion, doing what it's doing on the timer.</summary>
    public YAPA.Avalonia.ViewModels.TimerViewModel? CompanionTimer { get; }

    public bool CompanionEnabled
    {
        get => _companion?.Settings.Enabled ?? false;
        set { if (_companion != null) _companion.Settings.Enabled = value; }
    }

    /// <summary>
    /// The name as typed. A blank field isn't saved (it would snap back to the default mid-edit);
    /// the companion keeps its last name until there's a new one.
    /// </summary>
    public string CompanionName
    {
        get => _companionName;
        set
        {
            _companionName = value ?? "";
            if (_companion != null && !string.IsNullOrWhiteSpace(_companionName)) _companion.Settings.Name = _companionName;
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<string> CompanionSides { get; } = ["On the left", "On the right"];

    public int CompanionSideIndex
    {
        get => _companion?.Settings.Side == YAPA.Avalonia.Companion.CompanionSide.Right ? 1 : 0;
        set { if (_companion != null) _companion.Settings.Side = value == 1 ? YAPA.Avalonia.Companion.CompanionSide.Right : YAPA.Avalonia.Companion.CompanionSide.Left; }
    }

    public YAPA.Avalonia.Companion.CompanionSide CompanionSide => _companion?.Settings.Side ?? default;

    public string CompanionTitle => _companion?.Settings.Name ?? "";

    public string CompanionCharacter => _companion?.Settings.Character ?? YAPA.Avalonia.Companion.Art.CompanionArts.DefaultKey;

    public string CompanionDescription => YAPA.Avalonia.Companion.Art.CompanionArts.Find(CompanionCharacter).Description;

    public IReadOnlyList<CompanionChoice> CompanionCharacters => YAPA.Avalonia.Companion.Art.CompanionArts.All
        .Select(a => new CompanionChoice(a.Key, a.Name, a.Key == CompanionCharacter)).ToList();

    public CommunityToolkit.Mvvm.Input.IRelayCommand<string> ChooseCharacterCommand =>
        _chooseCharacter ??= new CommunityToolkit.Mvvm.Input.RelayCommand<string>(key => { if (_companion != null && key != null) _companion.Settings.Character = key; });
    private CommunityToolkit.Mvvm.Input.IRelayCommand<string>? _chooseCharacter;

    public global::Avalonia.Layout.HorizontalAlignment CompanionAlignment =>
        CompanionSide == YAPA.Avalonia.Companion.CompanionSide.Right ? global::Avalonia.Layout.HorizontalAlignment.Right : global::Avalonia.Layout.HorizontalAlignment.Left;

    /// <summary>The preview grows from its seat (the seat line, at the character's middle), so it stays seated.</summary>
    public global::Avalonia.RelativePoint CompanionScaleOrigin => new(
        (CompanionSide == YAPA.Avalonia.Companion.CompanionSide.Right ? YAPA.Avalonia.Companion.CompanionView.DesignWidth - 36 : 36) / YAPA.Avalonia.Companion.CompanionView.DesignWidth,
        YAPA.Avalonia.Companion.CompanionView.SeatFromTop / YAPA.Avalonia.Companion.CompanionView.DesignHeight, global::Avalonia.RelativeUnit.Relative);

    /// <summary>Dimmed while it's switched off, so the preview says so.</summary>
    public double CompanionPreviewOpacity => CompanionEnabled ? 1 : 0.35;

    public string CompanionGrowth => _companion?.GrowthSummary(YAPA.Avalonia.Companion.Art.CompanionArts.Find(CompanionCharacter)) ?? "";

    private void OnCompanionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CompanionEnabled));
        OnPropertyChanged(nameof(CompanionSideIndex));
        OnPropertyChanged(nameof(CompanionSide));
        OnPropertyChanged(nameof(CompanionAlignment));
        OnPropertyChanged(nameof(CompanionScaleOrigin));
        OnPropertyChanged(nameof(CompanionPreviewOpacity));
        OnPropertyChanged(nameof(CompanionTitle));
        if (e.PropertyName == nameof(YAPA.Avalonia.Companion.CompanionSettings.Character))
        {
            OnPropertyChanged(nameof(CompanionCharacter));
            OnPropertyChanged(nameof(CompanionDescription));
            OnPropertyChanged(nameof(CompanionCharacters));
            OnPropertyChanged(nameof(CompanionGrowth));
        }
        if (e.PropertyName == nameof(YAPA.Avalonia.Companion.CompanionSettings.Name) && _companion != null
            && !string.Equals(_companionName.Trim(), _companion.Settings.Name, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(_companionName))
        {
            // Renamed elsewhere (Ask YAPA): the field follows.
            _companionName = _companion.Settings.Name;
            OnPropertyChanged(nameof(CompanionName));
        }
    }

    private void OnCompanionGrew() => OnPropertyChanged(nameof(CompanionGrowth));

    // ── Themes and palettes ──────────────────────────────────────────────
    public IReadOnlyList<ThemeSection> ThemeSections { get; }
    public IReadOnlyList<PaletteChip> Palettes { get; }
    public CommunityToolkit.Mvvm.Input.IRelayCommand<ThemeTile> ChooseThemeCommand { get; }
    public CommunityToolkit.Mvvm.Input.IRelayCommand<PaletteChip> ChoosePaletteCommand { get; }

    public YAPA.Avalonia.Themes.TimerTheme CurrentTheme => themes.Theme;

    /// <summary>The palette put on the theme, for the preview; null when it wears its own.</summary>
    public YAPA.Avalonia.Themes.TimerPalette? CurrentPalette => YAPA.Avalonia.Themes.TimerPalettes.Find(themes.Palette);

    public string ThemeCaption => CurrentTheme.Name + (CurrentPalette is { } p ? " in " + p.Name : "");
    public string ThemeDescription => CurrentTheme.Description;

    // The theme can change from elsewhere (T on the timer, the command bar, Ask YAPA) while the page is open.
    private void OnThemeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(AvaloniaThemeSettings.ActiveTheme) or nameof(AvaloniaThemeSettings.Palette))) return;
        MarkCurrent();
        Changed(nameof(CurrentTheme));
        Changed(nameof(CurrentPalette));
        Changed(nameof(ThemeCaption));
        Changed(nameof(ThemeDescription));
        Changed(nameof(IsThemed));
        Changed(nameof(NoteHint));
    }

    private void MarkCurrent()
    {
        var theme = themes.Theme;
        foreach (var section in ThemeSections)
            foreach (var tile in section.Tiles) tile.IsCurrent = tile.Theme.Key == theme.Key;
        var palette = themes.Palette;
        foreach (var chip in Palettes) chip.IsCurrent = chip.Key == palette;
    }

    // ── Digits, progress, backdrop ───────────────────────────────────────
    public IReadOnlyList<string> DigitFontNames { get; } = ["Inter", "Geist"];
    public int DigitFontIndex
    {
        get => Array.IndexOf(AvaloniaYapaThemeSettings.DigitFonts, s.DigitFont);
        set { if (value >= 0) { s.DigitFont = AvaloniaYapaThemeSettings.DigitFonts[value]; Changed(); RefreshLooks(); } }
    }

    public IReadOnlyList<string> DigitWeightNames { get; } = ["Thin", "Light", "Regular", "Medium", "Bold"];
    public int DigitWeightIndex
    {
        get => Array.IndexOf(AvaloniaYapaThemeSettings.DigitWeights, s.DigitWeight);
        set { if (value >= 0) { s.DigitWeight = AvaloniaYapaThemeSettings.DigitWeights[value]; Changed(); RefreshLooks(); } }
    }

    private static Swatch Sw(string hex) => new(hex, new SolidColorBrush(Color.Parse(hex)), false);

    public IReadOnlyList<Swatch> ProgressSwatches { get; } =
    [
        new("auto", new LinearGradientBrush
        {
            StartPoint = new global::Avalonia.RelativePoint(0, 0, global::Avalonia.RelativeUnit.Relative),
            EndPoint = new global::Avalonia.RelativePoint(1, 1, global::Avalonia.RelativeUnit.Relative),
            GradientStops = { new GradientStop(Colors.White, 0.5), new GradientStop(Color.Parse("#FF3A3A42"), 0.5) },
        }, true),
        Sw("#FFFF6B57"), Sw("#FFFFD166"), Sw("#FF3CCB9B"), Sw("#FF5EF2FF"), Sw("#FF8B7CFF"), Sw("#FFFF2BD6"),
    ];

    public Swatch? ProgressSwatch
    {
        get => s.ProgressColor is { } c ? ProgressSwatches.FirstOrDefault(w => !w.IsAuto && Color.Parse(w.Value) == c) : ProgressSwatches[0];
        set
        {
            if (value == null) return;
            s.ProgressColor = value.IsAuto ? null : Color.Parse(value.Value);
            Changed();
            RefreshLooks();
        }
    }

    public IReadOnlyList<Swatch> BreakSwatches { get; } =
        [Sw("#FF3CB371"), Sw("#FF3CCB9B"), Sw("#FF5EF2FF"), Sw("#FF8B7CFF"), Sw("#FFFFD166"), Sw("#FFFF8A5B")];

    public Swatch? BreakSwatch
    {
        get => BreakSwatches.FirstOrDefault(w => Color.Parse(w.Value) == s.BreakColor);
        set { if (value != null) { s.BreakColor = Color.Parse(value.Value); Changed(); RefreshLooks(); } }
    }

    public bool Backdrop { get => s.Backdrop; set { s.Backdrop = value; Changed(); RefreshLooks(); } }
    public double BackdropOpacity { get => s.BackdropOpacity; set { s.BackdropOpacity = Math.Round(value, 2); Changed(); Changed(nameof(BackdropText)); } }
    public string BackdropText => $"{s.BackdropOpacity:P0}";

    public IReadOnlyList<Swatch> BackdropSwatches { get; } =
        [Sw("#FF15151A"), Sw("#FF101014"), Sw("#FF1E2A3A"), Sw("#FF2A1E36"), Sw("#FFF4F0E8"), Sw("#FFFFFFFF")];

    public Swatch? BackdropSwatch
    {
        get => BackdropSwatches.FirstOrDefault(w => Color.Parse(w.Value) == s.BackdropColor);
        set { if (value != null) { s.BackdropColor = Color.Parse(value.Value); Changed(); RefreshLooks(); } }
    }

    // ── Words ────────────────────────────────────────────────────────────
    public string Note
    {
        get => _texts?.Note ?? "";
        set { if (_texts != null && value.Length <= TimerTexts.MaxNote) { _texts.Note = value; Changed(); Changed(nameof(PreviewNote)); Changed(nameof(HasPreviewNote)); } }
    }

    /// <summary>The note as the Studio preview shows it, on its own line under the time.</summary>
    public string PreviewNote => Note.Trim();
    public bool HasPreviewNote => PreviewNote.Length > 0;

    public string NoteHint => (IsThemed ? "Shown under the time, in full (the capsule has no room for one). " : "Shown after the status. ") + "Live: " + string.Join(" ", TimerTexts.Placeholders.Take(6).Select(p => p.Token)) + " …";

    public override string Title => "Appearance";
    public override string Subtitle => "How the timer looks on your desktop.";
    public override SettingsPage Page => SettingsPage.Appearance;

    // ── Live preview ─────────────────────────────────────────────────────
    public IBrush PreviewText => new SolidColorBrush(s.TextColor);
    public IBrush PreviewProgress => new SolidColorBrush(s.ProgressColor ?? s.TextColor);
    public FontWeight PreviewWeight => s.DigitFontWeight;
    public FontFamily PreviewFamily => (FontFamily)global::Avalonia.Controls.ResourceNodeExtensions.FindResource(global::Avalonia.Application.Current!, s.DigitFont == "geist" ? "UiFont" : "TimerFont")!;
    public IBrush PreviewBackdrop => s.Backdrop ? new SolidColorBrush(s.BackdropColor, s.BackdropOpacity) : Brushes.Transparent;
    public Color PreviewShadow => s.ShadowColor;
    public double PreviewShadowOpacity => s.ShadowOpacity;
    public double PreviewOpacity => Math.Clamp(s.ClockOpacity, 0.2, 1);
    public string PreviewTime => s.HideSeconds ? "24" : "24:59";
    public bool HideSecondsPreview => s.HideSeconds;
    /// <summary>The preview grows and shrinks with the size slider, within its frame.</summary>
    public double PreviewDigits => Math.Clamp(s.Width / 200.0 * 58, 34, 76);

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(PreviewText) or nameof(PreviewShadow) or nameof(PreviewShadowOpacity) or nameof(PreviewOpacity)
            or nameof(PreviewTime) or nameof(PreviewDigits) or nameof(PreviewProgress) or nameof(PreviewWeight) or nameof(PreviewFamily)
            or nameof(PreviewBackdrop) or nameof(Looks) or nameof(HideSecondsPreview)) return;
        OnPropertyChanged(nameof(HideSecondsPreview));
        OnPropertyChanged(nameof(PreviewProgress));
        OnPropertyChanged(nameof(PreviewWeight));
        OnPropertyChanged(nameof(PreviewFamily));
        OnPropertyChanged(nameof(PreviewBackdrop));
        OnPropertyChanged(nameof(PreviewText));
        OnPropertyChanged(nameof(PreviewShadow));
        OnPropertyChanged(nameof(PreviewShadowOpacity));
        OnPropertyChanged(nameof(PreviewOpacity));
        OnPropertyChanged(nameof(PreviewTime));
        OnPropertyChanged(nameof(PreviewDigits));
    }

    public string SizeText => $"{s.Width} px";
    public string OpacityText => $"{s.ClockOpacity:P0}";
    public string ShadowText => $"{s.ShadowOpacity:P0}";

    /// <summary>
    /// The themed designs draw from their palettes: looks, colours, digit styles and the backdrop are
    /// the classic timer's (and the motivational one's), so the page shows them only for those.
    /// </summary>
    public bool IsThemed => themes.Theme.IsThemed;

    public IReadOnlyList<string> TextColors { get; } =
        ["#FFFFFFFF", "#FFFF6347", "#FFFF0000", "#FFFFA500", "#FFFFD700", "#FF7CFC00", "#FF00CED1", "#FF1E90FF", "#FFEE82EE", "#FF000000"];

    public IReadOnlyList<string> ShadowColors { get; } = ["#FF000000", "#FF404040", "#FFFFFFFF"];

    public string? TextColor
    {
        get => Match(TextColors, s.TextColor);
        set { if (value != null && Color.TryParse(value, out var c)) { s.TextColor = c; Changed(); Changed(nameof(TextColorHex)); RefreshLooks(); } }
    }

    public string TextColorHex
    {
        get => s.TextColor.ToString();
        set { if (Color.TryParse(value, out var c)) { s.TextColor = c; Changed(); Changed(nameof(TextColor)); } }
    }

    public string? ShadowColor
    {
        get => Match(ShadowColors, s.ShadowColor);
        set { if (value != null && Color.TryParse(value, out var c)) { s.ShadowColor = c; Changed(); } }
    }

    public double Size { get => s.Width; set { s.Width = (int)Math.Round(value); Changed(); Changed(nameof(SizeText)); } }
    public double ClockOpacity { get => s.ClockOpacity; set { s.ClockOpacity = Math.Round(value, 2); Changed(); Changed(nameof(OpacityText)); } }
    public double ShadowOpacity { get => s.ShadowOpacity; set { s.ShadowOpacity = Math.Round(value, 2); Changed(); Changed(nameof(ShadowText)); } }

    public bool ShowSeconds { get => !s.HideSeconds; set { s.HideSeconds = !value; Changed(); } }
    public bool ShowStatusText { get => s.ShowStatusText; set { s.ShowStatusText = value; Changed(); } }
    public bool ShowProgress { get => s.ShowProgress; set { s.ShowProgress = value; Changed(); } }
    public bool ControlsOnHover { get => s.HideButtons; set { s.HideButtons = value; Changed(); } }
    public bool FlashWhenDone { get => !s.DisableFlashingAnimation; set { s.DisableFlashingAnimation = !value; Changed(); } }

    protected override void ResetToDefaults()
    {
        s.ResetToDefaults();
        themes.ResetToDefaults();
        // The companion comes back to its seat; its name is its own, so it keeps it.
        if (_companion != null)
        {
            _companion.Settings.Enabled = true;
            _companion.Settings.Side = YAPA.Avalonia.Companion.CompanionSide.Left;
        }
    }

    private static string? Match(IReadOnlyList<string> palette, Color color)
        => palette.FirstOrDefault(p => Color.Parse(p) == color);
}

public sealed class GeneralPageViewModel(GeneralSettings g, AvaloniaYapaThemeSettings theme) : SettingsPageViewModel
{
    public override string Title => "General";
    public override string Subtitle => "Window behaviour, startup and notifications.";
    public override SettingsPage Page => SettingsPage.General;

    public bool AlwaysOnTop { get => g.AlwaysOnTop; set { g.AlwaysOnTop = value; Changed(); } }
    public bool ShowOnAllWorkspaces { get => g.ShowOnAllWorkspaces; set { g.ShowOnAllWorkspaces = value; Changed(); } }
    public bool StayOnShowDesktop { get => g.StayOnShowDesktop; set { g.StayOnShowDesktop = value; Changed(); } }
    public bool ShowInTaskbar { get => g.ShowInTaskbar; set { g.ShowInTaskbar = value; Changed(); } }
    public bool AvoidShellPanels { get => g.AvoidShellPanels; set { g.AvoidShellPanels = value; Changed(); } }
    public bool MinimizeToTray { get => theme.MinimizeToTray; set { theme.MinimizeToTray = value; Changed(); } }
    public bool PauseWhenLocked { get => g.PauseWhenLocked; set { g.PauseWhenLocked = value; Changed(); } }
    public bool DesktopNotifications { get => g.DesktopNotifications; set { g.DesktopNotifications = value; Changed(); } }

    public IReadOnlyList<string> NotificationStyles { get; } = ["On the timer", "On the desktop"];
    public int NotificationStyleIndex
    {
        get => g.NotificationStyle == "desktop" ? 1 : 0;
        set { if (value >= 0) { g.NotificationStyle = value == 1 ? "desktop" : "timer"; Changed(); } }
    }
    public bool AutostartSupported => Autostart.IsSupported;

    public bool LaunchAtLogin
    {
        get => Autostart.IsEnabled;
        set { Autostart.SetEnabled(value, g.StartHidden); Changed(); }
    }

    public bool StartHidden
    {
        get => g.StartHidden;
        set
        {
            g.StartHidden = value;
            if (Autostart.IsEnabled) Autostart.SetEnabled(true, value);
            Changed();
        }
    }

    protected override void ResetToDefaults()
    {
        // Not the goal: it lives on the Timer page now, and resets there.
        var goal = g.DailyGoal;
        var forecast = g.ShowGoalForecast;
        g.ResetToDefaults();
        g.DailyGoal = goal;
        g.ShowGoalForecast = forecast;
        theme.MinimizeToTray = true;
    }
}

public sealed record Shortcut(string Keys, string Action)
{
    public IReadOnlyList<string> Caps => Keys.Split(' ');
}

public sealed partial class AboutPageViewModel : SettingsPageViewModel
{
    public override string Title => "About";
    public override string Subtitle => "Yet Another Pomodoro App, rebuilt for Linux.";
    public override SettingsPage Page => SettingsPage.About;
    public override bool CanReset => false;
    protected override void ResetToDefaults() { }

    public string Version => $"Version {Program.Version}";
    public string ConfigDirectory => AppPaths.ConfigDirectory;
    public string DataDirectory => AppPaths.DataDirectory;
    public string LogFile => Diagnostics.Logging.LogFile;
    public string Usage => SingleInstance.CommandLine.Usage;

    public IReadOnlyList<Shortcut> Shortcuts { get; } =
    [
        new("Space", "Start, pause or resume"),
        new("Esc", "Stop: abandon the pomodoro, or end the break"),
        new("S", "Skip the break"),
        new("L", "Take the long break now"),
        new("T", "Next theme (Shift T goes back)"),
        new("/", "The command bar: any action, or ask YAPA (double-click works too)"),
        new("Ctrl D", "Today"),
        new("Ctrl ,", "Settings"),
        new("Ctrl I", "Insights"),
        new("Ctrl H", "Hide to tray"),
        new("Ctrl Q", "Quit"),
        new("Right-click", "Settings; ⋯ has every action"),
    ];

    public IReadOnlyList<Shortcut> AssistantShortcuts { get; } =
    [
        new("Enter", "Run the selected action, or send"),
        new("↑ ↓", "Move through the list; in a conversation, earlier requests"),
        new("/", "The actions, inside a conversation"),
        new("Shift Enter", "A new line"),
        new("Ctrl N", "A new conversation"),
        new("Esc", "Clear what's typed, then close; the conversation waits a while"),
    ];

    public IReadOnlyList<Shortcut> DayShortcuts { get; } =
    [
        new("← →", "The day before, the day after"),
        new("T", "Today"),
        new("C", "Go to any day"),
        new("W", "The week, or back to the day"),
    ];

    public IReadOnlyList<Shortcut> HubShortcuts { get; } =
    [
        new("Ctrl K", "The command bar"),
        new("G T", "Today"),
        new("G W", "This week"),
        new("G I", "Insights"),
        new("G S", "Settings"),
    ];

    [RelayCommand]
    private static void Open(string path) => OpenPath(path);

    public static void OpenPath(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(YAPA.Avalonia.Platform.Opener.Command, path) { UseShellExecute = false });
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.WriteLine($"[about] xdg-open {path} failed: {e.Message}");
        }
    }
}
