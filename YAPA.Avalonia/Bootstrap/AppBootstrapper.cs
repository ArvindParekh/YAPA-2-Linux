using System;
using Microsoft.Extensions.DependencyInjection;
using YAPA.Avalonia.Audio;
using YAPA.Avalonia.Persistence;
using YAPA.Avalonia.Settings;
using YAPA.Avalonia.Platform;
using YAPA.Avalonia.Services;
using YAPA.Avalonia.Specifics;
using YAPA.Avalonia.ViewModels;
using YAPA.Shared.Common;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Bootstrap;

/// <summary>Composition root. Everything is registered before the provider is built.</summary>
public sealed class AppBootstrapper : IDisposable
{
    private readonly ServiceProvider _provider;
    private bool _disposed;

    public T Resolve<T>() where T : notnull => _provider.GetRequiredService<T>();

    /// <summary>The service, or null where it isn't registered (previews built outside the app).</summary>
    public T? TryResolve<T>() where T : class => _provider.GetService<T>();

    public AppBootstrapper()
    {
        var services = new ServiceCollection();

        // ── Infrastructure ───────────────────────────────────────────────────
        services.AddSingleton<IJson, NewtonsoftJson>();
        services.AddSingleton<IEnvironment, CrossPlatformEnvironment>();
        services.AddSingleton<ISettings, JsonYapaSettings>();
        services.AddSingleton<IThreading, AvaloniaThreading>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddTransient<ITimer, AvaloniaTimer>();

        // ── Settings ─────────────────────────────────────────────────────────
        services.AddSingleton<PomodoroEngineSettings>();
        services.AddSingleton<AvaloniaYapaThemeSettings>();
        services.AddSingleton<AvaloniaThemeSettings>();
        services.AddSingleton<GeneralSettings>();
        services.AddSingleton<TimerTexts>();
        services.AddSingleton<AvaloniaMusicPlayerSettings>();

        // ── Timer ────────────────────────────────────────────────────────────
        services.AddSingleton<IPomodoroEngine, PomodoroEngine>();
        services.AddSingleton<IPomodoroRepository, SqlitePomodoroRepository>();
        services.AddSingleton<Dashboard>();
        services.AddSingleton<SnapshotService>(sp => new SnapshotService(sp.GetRequiredService<IPomodoroEngine>(), sp.GetRequiredService<IClock>(), sp.GetRequiredService<IJson>()));
        services.AddSingleton<NewDayPrompt>();
        services.AddSingleton<YAPA.Avalonia.Companion.CompanionSettings>();
        services.AddSingleton<YAPA.Avalonia.Companion.CompanionService>();

        // ── Effects of timer transitions ─────────────────────────────────────
        services.AddSingleton<SoundSettings>();
        services.AddSingleton<SoundEffects>();
        services.AddSingleton<YAPA.Avalonia.Audio.Ambience.AmbienceSettings>();
        services.AddSingleton(_ => YAPA.Avalonia.Audio.Ambience.AmbiencePlayer.Create(AudioFactory.CreateMusicPlayer()));
        services.AddSingleton<AmbienceEffects>();
        services.AddSingleton<SoundsPageFactory>();

        // ── UI and shell integration ─────────────────────────────────────────
        services.AddSingleton<AppNavigator>();
        services.AddSingleton<IAppNavigator>(sp => sp.GetRequiredService<AppNavigator>());
        // Its own slow timer: the goal forecast only needs refreshing every few seconds when idle.
        services.AddSingleton(sp => ActivatorUtilities.CreateInstance<TimerViewModel>(sp,
            (ITimer)new AvaloniaTimer(longest: TimeSpan.FromSeconds(15))));
        services.AddSingleton<AppCommandHandler>();
        services.AddSingleton<YAPA.Avalonia.Journal.PomodoroNamer>();
        services.AddSingleton<SystemTrayService>();
        services.AddSingleton(_ => OperatingSystem.IsMacOS()
            ? new YAPA.Avalonia.Platform.MacOS.MacPlacementGuard()
            : YAPA.Avalonia.Platform.Linux.X11.X11PlacementGuard.Create());
        // Every notice goes through the router: a bubble on the timer, or the desktop's own.
        services.AddSingleton<IDesktopNotifier>(sp => new NotificationRouter(DesktopIntegration.CreateNotifier(),
            sp.GetRequiredService<GeneralSettings>(), sp.GetRequiredService<AppNavigator>(), sp.GetRequiredService<SoundEffects>));
        services.AddSingleton(_ => DesktopIntegration.CreateSessionMonitor());
        services.AddSingleton<NotificationEffects>();
        services.AddSingleton<SessionEffects>();

        // ── Assistant ────────────────────────────────────────────────────────
        services.AddSingleton<YAPA.Avalonia.Assistant.AssistantSettings>();
        services.AddSingleton<YAPA.Avalonia.Assistant.SettingsCatalog>();
        services.AddSingleton<YAPA.Avalonia.Assistant.ChangeJournal>();
        services.AddSingleton<YAPA.Avalonia.Assistant.Scheduler>(sp => new YAPA.Avalonia.Assistant.Scheduler(
            sp.GetRequiredService<IPomodoroEngine>(), sp.GetRequiredService<IDesktopNotifier>(), sp.GetRequiredService<IClock>(),
            new AvaloniaTimer()));
        services.AddSingleton<YAPA.Avalonia.Assistant.AssistantMemory>(_ => new YAPA.Avalonia.Assistant.AssistantMemory());
        services.AddSingleton<TimerEventLog>(sp => new TimerEventLog(sp.GetRequiredService<IPomodoroEngine>(), sp.GetRequiredService<IClock>()));
        services.AddSingleton<YAPA.Avalonia.Assistant.TimerLooks>();
        services.AddSingleton<YAPA.Avalonia.Assistant.AppTools.Extras>();
        services.AddSingleton<YAPA.Avalonia.Assistant.AppTools>();
        services.AddSingleton<YAPA.Avalonia.Assistant.ClaudeAccount>(_ => new YAPA.Avalonia.Assistant.ClaudeAccount());
        services.AddSingleton<YAPA.Avalonia.Assistant.AssistantService>();
        services.AddSingleton<YAPA.Avalonia.Assistant.AssistantViewModel>();

        // ── Day journal ──────────────────────────────────────────────────────
        services.AddSingleton<YAPA.Avalonia.Journal.JournalSettings>();
        services.AddSingleton<YAPA.Avalonia.Journal.JournalStore>(_ => new YAPA.Avalonia.Journal.JournalStore());
        services.AddSingleton<YAPA.Avalonia.Journal.OffTheRecord>(sp => new YAPA.Avalonia.Journal.OffTheRecord(
            sp.GetRequiredService<YAPA.Avalonia.Journal.JournalStore>()));
        services.AddSingleton<YAPA.Avalonia.Journal.ActivityRecorder>(sp => new YAPA.Avalonia.Journal.ActivityRecorder(
            sp.GetRequiredService<IPomodoroEngine>(), sp.GetRequiredService<YAPA.Avalonia.Journal.JournalStore>(),
            sp.GetRequiredService<YAPA.Avalonia.Journal.JournalSettings>(), sp.GetRequiredService<YAPA.Avalonia.Journal.OffTheRecord>()));
        services.AddSingleton<YAPA.Avalonia.Journal.JournalService>(sp => new YAPA.Avalonia.Journal.JournalService(
            sp.GetRequiredService<IPomodoroRepository>(), sp.GetRequiredService<TimerEventLog>(), sp.GetRequiredService<IPomodoroEngine>(),
            sp.GetRequiredService<YAPA.Avalonia.Journal.JournalStore>(), sp.GetRequiredService<YAPA.Avalonia.Journal.JournalSettings>(),
            sp.GetRequiredService<YAPA.Avalonia.Assistant.ClaudeAccount>(),
            offRecord: sp.GetRequiredService<YAPA.Avalonia.Journal.OffTheRecord>(),
            memory: sp.GetRequiredService<YAPA.Avalonia.Assistant.AssistantMemory>()));

        _provider = services.BuildServiceProvider();
    }

    /// <summary>Instantiates the services that only listen to the engine, so they're wired before the first transition.</summary>
    public void StartEffects()
    {
        Resolve<Dashboard>();
        Resolve<SoundEffects>();
        Resolve<AmbienceEffects>();
        Resolve<NotificationEffects>();
        Resolve<SessionEffects>();
        // Listen from the first transition: the log records them, the scheduler acts on them.
        Resolve<TimerEventLog>();
        Resolve<YAPA.Avalonia.Assistant.Scheduler>();
        // Records during pomodoros from the first one; writes each day up as pomodoros complete.
        Resolve<YAPA.Avalonia.Journal.ActivityRecorder>();
        Resolve<YAPA.Avalonia.Journal.JournalService>();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _provider.Dispose();
    }
}
