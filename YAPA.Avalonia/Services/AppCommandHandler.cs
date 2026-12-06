using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using YAPA.Avalonia.Assistant;
using YAPA.Avalonia.Journal;
using YAPA.Avalonia.SingleInstance;
using YAPA.Avalonia.ViewModels;
using YAPA.Shared.Contracts;

namespace YAPA.Avalonia.Services;

/// <summary>Executes command-line commands, from the first launch or forwarded by later ones.</summary>
public sealed class AppCommandHandler(TimerViewModel vm, IAppNavigator navigator, SettingsCatalog catalog, PomodoroNamer namer)
{
    // Read by scripts and people: "+04:12" stays readable rather than "\u002B04:12".
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <returns>Text to print in the terminal that sent the commands, and its exit code.</returns>
    public CommandReply Execute(ParsedCommandLine line)
    {
        var output = new List<string>();
        foreach (var command in line.Commands)
        {
            switch (command)
            {
                case AppCommand.Show: navigator.ShowTimer(); break;
                case AppCommand.Hide: navigator.HideTimer(); break;
                case AppCommand.ToggleVisibility: navigator.ToggleTimerVisibility(); break;
                case AppCommand.Start: vm.Engine.Start(); break;
                case AppCommand.Pause: vm.Engine.Pause(); break;
                case AppCommand.Toggle: vm.ToggleCommand.Execute(null); break;
                case AppCommand.Stop: vm.Engine.Stop(); break;
                case AppCommand.Skip: vm.Engine.Skip(); break;
                case AppCommand.LongBreak: vm.Engine.StartLongBreak(); break;
                case AppCommand.ToggleAmbience: vm.ToggleAmbienceCommand.Execute(null); break;
                case AppCommand.Reset: vm.Engine.Reset(); break;
                case AppCommand.MarkDone: vm.Engine.MarkDone(); break;
                case AppCommand.Settings: navigator.ShowSettings(); break;
                case AppCommand.Statistics: navigator.ShowStatistics(); break;
                case AppCommand.Day: navigator.ShowDay(); break;
                case AppCommand.Assistant: navigator.ShowAssistant(); break;
                case AppCommand.Status: output.Add(StatusLine()); break;
                case AppCommand.StatusJson: output.Add(StatusJson()); break;
                case AppCommand.SettingsJson: output.Add(catalog.DescribeForScripts().ToJsonString(JsonOptions)); break;
                case AppCommand.Quit: navigator.Quit(); break;
                case AppCommand.Title:
                    var (named, message) = namer.Name(line.Title ?? "");
                    if (!named) return Refuse(output, message);
                    output.Add(message);
                    break;
                case AppCommand.Set:
                    if (Set(line.Changes) is { } refusal) return Refuse(output, refusal);
                    output.AddRange(line.Changes.Select(c => Plain(catalog.Get(c.Key))));
                    break;
            }
        }

        // A state-changing command answers with the new state, which is handy from a shortcut script.
        if (output.Count == 0 && line.Commands.Any(c => c is not (AppCommand.Show or AppCommand.Hide or AppCommand.Quit or AppCommand.Assistant)))
            output.Add(StatusLine());

        return new CommandReply(string.Join('\n', output));
    }

    /// <summary>What ran before the refusal is still reported; the refusal goes last, with its exit code.</summary>
    private static CommandReply Refuse(List<string> output, string why)
        => new(string.Join('\n', output.Append("yapa2: " + why)), CommandReply.Refused);

    /// <summary>
    /// Through the catalog, as Ask YAPA changes settings: every value is checked before any is set,
    /// so a script's bad value leaves nothing half applied.
    /// </summary>
    /// <returns>Why nothing was changed, or null when all of it was.</returns>
    private string? Set(IReadOnlyList<KeyValuePair<string, string>> changes)
    {
        // The catalog's messages are written for the model (its tool names, every choice described);
        // a script gets the command to look things up with, and the bare values.
        foreach (var (key, value) in changes)
        {
            var entry = catalog.Entries.FirstOrDefault(e => e.Key.Equals(key.Trim(), StringComparison.OrdinalIgnoreCase));
            if (entry == null) return $"there is no setting called \"{key}\" (yapa2 --settings --json lists them)";
            try
            {
                catalog.Validate(new JsonObject { [entry.Key] = value });
            }
            catch (ToolException) when (entry.Type == "choice")
            {
                return $"{entry.Key} can't be \"{value}\": it takes one of {string.Join(", ", SettingsCatalog.Choices(entry).Select(c => c.Value))}";
            }
            catch (ToolException e)
            {
                return e.Message;
            }
        }

        var request = new JsonObject();
        foreach (var (key, value) in changes) request[key.Trim()] = value;
        try
        {
            catalog.Apply(request, journal: null);
        }
        catch (ToolException e)
        {
            return e.Message;
        }
        navigator.RefreshSettings();
        return null;
    }

    /// <summary>The value as a script would compare it: strings bare, everything else as JSON.</summary>
    private static string Plain(JsonNode? value)
        => value is JsonValue v && v.TryGetValue<string>(out var s) ? s : value?.ToJsonString() ?? "";

    private string StatusLine()
    {
        vm.Refresh();
        return vm.Phase == PomodoroPhase.NotStarted
            ? $"Ready ({vm.CounterTooltip.ToLowerInvariant()})"
            : $"{vm.StatusText} {vm.TimeText}";
    }

    private string StatusJson()
    {
        vm.Refresh();
        var e = vm.Engine;
        return JsonSerializer.Serialize(new
        {
            running = true,
            phase = e.Phase.ToString(),
            pausedPhase = e.Phase == PomodoroPhase.Pause ? e.PausedPhase.ToString() : null,
            status = vm.StatusText,
            display = vm.TimeText,
            elapsed = e.Elapsed,
            remaining = e.Remaining,
            length = e.CurrentIntervalLength,
            pomodoro = e.Index,
            cycle = e.Cycle,
            longBreakNext = e.IsLongBreak,
            counter = e.Counter,
            overrun = e.Overrun,
            goal = vm.Goal.HasGoal
                ? new
                {
                    target = vm.Goal.Goal,
                    done = vm.Goal.Done,
                    finish = vm.Goal.Finish?.ToString("yyyy-MM-ddTHH:mm"),
                    finishWithoutLongBreaks = (vm.Goal.FinishWithoutLongBreaks ?? vm.Goal.Finish)?.ToString("yyyy-MM-ddTHH:mm"),
                }
                : null,
        }, JsonOptions);
    }
}
