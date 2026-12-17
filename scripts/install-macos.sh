#!/usr/bin/env bash
# Build YAPA 2 from source on a Mac and install it for this user (no sudo):
#   ~/Applications/YAPA 2.app        the app (Dock, Spotlight, Launchpad find it here)
#   ~/.local/bin/yapa2               the same CLI as on Linux (yapa2 --status --json, --start, --ask …)
#   ~/Library/LaunchAgents/io.github.yapa2.plist   start at login (skip with --no-login)
#
#   scripts/install-macos.sh [--no-login] [--start]
#
# Re-running upgrades in place: a running timer is saved, the app replaced, and the timer resumed.
# Settings and history live in ~/.config/YAPA2 and ~/.local/share/YAPA2, as on Linux, and are never touched.
set -euo pipefail

REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$REPO/YAPA.Avalonia/YAPA.Avalonia.csproj"
APP_NAME="YAPA 2"
APPS="$HOME/Applications"
APP="$APPS/$APP_NAME.app"
BIN="$HOME/.local/bin"
AGENT="$HOME/Library/LaunchAgents/io.github.yapa2.plist"

LOGIN=1
START=0
for arg in "$@"; do
    case "$arg" in
        --no-login) LOGIN=0 ;;
        --start) START=1 ;;
        -h|--help) sed -n '2,11p' "$0"; exit 0 ;;
        *) echo "unknown option: $arg" >&2; exit 2 ;;
    esac
done

[[ "$(uname -s)" == Darwin ]] || { echo "This installs the macOS app; on Linux use ./install.sh" >&2; exit 1; }
case "$(uname -m)" in
    arm64) RID=osx-arm64 ;;
    x86_64) RID=osx-x64 ;;
    *) echo "unsupported CPU: $(uname -m)" >&2; exit 1 ;;
esac
OUT="$REPO/out/$RID"

# ── .NET 8 SDK (global.json pins 8.0.4xx; Homebrew's dotnet-sdk is a newer major, so use Microsoft's installer) ──
DOTNET=""
for candidate in "$(command -v dotnet 2>/dev/null || true)" "$HOME/.dotnet/dotnet" /usr/local/share/dotnet/dotnet; do
    if [[ -n "$candidate" && -x "$candidate" ]] && (cd "$REPO" && "$candidate" --version >/dev/null 2>&1); then
        DOTNET="$candidate"; break
    fi
done
if [[ -z "$DOTNET" ]]; then
    echo "==> Installing the .NET 8 SDK into ~/.dotnet (Microsoft's dotnet-install.sh)"
    curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh
    bash /tmp/dotnet-install.sh --channel 8.0 --install-dir "$HOME/.dotnet" >/dev/null
    DOTNET="$HOME/.dotnet/dotnet"
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# ── A running instance quits first; a pomodoro or break in progress resumes afterwards ──
WAS_RUNNING=0
RESUME=""
if [[ -x "$BIN/yapa2" ]] && STATUS="$("$BIN/yapa2" --status --json 2>/dev/null)" && [[ "$STATUS" != *'"running":false'* ]]; then
    WAS_RUNNING=1
    case "$STATUS" in *'"phase":"Work"'*|*'"phase":"Break"'*) RESUME="--start" ;; esac
    echo "==> Quitting the running YAPA 2 (its timer is saved and restored after the upgrade)"
    "$BIN/yapa2" --quit >/dev/null 2>&1 || true
    for _ in $(seq 1 25); do "$BIN/yapa2" --status >/dev/null 2>&1 || break; sleep 0.2; done
fi
if pgrep -u "$USER" -x YAPA.Avalonia >/dev/null 2>&1; then
    echo "YAPA 2 is still running. Quit it (menu bar icon → Quit YAPA) and run this again." >&2
    exit 1
fi

# ── Build ──
echo "==> Building (Release, $RID, self-contained)…"
rm -rf "$OUT"
(cd "$REPO" && "$DOTNET" publish "$PROJECT" -c Release -r "$RID" --self-contained true \
    -p:DebugType=none -p:DebugSymbols=false -nologo -v:quiet -o "$OUT")

# ── The app bundle ──
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$PROJECT" | head -1)"
STAGE="$REPO/out/$APP_NAME.app"
rm -rf "$STAGE"
mkdir -p "$STAGE/Contents/MacOS" "$STAGE/Contents/Resources"
cp -R "$OUT"/. "$STAGE/Contents/MacOS/"
sed "s|@VERSION@|$VERSION|g" "$REPO/packaging/macos/Info.plist.in" > "$STAGE/Contents/Info.plist"
cp "$REPO/packaging/macos/YAPA2.icns" "$STAGE/Contents/Resources/YAPA2.icns"
# Signed, so macOS runs it on Apple Silicon and remembers its permissions (Accessibility, notifications)
# by a stable identity. Ad hoc by default; set YAPA_CODESIGN_IDENTITY to a certificate in your keychain to
# keep those permissions across rebuilds (an ad hoc signature changes with every build).
codesign --force --deep --sign "${YAPA_CODESIGN_IDENTITY:--}" --identifier io.github.yapa2 "$STAGE" >/dev/null

echo "==> Installing to $APP"
mkdir -p "$APPS"
rm -rf "$APP.new"
mv "$STAGE" "$APP.new"
rm -rf "$APP"
mv "$APP.new" "$APP"
# Let Launchpad and Spotlight see the new copy now.
/System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f "$APP" 2>/dev/null || true

# ── The CLI, under the same name as on Linux ──
mkdir -p "$BIN"
cat > "$BIN/yapa2" <<SHIM
#!/bin/sh
# yapa2: YAPA 2's command line (yapa2 --help). Talks to the running app over its socket.
# Started with nothing running, the app is opened through LaunchServices, so it lives on as an app of its own
# rather than as a child of this terminal.
exe="$APP/Contents/MacOS/YAPA.Avalonia"
# Questions and settings never start it (as on Linux), so they run here and ask it if it is there.
for arg in "\$@"; do
  case "\$arg" in --status|--settings|--title|--set|--help|-h|--version|--quit) exec "\$exe" "\$@" ;; esac
done
# Running: the rest goes to it too.
if "\$exe" --status >/dev/null 2>&1; then exec "\$exe" "\$@"; fi
exec /usr/bin/open -g -a "$APP" --args "\$@"
SHIM
chmod 755 "$BIN/yapa2"

# ── Start at login: the same LaunchAgent the app's "Launch at login" setting writes ──
if [[ $LOGIN == 1 && ! -e "$AGENT" ]]; then
    mkdir -p "$(dirname "$AGENT")"
    cat > "$AGENT" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>Label</key>
    <string>io.github.yapa2</string>
    <key>ProgramArguments</key>
    <array>
        <string>/usr/bin/open</string>
        <string>-g</string>
        <string>-a</string>
        <string>$APP</string>
    </array>
    <key>RunAtLoad</key>
    <true/>
    <key>ProcessType</key>
    <string>Interactive</string>
</dict>
</plist>
PLIST
    echo "==> YAPA 2 starts at login (turn off in its Settings, or System Settings → General → Login Items)"
fi

command -v ffmpeg >/dev/null 2>&1 || [[ -x /opt/homebrew/bin/ffmpeg ]] || \
    echo "note: ambience recordings and internet radio need ffmpeg: brew install ffmpeg"
case ":$PATH:" in *":$BIN:"*) ;; *) echo "note: $BIN is not on your PATH; add it to use the yapa2 command." ;; esac

if [[ $WAS_RUNNING == 1 || $START == 1 ]]; then
    echo "==> Starting YAPA 2${RESUME:+ and resuming your timer}"
    /usr/bin/open -a "$APP" --args $RESUME
fi

echo
echo "Installed YAPA 2. Open it from Spotlight or ~/Applications, or run: yapa2   (yapa2 --help for commands)"
echo "For Your day's window titles, allow YAPA 2 in System Settings → Privacy & Security → Accessibility when asked."
