using System;
using System.Globalization;
using Avalonia.Threading;
using YAPA.Avalonia.Persistence;
using YAPA.Avalonia.Platform;
using YAPA.Avalonia.Windows;
using YAPA.Shared.Common;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Services;

/// <summary>
/// Opening the app on a new day with an earlier day's session saved: asks whether to continue it
/// or start fresh, as a bubble on the timer (a desktop notification while the timer is hidden).
/// The timer already shows a fresh start, so ignoring the question, or starting a pomodoro, is
/// starting fresh; the session stays saved until something is chosen.
/// </summary>
public sealed class NewDayPrompt : IDisposable
{
    private const string FreshKey = "yapa.newday.fresh";
    private const string ContinueKey = "yapa.newday.continue";

    /// <summary>The timer has just been shown and placed: the bubble points at it, so it waits for that.</summary>
    private static readonly TimeSpan AfterTimerShows = TimeSpan.FromMilliseconds(800);

    private readonly SnapshotService _snapshots;
    private readonly AppNavigator _navigator;
    private readonly IDesktopNotifier _desktop;
    private readonly PomodoroEngineSettings _settings;
    private NotificationBubble? _bubble;
    private bool _onDesktop;

    public NewDayPrompt(SnapshotService snapshots, AppNavigator navigator, IDesktopNotifier desktop, PomodoroEngineSettings settings)
    {
        _snapshots = snapshots;
        _navigator = navigator;
        _desktop = desktop;
        _settings = settings;
        _snapshots.WaitingResolved += Withdraw;
        _desktop.ActionInvoked += OnDesktopAction;
    }

    /// <summary>Asks, if an earlier day's session is waiting.</summary>
    public void AskIfWaiting()
    {
        if (_snapshots.Waiting is not { } earlier) return;
        var notice = new DesktopNotification("A new day", Describe(earlier, _snapshots.Today, _settings.PomodorosBeforeLongBreak),
            [new NotificationAction(FreshKey, "Start fresh"), new NotificationAction(ContinueKey, "Continue")],
            Persistent: true);
        DispatcherTimer.RunOnce(() =>
        {
            if (_snapshots.Waiting == null) return; // decided in the meantime (a pomodoro started)
            if (_navigator.IsTimerShowing && _navigator.TimerWindow is { } timer)
            {
                _bubble ??= new NotificationBubble();
                _bubble.Present(notice, timer, Choose);
            }
            else
            {
                _onDesktop = true;
                _ = _desktop.ShowAsync(notice);
            }
        }, AfterTimerShows);
    }

    /// <summary>"Yesterday you stopped 18 min into pomodoro 2 of 4. Pick up where you left off, or start the day fresh?"</summary>
    internal static string Describe(EarlierSession session, DateOnly today, int cycleLength)
    {
        var when = session.Day == today.AddDays(-1) ? "Yesterday" : "On " + session.Day.ToString("dddd", CultureInfo.CurrentCulture);
        var place = $"pomodoro {session.PomodoroIndex} of {Math.Max(1, cycleLength)}";
        var where = session.Phase switch
        {
            PomodoroPhase.Pause when session.PausedPhase == PomodoroPhase.Work && session.Minutes > 0 => $"{when} you stopped {session.Minutes} min into {place}.",
            PomodoroPhase.Pause when session.PausedPhase == PomodoroPhase.Work => $"{when} you stopped at the start of {place}.",
            PomodoroPhase.WorkEnded => $"{when} you finished {place}, before its break.",
            _ => $"{when} you were at {place} in the cycle.",
        };
        return where + " Pick up where you left off, or start the day fresh?";
    }

    private void OnDesktopAction(string key)
    {
        if (key is not (FreshKey or ContinueKey)) return;
        // Raised on a D-Bus thread; the engine lives on the UI thread.
        Dispatcher.UIThread.Post(() => Choose(key));
    }

    private void Choose(string key)
    {
        if (key == ContinueKey) _snapshots.ContinueEarlier();
        else _snapshots.StartFresh();
    }

    /// <summary>Decided, one way or another: the question goes.</summary>
    private void Withdraw() => Dispatcher.UIThread.Post(() =>
    {
        _bubble?.Dismiss();
        if (!_onDesktop) return;
        _onDesktop = false;
        _ = _desktop.DismissAsync();
    });

    public void Dispose()
    {
        _snapshots.WaitingResolved -= Withdraw;
        _desktop.ActionInvoked -= OnDesktopAction;
        _bubble?.Close();
    }
}
