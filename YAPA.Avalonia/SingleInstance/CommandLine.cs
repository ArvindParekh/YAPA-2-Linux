using System;
using System.Collections.Generic;
using System.Linq;

namespace YAPA.Avalonia.SingleInstance;

public enum AppCommand
{
    Show,
    Hide,
    ToggleVisibility,
    Start,
    Pause,
    Toggle,
    Stop,
    Skip,
    LongBreak,
    ToggleAmbience,
    Reset,
    MarkDone,
    Settings,
    Statistics,
    Day,
    Assistant,
    Status,
    StatusJson,
    Quit,

    /// <summary>Name the running or most recent pomodoro (<see cref="ParsedCommandLine.Title"/>).</summary>
    Title,

    /// <summary>Every setting the catalog exposes, with its value and what it accepts.</summary>
    SettingsJson,

    /// <summary>Change settings (<see cref="ParsedCommandLine.Changes"/>).</summary>
    Set,
}

public sealed record ParsedCommandLine(IReadOnlyList<AppCommand> Commands, IReadOnlyList<string> Unknown, bool Help, bool Version)
{
    /// <summary>The value given to <c>--title</c>; empty clears the pomodoro's title.</summary>
    public string? Title { get; init; }

    /// <summary>Each <c>--set key value</c>, in order.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Changes { get; init; } = [];

    /// <summary>Arguments that can't be run as given (a <c>--set</c> without its value).</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Commands that only make sense against a running timer. Launching the app
    /// just to answer them would be wrong: a status-bar script polling
    /// <c>--status</c> must not start YAPA, nor a script setting a value.
    /// </summary>
    public bool IsQueryOnly => Commands.Count > 0 && Commands.All(c => c is AppCommand.Status or AppCommand.StatusJson or AppCommand.Quit
        or AppCommand.Title or AppCommand.SettingsJson or AppCommand.Set);
}

/// <summary>The running instance's answer to a forwarded command line: what to print, and the exit code.</summary>
public sealed record CommandReply(string Text, int ExitCode = 0)
{
    public const int Refused = 2;

    // Arguments and output never contain NUL, so a leading one can't be mistaken for printed text,
    // and a successful reply stays plain text for older clients.
    public string ToWire() => ExitCode == 0 ? Text : $"\0{ExitCode}\n{Text}";

    public static CommandReply FromWire(string wire)
    {
        if (!wire.StartsWith('\0')) return new CommandReply(wire);
        var newline = wire.IndexOf('\n');
        return newline > 1 && int.TryParse(wire.AsSpan(1, newline - 1), out var code)
            ? new CommandReply(wire[(newline + 1)..], code)
            : new CommandReply(wire.TrimStart('\0'), 1);
    }
}

public static class CommandLine
{
    private static readonly Dictionary<string, AppCommand> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["show"] = AppCommand.Show,
        ["hide"] = AppCommand.Hide,
        ["toggle-window"] = AppCommand.ToggleVisibility,
        ["start"] = AppCommand.Start,
        ["resume"] = AppCommand.Start,
        ["pause"] = AppCommand.Pause,
        ["toggle"] = AppCommand.Toggle,
        ["stop"] = AppCommand.Stop,
        ["skip"] = AppCommand.Skip,
        ["long-break"] = AppCommand.LongBreak,
        ["ambience"] = AppCommand.ToggleAmbience,
        ["reset"] = AppCommand.Reset,
        ["mark-done"] = AppCommand.MarkDone,
        ["settings"] = AppCommand.Settings,
        ["stats"] = AppCommand.Statistics,
        ["statistics"] = AppCommand.Statistics,
        ["day"] = AppCommand.Day,
        ["journal"] = AppCommand.Day,
        ["ask"] = AppCommand.Assistant,
        ["assistant"] = AppCommand.Assistant,
        ["status"] = AppCommand.Status,
        ["quit"] = AppCommand.Quit,
        ["exit"] = AppCommand.Quit,
    };

    public const string Usage = """
        Usage: yapa2 [command] [--json]

        With no command, starts YAPA 2 or brings the running timer to the front.

        Timer:     --start  --pause  --toggle  --stop  --skip  --long-break  --reset
                   --mark-done         count a pomodoro and its break done off the timer
        Sound:     --ambience          switch the rain / ticking on or off
        Windows:   --show  --hide  --toggle-window  --settings  --stats
                   --day               what you did today, pomodoro by pomodoro
                   --ask               open the assistant (also: double-click the timer, or "/")
        Scripting: --status [--json]   print the running timer's state
                   --title "<text>"    name the running or most recent pomodoro ("" clears it)
                   --settings --json   every setting, its value and what it accepts
                   --set <key> <value> change a setting (repeatable); prints the new value
                   --quit              quit the running instance
                   Scripting commands never start YAPA: closed, they exit with 3.

        Bind `yapa2 --toggle` to a keyboard shortcut (GNOME Settings → Keyboard →
        Custom Shortcuts) to start and pause from anywhere.
        The original /start style also works.
        """;

    public static ParsedCommandLine Parse(IEnumerable<string> args)
    {
        var list = args as IReadOnlyList<string> ?? args.ToList();
        var commands = new List<AppCommand>();
        var unknown = new List<string>();
        var changes = new List<KeyValuePair<string, string>>();
        var errors = new List<string>();
        string? title = null;
        bool help = false, version = false, json = false;

        for (var at = 0; at < list.Count; at++)
        {
            var raw = list[at];
            var arg = raw.TrimStart('-', '/');
            if (arg.Length == 0) continue;

            switch (arg.ToLowerInvariant())
            {
                case "h" or "help" or "?":
                    help = true;
                    continue;
                case "v" or "version":
                    version = true;
                    continue;
                case "json":
                    json = true;
                    continue;
                // Values are taken as given, even when they start with "-" or "/" or are empty ("" clears).
                case "title":
                    if (at + 1 < list.Count)
                    {
                        title = list[++at];
                        if (!commands.Contains(AppCommand.Title)) commands.Add(AppCommand.Title);
                    }
                    else errors.Add("--title needs the text: --title \"<text>\" (\"\" clears it)");
                    continue;
                case "set":
                    if (at + 2 < list.Count)
                    {
                        changes.Add(new(list[at + 1], list[at + 2]));
                        at += 2;
                        if (!commands.Contains(AppCommand.Set)) commands.Add(AppCommand.Set);
                    }
                    else
                    {
                        errors.Add("--set needs a key and a value: --set <key> <value> (see --settings --json)");
                        at = list.Count; // what's left was meant as its key, not as commands
                    }
                    continue;
            }

            if (Map.TryGetValue(arg, out var command)) commands.Add(command);
            else unknown.Add(raw);
        }

        if (json)
        {
            // --json says how to answer: the settings list when that was asked for, else the status.
            var settings = commands.IndexOf(AppCommand.Settings);
            var status = commands.IndexOf(AppCommand.Status);
            if (settings >= 0) commands[settings] = AppCommand.SettingsJson;
            else if (status >= 0) commands[status] = AppCommand.StatusJson;
            else commands.Add(AppCommand.StatusJson);
        }

        return new ParsedCommandLine(commands, unknown, help, version) { Title = title, Changes = changes, Errors = errors };
    }
}
