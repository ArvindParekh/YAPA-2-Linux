# YAPA 2 on macOS

The same app as on Linux, built from the same source: same timer, themes, companion, sounds, ambience,
Ask YAPA, Your day, statistics and CLI. Only the layer that talks to the operating system differs, and it
lives beside the Linux one (`YAPA.Avalonia/Platform/MacOS/`, `YAPA.Avalonia/Audio/CoreAudio/`), chosen at
runtime with `OperatingSystem.IsMacOS()`. Nothing on the Linux path changed.

## Install

On the Mac, from a clone of this branch:

```bash
scripts/install-macos.sh          # builds, installs ~/Applications/YAPA 2.app, ~/.local/bin/yapa2, start at login
scripts/install-macos.sh --start  # …and open it now
```

It installs the .NET 8 SDK into `~/.dotnet` if there isn't one (Homebrew's `dotnet-sdk` is a newer major
than `global.json` allows). Optional: `brew install ffmpeg` for ambience recordings and internet radio, and
Claude Code (`~/.local/bin/claude` or Homebrew) for Ask YAPA and the journal write-ups. Re-running upgrades
in place and resumes a running pomodoro, as `install.sh` does on Linux.

### Bringing your data from Linux

Settings and history use the same paths on macOS as on Linux, so copying them over is all it takes (quit
YAPA on both sides first):

```bash
# on Linux
tar czf yapa2-data.tgz -C ~ .config/YAPA2 .local/share/YAPA2
# on the Mac
tar xzf yapa2-data.tgz -C ~
```

`localSettings.json` is per machine (music folders, window position): leave it out, or expect to point the
music folders at their Mac locations and drag the timer where you want it once.

### Permissions macOS will ask for

| Permission | Asked when | What it's for |
|---|---|---|
| Notifications | first notice | interval endings with their buttons (Skip break, Start pomodoro…) |
| Accessibility | Your day records windows (on by default) | the title of the window in front; without it, only the app is known |
| Screen Recording | never asked; optional | a second way to read window titles if Accessibility is off |

An ad hoc signature changes with every build, and macOS ties Accessibility to the signature, so after
rebuilding it may ask again. To avoid that, sign with a certificate of your own:
`YAPA_CODESIGN_IDENTITY="My Cert" scripts/install-macos.sh`.

## What maps to what

| Linux | macOS | Where |
|---|---|---|
| X11 always-on-top, skip taskbar, all workspaces | NSWindow floating level + full-screen auxiliary, Spaces collection behaviour, Cmd+\` cycling | `MacWindow` |
| X11 input shape (clicks through the shadow margin and the companion's perch) | `ignoresMouseEvents` switched by pointer position, polled at 30 Hz only near the window | `MacWindow.ClickThrough` |
| Desktop anchor (stays through Show Desktop) | Stationary collection behaviour (Mission Control and Show Desktop leave it) | `MacWindow.SetStationary` |
| "Show in taskbar" | the app's activation policy: Dock icon and Cmd+Tab, or menu-bar only (LSUIElement) | `MacWindow.SetShowInDock` |
| Dock/top-bar avoidance (GNOME Shell input region) | each screen's bounds minus its working area (menu bar, Dock), same nudge code | `MacPlacementGuard` |
| D-Bus notifications with actions | UserNotifications (UNUserNotificationCenter) with categories; `osascript` outside the bundle | `MacNotifier` |
| D-Bus screen lock (GNOME ScreenSaver, logind) | `CGSessionCopyCurrentDictionary` polled every 2 s | `MacSessionMonitor` |
| GNOME idle inhibitor ("a video counts as being here") | IOKit `PreventUserIdleDisplaySleep` assertions | `MacSession.DisplayHeldAwake` |
| X11 `_NET_ACTIVE_WINDOW`, WM_CLASS, title; XScreenSaver idle | NSWorkspace frontmost app, AX focused-window title (or CGWindowList), `CGEventSourceSecondsSinceLastEventType` | `MacActiveWindow` |
| `/proc/*/cmdline` (Tor Browser pauses the journal) | libproc `proc_listallpids` / `proc_pidpath` | `MacProcesses`, `PausingApps` |
| PulseAudio simple API (cues, ticks, generated ambience) | AudioQueue, same blocking stream contract | `Audio/CoreAudio/AudioQueueStream` |
| pw-play/paplay/ffplay for music | `afplay` for files, Homebrew `ffplay` for radio streams | `PlayerCommands` (already there) |
| XQueryPointer (the companion's eyes) | `NSEvent.mouseLocation` | `MacPointer` |
| gsettings clock-format | `AppleICUForce24HourTime` / `AppleICUForce12HourTime` | `ClockFormat` |
| XDG autostart entry | LaunchAgent `io.github.yapa2` opening the app through LaunchServices | `Autostart` |
| xdg-open | open | `Opener` |
| tray (StatusNotifierItem) | menu-bar item (Avalonia's NSStatusItem) | unchanged |
| app grid relaunch shows the timer | Dock/Finder reopen shows the timer | `App` (IActivatableLifetime) |
| — | App Nap kept off, so a hidden timer isn't throttled | `MacApp` |

Paths are unchanged: `~/.config/YAPA2`, `~/.local/share/YAPA2`, `~/.cache/YAPA2`; the CLI socket and
short-lived copies go in `$TMPDIR` (macOS's per-user temporary folder) where Linux uses `$XDG_RUNTIME_DIR`.
Familiar reads the same files and runs the same `yapa2 --status --json`.

## What differs, and why

- **Notification persistence.** Banner or alert is the person's choice per app in System Settings →
  Notifications; an app can't ask for "stays until dismissed". Choose *Alerts* for YAPA 2 to get the Linux
  behaviour for interval endings.
- **Sleep events.** Not reported (the Linux code used logind's PrepareForSleep). Nothing needs it: the
  engine's monotonic clock already stops while the Mac sleeps, and the lock screen is reported.
- **Wayland and the GNOME Shell extension** don't apply; nothing replaces them because AppKit gives the same
  information directly.
- **Clicking outside the Ask YAPA panel** closes it through the window losing key status, which on macOS
  is what every click elsewhere does; the X11 pointer watch isn't needed.
- **Window titles** need Accessibility. Until it's allowed, Your day records the app without the title.

## Testing

- `dotnet test YAPA.Avalonia.MacTests` on a Mac calls every native binding for real (NSString round trip,
  libproc, IOKit, CoreGraphics session, AudioQueue playing and draining silence, the notifier's fallback).
  It is not in `YAPA.sln`, so the Linux suite is unchanged; on Linux it reports everything skipped.
- `.github/workflows/macos.yml` (on demand: a commit message with `[mac ci]` pushed to `macos`) builds and tests on
  `macos-latest`, runs `scripts/install-macos.sh`, starts the installed app on a scratch `YAPA_HOME`, drives
  it with `yapa2 --status --json` / `--start` / `--quit`, and uploads screenshots and the zipped app.
