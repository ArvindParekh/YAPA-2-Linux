using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using YAPA.Avalonia.Audio.CoreAudio;
using YAPA.Avalonia.Journal;
using YAPA.Avalonia.Platform;
using YAPA.Avalonia.Platform.MacOS;
using YAPA.Avalonia.SingleInstance;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("macos")]

namespace YAPA.Avalonia.MacTests;

/// <summary>
/// The Objective-C, CoreFoundation, libproc, IOKit and AudioToolbox bindings, called for real: a wrong
/// signature here crashes or returns nonsense, which only shows on a Mac.
/// </summary>
[TestClass]
public class MacPlatformTests
{
    [ClassInitialize]
    public static void Init(TestContext _)
    {
        if (!OperatingSystem.IsMacOS()) Assert.Inconclusive("macOS only");
        Environment.SetEnvironmentVariable("YAPA_HOME", Path.Combine(Path.GetTempPath(), "yapa-mactests-" + Guid.NewGuid().ToString("N")[..8]));
    }

    [TestMethod]
    [Timeout(15000)]
    public void The_instance_socket_closes_while_its_accept_loop_waits()
    {
        // Closing a listening socket doesn't wake accept() on macOS, and .NET waits for it: quitting hung here.
        var path = Path.Combine("/tmp", "yapa-mactest-" + Guid.NewGuid().ToString("N")[..8] + ".sock");
        var channel = InstanceChannel.TryBecomePrimary(path);
        Assert.IsNotNull(channel);
        channel.RequestHandler = args => string.Join(",", args);
        Assert.AreEqual("--status,--json", InstanceChannel.Send(["--status", "--json"], path));

        var clock = Stopwatch.StartNew();
        channel.Dispose();
        Assert.IsTrue(clock.Elapsed < TimeSpan.FromSeconds(4), $"Dispose took {clock.Elapsed}");
        Assert.IsFalse(File.Exists(path));
        Assert.IsNull(InstanceChannel.Send(["--status"], path));
    }

    [TestMethod]
    public void Strings_round_trip_through_NSString()
    {
        using var pool = ObjC.Pool.Push();
        Assert.AreEqual("Pomodoro · 25 min ✓", ObjC.ToText(ObjC.NSString("Pomodoro · 25 min ✓")));
    }

    [TestMethod]
    public void The_process_list_has_this_process_and_its_executable()
    {
        var self = Environment.ProcessId.ToString();
        Assert.IsTrue(MacProcesses.Ids().Contains(self), "own pid missing from proc_listallpids");
        var path = MacProcesses.Program(self);
        Assert.IsNotNull(path);
        Assert.IsTrue(File.Exists(path), path);
    }

    [TestMethod]
    public void A_running_program_pauses_the_journal_by_its_path()
    {
        // This test host runs from a path with "dotnet" (or "testhost") in it, as Tor Browser's has "Tor Browser.app".
        var path = MacProcesses.Program(Environment.ProcessId.ToString())!;
        var part = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Last();
        Assert.IsTrue(PausingApps.AnyRunning([part]), $"{part} ({path}) not found running");
        Assert.IsFalse(PausingApps.AnyRunning(["Surely No Such App 12345"]));
    }

    [TestMethod]
    public void Session_state_reads_without_failing()
    {
        Console.WriteLine($"locked={MacSession.IsScreenLocked()} displayHeldAwake={MacSession.DisplayHeldAwake()}");
    }

    [TestMethod]
    public void Idle_time_and_the_front_window_are_read()
    {
        var source = MacActiveWindow.TryCreate();
        Assert.IsNotNull(source);
        var idle = source.Idle();
        Assert.IsNotNull(idle);
        Assert.IsTrue(idle >= TimeSpan.Zero);
        var window = source.Current();
        Console.WriteLine($"front: {window} (titles readable: {MacActiveWindow.CanReadTitles})");
        if (window != null) Assert.IsTrue(window.ProcessId > 0);
    }

    [TestMethod]
    public void The_pointer_is_somewhere()
    {
        var p = MacPointer.Read();
        Console.WriteLine($"pointer: {p}");
    }

    [TestMethod]
    public void The_clock_format_is_decided()
    {
        Console.WriteLine($"24h: {ClockFormat.Is24Hour}, now: {ClockFormat.ShortTime(DateTime.Now)}");
    }

    [TestMethod]
    public void An_audio_queue_plays_silence_and_drains()
    {
        using var stream = AudioQueueStream.TryOpen(48_000, 2, TimeSpan.FromMilliseconds(40), out var error);
        if (stream == null) Assert.Inconclusive($"no audio output here: {error}");
        var silence = new float[48_000 / 50 * 2]; // 20 ms
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < 25; i++) Assert.IsTrue(stream.Write(silence, out var e), e); // half a second
        Assert.IsTrue(stream.Drain(), "drain timed out");
        Console.WriteLine($"0.5 s of audio written and drained in {clock.ElapsedMilliseconds} ms, latency {stream.Latency}");
        // Written at most ~40 ms ahead: it took about as long as it lasts.
        Assert.IsTrue(clock.ElapsedMilliseconds >= 350, $"wrote too fast ({clock.ElapsedMilliseconds} ms): not blocking");
        for (var i = 0; i < 5; i++) Assert.IsTrue(stream.Write(silence, out var e), e);
        Assert.IsTrue(stream.Flush(), "flush failed");
    }

    [TestMethod]
    public void A_notifier_outside_a_bundle_falls_back_without_throwing()
    {
        using var notifier = new MacNotifier();
        notifier.ShowAsync(new DesktopNotification("YAPA test", "ignore me", [])).Wait(TimeSpan.FromSeconds(10));
        notifier.DismissAsync().Wait();
    }
}
