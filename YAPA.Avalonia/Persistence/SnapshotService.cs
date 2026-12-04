using System;
using System.Diagnostics;
using System.IO;
using YAPA.Avalonia.Platform;
using YAPA.Shared.Common;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Persistence;

/// <summary>A session from an earlier day, waiting for the user to continue it or start fresh.</summary>
/// <param name="Day">The day it was on (the day turns over at 4 am).</param>
/// <param name="Phase">Where it stood: a running interval counts as paused.</param>
/// <param name="Minutes">Minutes into the interval.</param>
public sealed record EarlierSession(DateOnly Day, PomodoroPhase Phase, PomodoroPhase PausedPhase, int PomodoroIndex, int Minutes);

/// <summary>
/// Carries the timer across restarts: saved on quit, restored on the next launch. The same day,
/// the session simply comes back. From an earlier day it waits, and the user is asked whether to
/// continue it or start fresh (<see cref="Waiting"/>); until they choose the timer starts fresh,
/// and starting anything counts as starting fresh.
/// </summary>
public sealed class SnapshotService : IDisposable
{
    /// <summary>Older than this a session is history: the timer starts fresh without asking.</summary>
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    /// <summary>
    /// The day turns over at 4 am, not midnight: quitting at half past midnight and opening again
    /// at a quarter to one is still the same night's work, and nobody should be asked about it.
    /// </summary>
    private static readonly TimeSpan DayTurnsAt = TimeSpan.FromHours(4);

    private readonly IPomodoroEngine _engine;
    private readonly IClock _clock;
    private readonly IJson _json;
    private readonly TimeZoneInfo _zone;
    private readonly string _path;
    private PomodoroEngineSnapshot? _waiting;

    /// <summary>
    /// How often a running timer is checkpointed. A crash, kill -9 or power cut never
    /// reaches the save-on-quit path, so without this they lose the whole session.
    /// </summary>
    public static readonly TimeSpan CheckpointInterval = TimeSpan.FromSeconds(15);

    private readonly System.Threading.Timer _checkpoint;
    private int _restoring;

    public SnapshotService(IPomodoroEngine engine, IClock clock, IJson json, TimeZoneInfo? zone = null)
    {
        _engine = engine;
        _clock = clock;
        _json = json;
        _zone = zone ?? TimeZoneInfo.Local;
        AppPaths.EnsureCreated();
        _path = Path.Combine(AppPaths.DataDirectory, "snapshot.json");

        // Every state change is saved at once; elapsed time in between, periodically.
        _engine.Transitioned += _ =>
        {
            if (_restoring != 0) return;
            // Starting anything while an earlier day's session waits: that's starting fresh.
            if (_waiting != null) Resolve();
            Save();
        };
        _checkpoint = new System.Threading.Timer(_ => Checkpoint(), null, CheckpointInterval, CheckpointInterval);
    }

    private void Checkpoint()
    {
        // The engine belongs to the UI thread; read it there.
        global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_engine.IsRunning) Save();
        });
    }

    /// <summary>An earlier day's session the user hasn't decided on yet; null when there's none.</summary>
    public EarlierSession? Waiting => _waiting is { } w ? Describe(w) : null;

    /// <summary>The waiting session was continued or dropped (or the user started something).</summary>
    public event Action? WaitingResolved;

    /// <summary>Carries on with the earlier day's session, paused where it stood.</summary>
    public bool ContinueEarlier()
    {
        if (_waiting is not { } snapshot) return false;
        _waiting = null;
        System.Threading.Interlocked.Exchange(ref _restoring, 1);
        try { Apply(snapshot, resume: false); }
        finally { System.Threading.Interlocked.Exchange(ref _restoring, 0); }
        Save();
        WaitingResolved?.Invoke();
        return true;
    }

    /// <summary>Lets the earlier day's session go: the timer is already fresh.</summary>
    public void StartFresh()
    {
        if (_waiting == null) return;
        Trace.WriteLine("[snapshot] starting fresh; the earlier day's session is dropped");
        Resolve();
        Save();
    }

    private void Resolve()
    {
        _waiting = null;
        WaitingResolved?.Invoke();
    }

    public void Save()
    {
        try
        {
            // Undecided, and the timer untouched: what's on disk stays the earlier session, so
            // quitting before choosing asks again next time instead of losing it.
            var snapshot = _waiting is { } waiting && _engine.Phase == PomodoroPhase.NotStarted ? waiting : _engine.GetSnapshot();
            AtomicFile.WriteAllText(_path, _json.Serialize(snapshot));
        }
        catch (Exception e)
        {
            Trace.WriteLine($"[snapshot] save failed: {e.Message}");
        }
    }

    /// <summary>
    /// Restores the previous session. An interval that was running comes back
    /// paused rather than running: the user decides with one click whether to
    /// carry on, and nothing ticks away while they weren't looking. A session from
    /// an earlier day isn't restored but waits (<see cref="Waiting"/>).
    /// </summary>
    /// <param name="resume">Resume immediately (the app was launched with <c>--start</c>).</param>
    /// <returns>True if something was restored (an earlier day's session waits, and returns false).</returns>
    public bool Restore(bool resume)
    {
        PomodoroEngineSnapshot? snapshot;
        try
        {
            if (!File.Exists(_path)) return false;
            snapshot = _json.Deserialize<PomodoroEngineSnapshot>(File.ReadAllText(_path));
            File.Delete(_path);
        }
        catch (Exception e)
        {
            Trace.WriteLine($"[snapshot] unreadable, ignoring: {e.Message}");
            return false;
        }

        if (snapshot == null) return false;
        System.Threading.Interlocked.Exchange(ref _restoring, 1);
        try
        {
            return RestoreSnapshot(snapshot, resume);
        }
        finally
        {
            System.Threading.Interlocked.Exchange(ref _restoring, 0);
            Save(); // the file was consumed above; put the current state back on disk
        }
    }

    private bool RestoreSnapshot(PomodoroEngineSnapshot snapshot, bool resume)
    {
        var taken = DateTime.SpecifyKind(snapshot.StartDate, DateTimeKind.Utc);
        var age = _clock.UtcNow - taken;
        if (age < TimeSpan.Zero || age > MaxAge) return false;
        // A fresh start has nothing to restore, but idle at pomodoro 1 after a finished
        // cycle still carries the day's cycle count.
        if (snapshot.Phase == PomodoroPhase.NotStarted && snapshot.PomodoroIndex <= 1 && snapshot.CyclesFinished <= 0) return false;

        // An earlier day's session is the user's call. Not when the app was started to resume
        // (--start: the installer restarting it), which means carrying straight on.
        if (!resume && DayOf(taken) < DayOf(_clock.UtcNow))
        {
            _waiting = snapshot;
            Trace.WriteLine($"[snapshot] {snapshot.Phase} at pomodoro {snapshot.PomodoroIndex} is from {DayOf(taken):yyyy-MM-dd}: asking whether to continue");
            return false;
        }

        Apply(snapshot, resume);
        return true;
    }

    /// <summary>Today, as the day is counted here (turning over at 4 am).</summary>
    public DateOnly Today => DayOf(_clock.UtcNow);

    /// <summary>The day a moment belongs to, in the user's time zone, turning over at 4 am.</summary>
    private DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, _zone) - DayTurnsAt);

    private EarlierSession Describe(PomodoroEngineSnapshot s) => new(
        DayOf(DateTime.SpecifyKind(s.StartDate, DateTimeKind.Utc)),
        s.Phase is PomodoroPhase.Work or PomodoroPhase.Break ? PomodoroPhase.Pause : s.Phase,
        s.Phase is PomodoroPhase.Work or PomodoroPhase.Break ? s.Phase : s.PausedPhase ?? PomodoroPhase.Work,
        s.PomodoroIndex,
        s.PausedTime / 60);

    private void Apply(PomodoroEngineSnapshot snapshot, bool resume)
    {
        if (snapshot.Phase is PomodoroPhase.Work or PomodoroPhase.Break)
        {
            snapshot.PausedPhase = snapshot.Phase;
            snapshot.Phase = PomodoroPhase.Pause;
        }

        _engine.LoadSnapshot(snapshot);
        if (resume && _engine.Phase == PomodoroPhase.Pause) _engine.Start();

        Trace.WriteLine($"[snapshot] restored {snapshot.Phase} at {snapshot.PausedTime}s, pomodoro {snapshot.PomodoroIndex}");
    }

    public void Dispose() => _checkpoint.Dispose();
}
