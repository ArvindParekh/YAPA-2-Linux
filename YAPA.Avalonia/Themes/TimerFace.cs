using System;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Input;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using YAPA.Avalonia.ViewModels;
using YAPA.Shared.Common;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Themes;

/// <summary>
/// Everything a themed face shows, worded and coloured for its theme: the state's word and colour,
/// the time, the counts, the forecast, the note, how far along. The live one follows the timer;
/// the gallery's are fixed samples, so a face can't tell a preview from the real thing.
/// </summary>
public sealed partial class TimerFace : ObservableObject
{
    private readonly TimerViewModel? _timer;
    private readonly PomodoroEngineSettings? _engine;
    private TimerTheme _theme;
    private TimerPalette _palette;

    private TimerFace(TimerTheme theme, TimerPalette palette, TimerViewModel? timer, PomodoroEngineSettings? engine)
    {
        _theme = theme;
        _palette = palette;
        _timer = timer;
        _engine = engine;
    }

    /// <summary>The face of the running timer: it follows every change.</summary>
    public static TimerFace Live(TimerTheme theme, TimerPalette palette, TimerViewModel timer, PomodoroEngineSettings engine)
    {
        var face = new TimerFace(theme, palette, timer, engine);
        timer.PropertyChanged += face.OnTimerChanged;
        face.Refresh();
        return face;
    }

    /// <summary>A face for the gallery: a pomodoro a third of the way through, the second of four.</summary>
    public static TimerFace Sample(TimerTheme theme, TimerPalette palette, string note = "", bool hideSeconds = false)
    {
        var face = new TimerFace(theme, palette, null, null);
        face.Phase = PomodoroPhase.Work;
        face.StateWord = Cased(theme, "Work");
        face.TimeDisplay = hideSeconds ? "16" : "16:42";
        face.SetProgress(0.34);
        face.CycleIndex = 2;
        face.CycleLength = 4;
        face.LeftCountText = "2/4";
        face.RightCountText = "5/12";
        face.HasRightCount = true;
        face.ForecastText = Cased(theme, "goal by 18:40");
        face.ShortForecastText = "18:40";
        face.HasForecast = true;
        face.NoteText = note;
        face.HasNote = note.Length > 0;
        face.CanStart = false;
        face.CanPause = true;
        face.CanStop = true;
        face.CursorOn = true;
        face.Restyle();
        return face;
    }

    public void Detach()
    {
        if (_timer != null) _timer.PropertyChanged -= OnTimerChanged;
    }

    public TimerTheme Theme => _theme;
    public TimerPalette Palette => _palette;

    /// <summary>The timer's view model: its commands, for the face's buttons. Null in the gallery.</summary>
    public TimerViewModel? Timer => _timer;

    /// <summary>A new theme or palette on the same face: words and colours follow, the timer's state stays.</summary>
    public void Restyle(TimerTheme theme, TimerPalette palette)
    {
        _theme = theme;
        _palette = palette;
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(Palette));
        if (_timer != null) Refresh();
        else
        {
            StateWord = Cased(theme, "Work");
            Restyle();
        }
    }

    // ── State ───────────────────────────────────────────────────────────────

    [ObservableProperty] private PomodoroPhase _phase;
    [ObservableProperty] private string _stateWord = "";
    [ObservableProperty] private IBrush _stateBrush = Brushes.Gray;
    /// <summary>The state's colour, faint: for washes behind the time.</summary>
    [ObservableProperty] private IBrush _stateSoftBrush = Brushes.Transparent;
    [ObservableProperty] private IBrush _surface = Brushes.Transparent;
    /// <summary>Glowing digits for palettes that glow; a soft shadow for floating ones; else none.</summary>
    [ObservableProperty] private IEffect? _digitEffect;
    /// <summary>Behind floating labels: a lighter version of the digits' shadow.</summary>
    [ObservableProperty] private IEffect? _labelEffect;
    [ObservableProperty] private bool _isAlerting;
    [ObservableProperty] private bool _still;
    [ObservableProperty] private bool _isOverrun;
    [ObservableProperty] private bool _isOffRecord;
    [ObservableProperty] private bool _isIdle;

    // ── Time and progress ───────────────────────────────────────────────────

    [ObservableProperty] private string _timeDisplay = "00:00";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _progressPercent = "0%";
    /// <summary>The terminal's bar: filled and empty halves, drawn in different colours.</summary>
    [ObservableProperty] private string _barFilled = "";
    [ObservableProperty] private string _barEmpty = "";
    /// <summary>The terminal's cursor, blinking with the seconds (an animation would keep the window drawing all day).</summary>
    [ObservableProperty] private bool _cursorOn = true;

    // ── Counts, forecast, note ──────────────────────────────────────────────

    [ObservableProperty] private int _cycleIndex;
    [ObservableProperty] private int _cycleLength = 4;
    [ObservableProperty] private string _leftCountText = "";
    [ObservableProperty] private string _rightCountText = "";
    [ObservableProperty] private bool _hasRightCount;
    [ObservableProperty] private string _forecastText = "";
    /// <summary>Just the forecast's time ("18:40"), for faces with room for a few characters.</summary>
    [ObservableProperty] private string _shortForecastText = "";
    [ObservableProperty] private bool _hasForecast;
    [ObservableProperty] private string _noteText = "";
    [ObservableProperty] private bool _hasNote;

    // ── What can be done ────────────────────────────────────────────────────

    [ObservableProperty] private bool _canStart = true;
    [ObservableProperty] private bool _canPause;
    [ObservableProperty] private bool _canSkip;
    [ObservableProperty] private bool _canStop;

    // ── Set by the window ───────────────────────────────────────────────────

    /// <summary>The pointer is on the timer (or its menu is open): the secondary buttons show.</summary>
    [ObservableProperty] private bool _hovering;
    [ObservableProperty] private bool _showStatus = true;
    [ObservableProperty] private bool _showProgress = true;

    // The timer's commands, or ones that do nothing in the gallery: a button bound to a command that
    // fails to resolve is disabled (and drawn so), which would make every preview look switched off.
    private static readonly ICommand Nothing = new CommunityToolkit.Mvvm.Input.RelayCommand(() => { });
    public ICommand StartCommand => _timer?.StartCommand ?? Nothing;
    public ICommand PauseCommand => _timer?.PauseCommand ?? Nothing;
    public ICommand SkipCommand => _timer?.SkipCommand ?? Nothing;
    public ICommand StopCommand => _timer?.StopCommand ?? Nothing;
    public ICommand QuitCommand => _timer?.QuitCommand ?? Nothing;

    public ICommand? MinimizeCommand { get; set; } = Nothing;
    /// <summary>Opens the actions menu; the button that was clicked is its parameter (the menu opens from it).</summary>
    public ICommand? MenuCommand { get; set; } = Nothing;

    // ── Following the timer ─────────────────────────────────────────────────

    private void OnTimerChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TimerViewModel.Progress):
                SetProgress(_timer!.Phase is PomodoroPhase.NotStarted ? 0 : _timer.Progress);
                break;
            case nameof(TimerViewModel.TimeText) or nameof(TimerViewModel.IsOverrun):
                UpdateTime();
                break;
            case nameof(TimerViewModel.IsAlerting):
                IsAlerting = _timer!.IsAlerting;
                break;
            case nameof(TimerViewModel.CanStart) or nameof(TimerViewModel.CanPause) or nameof(TimerViewModel.CanSkip) or nameof(TimerViewModel.CanStop):
                CopyAbilities();
                break;
            case nameof(TimerViewModel.Phase) or nameof(TimerViewModel.IsOffRecord) or nameof(TimerViewModel.StatusText)
                or nameof(TimerViewModel.CycleSuffix) or nameof(TimerViewModel.NoteSuffix)
                or nameof(TimerViewModel.GoalForecastText) or nameof(TimerViewModel.HasGoalForecast)
                or nameof(TimerViewModel.CounterText):
                Refresh();
                break;
        }
    }

    /// <summary>Reads everything from the timer again (and from the engine settings: the cycle and the counter).</summary>
    public void Refresh()
    {
        if (_timer == null || _engine == null) return;
        Phase = _timer.Phase;
        IsOffRecord = _timer.IsOffRecord;
        IsIdle = Phase is PomodoroPhase.NotStarted;
        StateWord = Cased(_theme, _timer.StatusText);
        IsAlerting = _timer.IsAlerting;

        CycleLength = Math.Max(1, _engine.PomodorosBeforeLongBreak);
        CycleIndex = IsIdle ? 0 : _timer.Engine.Index;
        var cycle = IsIdle ? "" : CycleIndex + "/" + CycleLength;
        // With the counter set to the cycle, the counter is the cycle; otherwise both show, the cycle by the state.
        var countsCycle = _engine.Counter == CounterEnum.PomodoroIndex;
        LeftCountText = countsCycle ? _timer.CounterText : cycle;
        RightCountText = countsCycle ? "" : _timer.CounterText;
        HasRightCount = RightCountText.Length > 0;

        // "5 by 18:40" becomes "goal by 18:40": the count is beside it, or the goal is known.
        HasForecast = _timer.HasGoalForecast;
        ForecastText = Cased(_theme, Regex.Replace(_timer.GoalForecastText, @"^\d+ ", "goal ").Replace("after midnight", "tomorrow"));
        var time = Regex.Match(_timer.GoalForecastText, @"\d{1,2}:\d{2}(\s?[ap]m)?", RegexOptions.IgnoreCase);
        // Without a time (the goal falls tomorrow) the short form is the rest of the words: "tomorrow".
        ShortForecastText = time.Success ? time.Value : Regex.Replace(ForecastText, @"^goal\s+(by\s+)?", "", RegexOptions.IgnoreCase);

        var note = _timer.NoteSuffix.TrimStart(' ', '·').Trim();
        NoteText = note;
        HasNote = note.Length > 0;

        CopyAbilities();
        UpdateTime();
        SetProgress(IsIdle ? 0 : _timer.Progress);
        Restyle();
    }

    private void CopyAbilities()
    {
        CanStart = _timer!.CanStart;
        CanPause = _timer.CanPause;
        CanSkip = _timer.CanSkip;
        CanStop = _timer.CanStop;
    }

    private void UpdateTime()
    {
        // TimeText carries the overrun's "+" already (FormatOverrun).
        TimeDisplay = _timer!.TimeText;
        IsOverrun = _timer.IsOverrun;
        CursorOn = !CursorOn;
    }

    private const int BarCells = 20;

    private void SetProgress(double value)
    {
        Progress = Math.Clamp(value, 0, 1);
        ProgressPercent = ((int)Math.Round(Progress * 100)).ToString(CultureInfo.InvariantCulture) + "%";
        var filled = (int)Math.Round(Progress * BarCells);
        BarFilled = new string('█', filled);
        BarEmpty = new string('░', BarCells - filled);
    }

    /// <summary>Colours that depend on the state: the dot, the wash, the surface (for Signal), the glow.</summary>
    private void Restyle()
    {
        var state = StateOf(Phase, IsOffRecord);
        var color = _palette.StateColor(state);
        StateBrush = new SolidColorBrush(color);
        StateSoftBrush = new SolidColorBrush(Color.FromArgb((byte)(_palette.Light ? 0x24 : 0x2E), color.R, color.G, color.B));

        var (top, bottom) = _palette.FollowsState ? _palette.StateSurface(state) : (_palette.SurfaceTop, _palette.SurfaceBottom);
        Surface = _palette.CustomSurface?.Invoke() ?? new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(top, 0), new GradientStop(bottom, 1) },
        };

        var floating = _theme.Layout is FaceLayout.Float || _theme.Layout is FaceLayout.Ring && _palette.Bare;
        DigitEffect = _palette.Glow
            ? new DropShadowEffect { Color = color, BlurRadius = floating ? 22 : 16, OffsetX = 0, OffsetY = 0, Opacity = 0.85 }
            : floating
                ? new DropShadowEffect { Color = _palette.FloatShadow, BlurRadius = 10, OffsetX = 0, OffsetY = 1.5, Opacity = 1 }
                : null;
        LabelEffect = floating
            ? new DropShadowEffect { Color = _palette.FloatShadow, BlurRadius = 6, OffsetX = 0, OffsetY = 1, Opacity = 1 }
            : null;
    }

    public static TimerState StateOf(PomodoroPhase phase, bool offRecord) => phase switch
    {
        _ when offRecord && phase is PomodoroPhase.Work => TimerState.Quiet,
        PomodoroPhase.Work => TimerState.Focus,
        PomodoroPhase.Break => TimerState.Rest,
        PomodoroPhase.Pause or PomodoroPhase.WorkEnded or PomodoroPhase.BreakEnded => TimerState.Hold,
        _ => TimerState.Idle,
    };

    private static string Cased(TimerTheme theme, string text) => theme.Case switch
    {
        LabelCase.Lower => text.ToLower(CultureInfo.CurrentCulture),
        LabelCase.Upper => text.ToUpper(CultureInfo.CurrentCulture),
        _ => text,
    };
}
