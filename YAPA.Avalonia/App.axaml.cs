using System;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using YAPA.Avalonia.Bootstrap;
using YAPA.Avalonia.Persistence;
using YAPA.Avalonia.Services;
using YAPA.Avalonia.SingleInstance;
using YAPA.Avalonia.Specifics;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia;

public partial class App : Application
{
    private static readonly TimeSpan RemoteCommandTimeout = TimeSpan.FromSeconds(2);

    public static AppBootstrapper? Bootstrapper { get; internal set; }

    /// <summary>The UI font, bundled: Geist (OFL).</summary>
    public const string UiFontUri = "avares://YAPA.Avalonia/Assets/Fonts/Geist#Geist";

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        var bs = Bootstrapper = new AppBootstrapper();

        // The timer is hidden to the tray routinely, so "last window closed"
        // must not end the app; AppNavigator.Quit shuts down explicitly.
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        if (OperatingSystem.IsMacOS()) YAPA.Avalonia.Platform.MacOS.MacApp.PreventAppNap();

        // Effects hang off engine transitions; resolve them before anything can start the timer.
        bs.StartEffects();
        _ = YAPA.Avalonia.Platform.Linux.DBus.ShellBridge.Shared?.LogStatusAsync();
        bs.Resolve<IPomodoroEngine>().Transitioned += t =>
            Trace.WriteLine($"[timer] {t} · {bs.Resolve<IPomodoroEngine>().Elapsed}s elapsed, pomodoro {bs.Resolve<IPomodoroEngine>().Index}");

        var navigator = bs.Resolve<AppNavigator>();
        var tray = bs.Resolve<SystemTrayService>();
        var commands = bs.Resolve<AppCommandHandler>();
        var snapshots = bs.Resolve<SnapshotService>();

        navigator.EnsureTimer();
        navigator.TimerShowingChanged += tray.SetTimerVisible;
        // macOS: clicking YAPA in the Dock or Finder, or opening the app again, asks the running one to show itself.
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            activatable.Activated += (_, e) =>
            {
                if (e.Kind == ActivationKind.Reopen) navigator.ShowTimer();
            };
        navigator.Quitting += snapshots.Save;
        navigator.Quitting += tray.Freeze;
        // A conversation's Claude Code process must not outlive the app.
        navigator.Quitting += () =>
        {
            bs.Resolve<YAPA.Avalonia.Assistant.AssistantViewModel>().Archive();
            bs.Resolve<YAPA.Avalonia.Assistant.AssistantService>().End();
        };

        var startup = Program.StartupCommandLine;
        var startHidden = bs.Resolve<GeneralSettings>().StartHidden || startup.Commands.Contains(AppCommand.Hide);
        if (!startHidden) navigator.ShowTimer();

        snapshots.Restore(resume: startup.Commands.Contains(AppCommand.Start));
        // Last session on an earlier day: whether to continue it is the user's call.
        bs.Resolve<NewDayPrompt>().AskIfWaiting();
        // Start after a resumed snapshot is a harmless no-op, so the list can run as is.
        var startupCommands = startup.Commands.Where(c => c is not AppCommand.Hide).ToList();
        if (startupCommands.Count > 0) commands.Execute(startup with { Commands = startupCommands });

        if (Program.Channel is { } channel)
        {
            channel.RequestHandler = args =>
            {
                var parsed = CommandLine.Parse(args);
                try
                {
                    if (parsed.Errors.Count > 0) return new CommandReply("yapa2: " + string.Join("\nyapa2: ", parsed.Errors), CommandReply.Refused).ToWire();
                    return Dispatcher.UIThread.InvokeAsync(() => commands.Execute(parsed))
                        .GetTask().WaitAsync(RemoteCommandTimeout).GetAwaiter().GetResult().ToWire();
                }
                catch (TimeoutException)
                {
                    return new CommandReply("yapa2: the running instance is busy", 1).ToWire();
                }
            };
        }

        // Session end (logout, shutdown) and SIGTERM land here; Quit already saved otherwise.
        desktop.ShutdownRequested += (_, _) => snapshots.Save();
        desktop.Exit += (_, _) =>
        {
            // Quit armed it already; a session end or SIGTERM gets here without Quit.
            YAPA.Avalonia.Diagnostics.ShutdownWatchdog.Arm();
            Trace.WriteLine("[app] exiting");
            var clock = Stopwatch.StartNew();
            bs.Dispose();
            Trace.WriteLine($"[app] services stopped in {clock.ElapsedMilliseconds} ms");
        };

        base.OnFrameworkInitializationCompleted();
    }
}
