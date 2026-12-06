using System;
using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using YAPA.Avalonia.Assistant;
using YAPA.Avalonia.Settings;
using YAPA.Avalonia.Specifics;
using YAPA.Avalonia.Windows;

namespace YAPA.Avalonia.Services;

public sealed class AppNavigator : IAppNavigator
{
    public const string ClassicTheme = YAPA.Avalonia.Themes.TimerThemes.ClassicStored;
    public const string MotivationalTheme = YAPA.Avalonia.Themes.TimerThemes.MotivationalStored;
    public const string StudioTheme = YAPA.Avalonia.Themes.TimerThemes.StudioStored;

    private readonly AvaloniaThemeSettings _themeSettings;
    private TimerWindowBase? _timer;
    private YAPA.Avalonia.Hub.HubWindow? _hub;
    private AssistantWindow? _assistant;
    private bool _quitting;

    public AppNavigator(AvaloniaThemeSettings themeSettings)
    {
        _themeSettings = themeSettings;
        _themeSettings.PropertyChanged += OnThemeChanged;
    }

    /// <summary>Raised just before the app shuts down, while windows still exist.</summary>
    public event Action? Quitting;

    /// <summary>The timer was shown, hidden, minimized or restored (by us or the window manager).</summary>
    public event Action<bool>? TimerShowingChanged;

    public TimerWindowBase? TimerWindow => _timer;

    internal YAPA.Avalonia.Hub.HubWindow? HubForTests => _hub;

    public bool IsSettingsOpen => _hub?.ShowsSettings == true;

    public bool IsStatisticsOpen => _hub?.ShowsInsights == true;

    /// <summary>
    /// Settings changed elsewhere (the assistant): an open Hub shows the new values, since its
    /// pages only notice changes made through them.
    /// </summary>
    public void RefreshSettings() => _hub?.RefreshPages();

    /// <summary>The Hub, made once and kept until it's closed.</summary>
    private YAPA.Avalonia.Hub.HubWindow Hub()
    {
        if (_hub == null)
        {
            _hub = new YAPA.Avalonia.Hub.HubWindow();
            _hub.Closed += (_, _) => _hub = null;
        }
        return _hub;
    }

    private void Present(YAPA.Avalonia.Hub.HubWindow hub)
    {
        hub.Show();
        if (hub.WindowState == WindowState.Minimized) hub.WindowState = WindowState.Normal;
        hub.Activate();
    }

    public void ShowTimer()
    {
        var timer = EnsureTimer();
        // States set while withdrawn survive the map; Mutter dropped them at the last hide.
        if (!timer.IsVisible) timer.ReapplyShellState();
        timer.Show();
        if (timer.WindowState == WindowState.Minimized) timer.WindowState = WindowState.Normal;
        timer.Activate();
    }

    public void HideTimer() => _timer?.Hide();

    public void ToggleTimerVisibility()
    {
        if (IsTimerShowing) HideTimer();
        else ShowTimer();
    }

    /// <summary>
    /// On screen right now. A minimized window still reports IsVisible, which
    /// made the tray's first click "hide" an already-minimized timer and only
    /// the second click bring it back.
    /// </summary>
    public bool IsTimerShowing => _timer is { IsVisible: true } t && t.WindowState != WindowState.Minimized;

    public void ShowSettings(SettingsPage page = SettingsPage.Timer)
    {
        var hub = Hub();
        hub.ShowSettings(page);
        Present(hub);
    }

    public void ShowStatistics()
    {
        var hub = Hub();
        hub.ShowInsights();
        Present(hub);
    }

    private YAPA.Avalonia.Wrapped.WrappedWindow? _wrapped;

    /// <summary>Wrapped: the month (or year) as a story. One at a time; asking again brings it forward.</summary>
    public void ShowWrapped()
    {
        if (_wrapped != null)
        {
            _wrapped.Activate();
            return;
        }
        var vm = new YAPA.Avalonia.Wrapped.WrappedViewModel(App.Bootstrapper!.Resolve<YAPA.Avalonia.Journal.JournalService>());
        _wrapped = new YAPA.Avalonia.Wrapped.WrappedWindow { DataContext = vm };
        _wrapped.Closed += (_, _) => _wrapped = null;
        _wrapped.Show();
        _ = vm.LoadAsync();
    }

    /// <summary>The graph of what you've worked on.</summary>
    public void ShowGraph()
    {
        var hub = Hub();
        hub.ShowGraph();
        Present(hub);
    }

    /// <summary>Your day, on <paramref name="date"/> (today by default).</summary>
    public void ShowDay(DateOnly? date = null)
    {
        var hub = Hub();
        hub.ShowDay(date);
        Present(hub);
    }

    /// <summary>The journal's week view, this week.</summary>
    public void ShowWeek()
    {
        var hub = Hub();
        hub.ShowWeek();
        Present(hub);
    }

    /// <summary>Created once and kept: it holds the conversation's on-screen state between openings.</summary>
    public void ShowAssistant() => ShowAssistant(null);

    /// <param name="over">A window to open over, palette-style (the hub); beside the timer otherwise.</param>
    public void ShowAssistant(Window? over)
    {
        _assistant ??= new AssistantWindow();
        if (over is { IsVisible: true }) _assistant.ShowOver(over);
        else _assistant.ShowNear(IsTimerShowing ? _timer : null);
    }

    public bool IsAssistantShowing => _assistant?.IsShowing == true;

    public void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        Trace.WriteLine("[app] quitting");
        YAPA.Avalonia.Diagnostics.ShutdownWatchdog.Arm();
        var clock = Stopwatch.StartNew();
        // One by one and timed: when quitting is slow, the log says which step it was.
        foreach (var step in Quitting?.GetInvocationList() ?? [])
        {
            var started = clock.ElapsedMilliseconds;
            try { ((Action)step)(); }
            catch (Exception e) { Trace.WriteLine($"[app] quitting: {Name(step)} failed: {e.Message}"); }
            if (clock.ElapsedMilliseconds - started > 100) Trace.WriteLine($"[app] quitting: {Name(step)} took {clock.ElapsedMilliseconds - started} ms");
        }
        _hub?.Close();
        _assistant?.Close();
        _timer?.Close();
        Trace.WriteLine($"[app] windows closed {clock.ElapsedMilliseconds} ms after quitting");
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
            lifetime.Shutdown();
    }

    private static string Name(Delegate step) => $"{step.Method.DeclaringType?.Name}.{step.Method.Name}";

    public TimerWindowBase EnsureTimer()
    {
        if (_timer != null) return _timer;
        _timer = CreateTimer();
        return _timer;
    }

    private TimerWindowBase CreateTimer()
    {
        TimerWindowBase window = _themeSettings.Theme.Layout switch
        {
            YAPA.Avalonia.Themes.FaceLayout.Motivational => new MotivationalWindow(),
            YAPA.Avalonia.Themes.FaceLayout.Classic => new MainWindow(),
            _ => new ThemedTimerWindow(),
        };

        window.PropertyChanged += (_, e) =>
        {
            if (ReferenceEquals(window, _timer) && (e.Property == Visual.IsVisibleProperty || e.Property == Window.WindowStateProperty))
                TimerShowingChanged?.Invoke(IsTimerShowing);
        };

        // Closing the timer from the window manager (Alt+F4, the dock's "Quit")
        // means quit, since the app has no other main window.
        window.Closing += (_, e) =>
        {
            if (!_quitting && !_swapping && !e.IsProgrammatic) Quit();
        };
        return window;
    }

    private bool _swapping;

    /// <summary>
    /// Switching theme swaps the timer window in place, no restart needed. Between two themed designs
    /// (or a new palette) the window stays and changes its face, so it doesn't blink or move.
    /// </summary>
    private void OnThemeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(AvaloniaThemeSettings.ActiveTheme) or nameof(AvaloniaThemeSettings.Palette)) || _timer == null) return;
        var theme = _themeSettings.Theme;
        if (_timer is ThemedTimerWindow themed && theme.IsThemed)
        {
            themed.Wear(theme, _themeSettings.EffectivePalette);
            return;
        }
        if (e.PropertyName == nameof(AvaloniaThemeSettings.Palette)) return;

        var old = _timer;
        var wasVisible = old.IsVisible;
        _swapping = true;
        try
        {
            _timer = CreateTimer();
            // The new window takes the old one's corner: switching themes shouldn't move the timer.
            if (wasVisible) _timer.PlaceLike(old.PixelBounds, old.TransparentInset);
            if (wasVisible) _timer.Show();
            old.Close();
        }
        finally
        {
            _swapping = false;
        }
    }
}
