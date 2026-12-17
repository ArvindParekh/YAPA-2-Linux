# YAPA 2 for Linux — engineering notes

YAPA 2 is a minimal, always-on-top Pomodoro timer. This repo is the Avalonia
port of the original Windows/WPF app (upstream: YetAnotherPomodoroApp/YAPA-2),
developed Linux-first (GNOME on X11 is the reference desktop).

## Layout

| Path | What |
|---|---|
| `YAPA.Shared/` | Platform-free core: pomodoro engine, settings store, contracts, statistics. No Avalonia references. |
| `YAPA.Avalonia/` | The app: windows, view-models, settings UI, platform integration. |
| `YAPA.Avalonia/Platform/` | OS integration. `Platform/Linux/` holds X11, PulseAudio, D-Bus code. Everything there must degrade to a no-op off Linux or when the service is missing. |
| `YAPA.Avalonia/Platform/MacOS/`, `Audio/CoreAudio/` | The macOS side of the same seams (AppKit, UserNotifications, AX, IOKit, libproc, AudioQueue through the Objective-C runtime). See `docs/macos.md`; tested on a Mac by `YAPA.Avalonia.MacTests` and `.github/workflows/macos.yml`. |
| `YAPA.Avalonia/Audio/` | Sound cues + background music. |
| `YAPA.Shared.Tests/`, `YAPA.Avalonia.Tests/` | MSTest + NSubstitute. |
| `packaging/` | Desktop entry, install/uninstall scripts. |

## Build, test, run

The SDK lives in `~/.dotnet` (not on PATH by default):

```bash
export PATH="$HOME/.dotnet:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet build YAPA.sln
dotnet test YAPA.sln
```

Run an **isolated** dev instance. It must never touch the user's real config,
history, or running timer:

```bash
YAPA_HOME=/tmp/yapa-dev dotnet run --project YAPA.Avalonia
```

`YAPA_HOME` relocates config, data, cache and the single-instance lock
(see `Platform/AppPaths.cs`). Without it, a second launch just forwards its
arguments to the user's running instance.

Seed the dev instance silent before it plays anything; external players (ffplay, pw-play)
do not honour `YAPA_SILENT_AUDIO`. Keys inside a component are unprefixed, and a wrong
key is silently ignored (that made a radio audition audible once). Check the Sounds page
reads 0% before touching anything:

```bash
mkdir -p /tmp/yapa-dev/config && echo '{"PomodoroEngine":{"Volume":0.0},"Ambience":{"Volume":0.0,"TickVolume":0.0}}' > /tmp/yapa-dev/config/settings.json
```

Per-machine settings (music paths, window position) live in `localSettings.json`.

## Rules of the road

- Never kill, restart or send commands to the user's installed instance
  (`/usr/local/lib/yapa2` or `~/.local/lib/yapa2`). Never write to `~/.config/YAPA2`
  or `~/.local/share/YAPA2`.
- Don't play audible test sounds; verify audio paths with silent buffers. The test suite
  sets `YAPA_SILENT_AUDIO=1`, which turns every player into a silent one.
- Test the real app, not just units. A feature is done only after it has been used
  end to end in a running instance (isolated `YAPA_HOME`, nested GNOME Shell for UI
  clicks). A binding loop in the ambience picker shipped because only the pieces were tested.
- The machine has 15 GB and runs GNOME, Claude, Slack and browsers. A nested gnome-shell
  plus build servers got the real GNOME Shell OOM-killed once. Check `free -h` first,
  and run `dotnet build-server shutdown` after building.
- Keep `YAPA.Shared` free of UI/platform dependencies so the engine stays unit-testable.
- Time in the engine is measured on a monotonic clock, so time asleep never counts as work.
  Wall-clock time is only used for timestamps of history records.
- History timestamps are stored as UTC. Convert to local time only when grouping by day.
- Settings changes apply immediately (no Save/Cancel). Persistence is debounced and atomic.
- Comments explain *why*, not *what*. File-scoped namespaces, nullable enabled in new code.

## The assistant (`YAPA.Avalonia/Assistant/`)

- One conversation = one `claude -p` process (stream-json in and out) plus an in-process MCP
  server (`McpServer`, HttpListener on 127.0.0.1, bearer token in a 0600 config file). Claude
  Code runs with `--tools ""`, `--strict-mcp-config` and `--setting-sources ""`: no shell, no files,
  none of the user's plugins, hooks or CLAUDE.md. Tools are in `AppTools`; settings go through
  `SettingsCatalog`, never raw keys.
- Every mutating tool runs inside `ChangeJournal`, which records history rows via
  `IPomodoroRepository.Changed`, settings via their old values, and the engine as a snapshot, so
  Undo reverts a whole request. A new mutating tool must be `Mutates = true`, plus
  `TouchesEngine` if it changes the timer.
- The model can't see the panel: tell it about UI-side changes with `AssistantService.Note`.
- Later actions live in `Scheduler` (scheduled.json), notes and past conversations in
  `AssistantMemory` (DataDirectory/assistant). Transitions go to `TimerEventLog` (table
  TimerEvents in Yapa.db), which `query_history` exposes as `events`.
- UI font: Geist, bundled (`App.UiFontUri`); timer windows pin Inter (`TimerFont`). Avalonia 12's
  TextBox placeholder part is `PART_Placeholder`, not `PART_Watermark`.
- Avalonia's `Color.ToString()` returns a name when one matches ("White"); the catalog writes
  colours as `#aarrggbb` so values compare. Looks (`TimerLooks`) store catalog-normalised values.
- The panel's card is capped (`Card.MaxHeight`) and the conversation is its `*` row, so whatever else grows (the
  prompt, up to six lines) takes height from the conversation. Never compute the conversation's height from a
  fixed chrome height: that's how a long prompt pushed out of the card. Answers render as `AnswerBlock`s, updated
  in place while streaming. To drive the panel end to end without the user's plan, use a fake `claude` that
  speaks stream-json and calls the MCP tools from `--mcp-config` (answer `auth status` with `loggedIn: true`).
- The orb's frames stop while its window is hidden and nothing restarts them on show: call
  `OrbControl.Resume()` whenever the panel opens.
- What a request is doing shows inline, last in its exchange (`Exchange.Status` → `StatusLine`), not in the
  caption by the orb: the eye is on the question and the prompt after sending. `StatusTicker` holds each step
  0.7 s so instant tools are still read, and drops a queued "Thinking" when the next step arrives.
- The panel closes on outside clicks through `X11PointerWatch` (polled XQueryPointer): clicks on
  the shell's top bar, dock or bare desktop never move focus, so deactivation alone misses them.
- `IDesktopNotifier` is `NotificationRouter`: reminder-category notices (the scheduler's) go to
  `NotificationBubble` on the timer, everything else to the D-Bus notifier. The bubble is
  `ShowActivated = false` and transient for the desktop anchor, so it neither steals focus nor
  ends Show Desktop.
- Settings window styles live in `Settings/SettingsStyles.axaml`: cards are `Border.card`, rows are
  `SettingRow`; hairlines between rows come from `:nth-child(n+2)` selectors, so keep rows direct
  children of the card's panel (or of an ItemsControl's panel).
- Sign-in (`ClaudeAccount`): YAPA's own `claude setup-token` token (DataDirectory/assistant,
  0600, passed as `CLAUDE_CODE_OAUTH_TOKEN`) comes first, Claude Code's own sign-in second. Claude Code's
  refresh token has a hard expiry and lapsed once overnight. `setup-token` and `auth login` only run on a
  TTY, so they go through `script(1)`. `ClaudeCli.Sanitize` drops variables inherited from a Claude Code
  session (`install.sh` restarts YAPA from whatever shell ran it), including the host's `ANTHROPIC_BASE_URL`.
  Never run either sign-in against the real `~/.claude` in tests: use a fake through `YAPA_CLAUDE`.
- The day journal (`YAPA.Avalonia/Journal/`, pure logic in `YAPA.Shared/Journal/`): `JournalService` builds
  a day from the history and event log (start = the WorkStarted before it, cycle = its WorkCompleted's),
  gathers evidence (`ClaudeCodeHistory`, `GitHistory`, `BrowserHistory`, `ActivitySpans`), and
  `JournalBuilder` matches it to pomodoros. `JournalPrompt` writes the request (redacted) and reads the
  `--json-schema` answer from `ClaudeOneShot`; `JournalStore` keeps write-ups keyed by each pomodoro's
  evidence fingerprint, so only changed pomodoros are rewritten (a background write follows each new one).
  Changing `JournalPrompt.Describe` changes every fingerprint: all days get rewritten when next opened.
- The journal covers the whole day: `JournalBuilder.OffTimer` turns evidence outside pomodoros into
  stretches (split after 20 quiet minutes), with negative ids from their start minute
  (`WorkBlock.OffTimerId`), written up alongside the pomodoros. `ActivityRecorder` samples on a thread-pool
  timer all day; away is 2 min idle unless `IdleInhibition` (GNOME SessionManager `IsInhibited(8)`, not
  locked) says a video is playing. While a `PauseFor` app runs (`PausingApps`, argv[0] of every process),
  it writes a `JournalStore.Paused` span, and `JournalService.WithoutPaused` drops every source's evidence
  in it. Skipped (`Ignored`) matches leave nothing, not even time. Without recorded windows (older days,
  Wayland) off-timer stretches are moments, not lengths: the prompt says so and the UI shows no length.
- Off the record and Forget (`OffTheRecord`, table OffRecord): ranges every source is filtered by in
  `JournalService.WithoutPaused`, with the Tor and adult-window `Paused` spans; a pomodoro (nearly) all in them is
  `JournalEntry.OffRecord`, kept and counted but never described or sent. `JournalService.Forget` adds the range
  first, then deletes spans (`DeleteSpans` cuts what crosses it), every stored line whose fingerprint changed, the
  day's and sessions' lines, titles of wholly covered pomodoros, the transcript index's copy (`Scrub`) and, if asked,
  Ask YAPA's conversations since; `JournalStore.Forget` (everything) keeps the ranges, since browsers still hold
  that time. Adult sites: `AdultSites` (embedded AdultSites.txt, curated from The Block List Project + Tranco; keep
  mainstream sites out of it). Spans are capped at `LongestSpan` (12 h) so day lookups stay index range scans.
  A flyout button that closes its flyout must close it after the click (posted): closing first detaches the
  button, its inherited DataContext and so its Command, which then never runs.
- Weeks: `JournalService.LoadWeek` reads each day with `Load` (up to today); `WeekPrompt` (Shared) builds one short
  request from the days' write-ups and titles, and `JournalWeeks` keeps the answer under the request's fingerprint.
  `WriteWeekAsync` writes stale past days first. `WeekStart` follows the locale's first day of the week.
- Infinite style animations run even on hidden elements and keep a window rendering: give the animated element its
  own `IsVisible` and select `[IsVisible=True]` in the animation's style (Your day sat at 18% of a core idle).
- Claude Code transcripts are 1.5 GB and append-only: they're indexed per file (CacheDirectory/journal,
  0700) and read on from the saved offset; only top-level fields are read, with `Utf8JsonReader`, since
  nested content contains strings like `"timestamp":`. Typed prompts are `turnOrigin` human (or absent)
  and not `promptSource` system. The desktop app forks conversations into several transcripts, so
  uses sharing a prompt are merged. Browser databases are locked by the browser: copy them, WAL too.
- Tests never reach the real `claude`: `TestAssembly` points `YAPA_CLAUDE` at nothing, and journal tests
  switch the home-reading sources off.
- Tools must refuse rather than guess when work is at stake (see `GuardWork`); prompt rules
  alone weren't enough. A real run once dropped a 27-minute paused pomodoro.
- `RequestAnimationFrame` runs the renderer every vsync even when nothing is drawn; the orb
  paces itself with a timer instead. On software rendering, the shader costs about 4 ms a frame.
- End-to-end test: the nested GNOME Shell. Seed history with real rows, double-click the timer,
  and type with an XTest helper. Never test against the user's own Claude conversations.
  Each request uses their plan.

## Desktop facts that drive design (GNOME / X11)

- On X11, GNOME Shell captures every click inside its stage input region, which
  includes the dock's whole container (e.g. 90% of the screen width), not just
  the visible icons. A window placed there loses clicks. `Platform/Linux/X11` watches
  that region and keeps the timer out of it.
- Mutter 46 never draws a compositor shadow on ARGB (transparent) windows, whatever
  their type; measured, and it matches mutter's `has_shadow()`. The timer is a plain
  NORMAL window. `_GTK_FRAME_EXTENTS` only matters for opaque visuals. UTILITY and DOCK
  window types were tried in earlier builds and broke focus, minimize, drag and right-click.
- Mutter deletes `_NET_WM_STATE` and `_NET_WM_DESKTOP` when a window is hidden.
  `WindowShellIntegration.Apply` re-sets them before every show (it is a property edit
  while the window is withdrawn) and after map (EWMH client messages).
- Subclassing an Avalonia control (other than Window) needs
  `StyleKeyOverride => typeof(BaseControl)`. Otherwise no control theme matches,
  and the control renders nothing. The actions menu shipped broken this way.
- Mutter ends Show Desktop when any new window maps, popups and tooltips included,
  except for DOCK windows and their transients. So the timer has no hover tooltips.
- A .NET `Process` disposed before it has been waited for is never reaped and stays a
  zombie. Kill, then `WaitForExit` and dispose off the audio thread (`RecordingGenerator`).
- Avalonia installs its own Xlib error handler. Anything chaining to the previous
  handler must hold it as a plain `Delegate`, because marshaling hands back
  Avalonia's delegate type.
