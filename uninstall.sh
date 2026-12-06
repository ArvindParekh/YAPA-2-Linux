#!/usr/bin/env bash
# Remove YAPA 2. Settings (~/.config/YAPA2) and history (~/.local/share/YAPA2)
# are kept unless --purge is given.
set -euo pipefail

PURGE=0
SYSTEM=0
for arg in "$@"; do
    case "$arg" in
        --purge) PURGE=1 ;;
        --system) SYSTEM=1 ;;
        *) echo "usage: $0 [--system] [--purge]" >&2; exit 2 ;;
    esac
done

command -v yapa2 >/dev/null 2>&1 && yapa2 --quit >/dev/null 2>&1 || true

if [[ $SYSTEM == 1 ]]; then
    sudo rm -rf /opt/yapa2 /usr/local/bin/yapa2 /usr/local/share/applications/yapa2.desktop
    sudo find /usr/local/share/icons/hicolor -name 'yapa2.*' -delete
else
    SHARE="${XDG_DATA_HOME:-$HOME/.local/share}"
    rm -rf "$(realpath -m "$SHARE/../lib/yapa2")" "$HOME/.local/bin/yapa2" "$SHARE/applications/yapa2.desktop"
    find "$SHARE/icons/hicolor" -name 'yapa2.*' -delete 2>/dev/null || true
fi
rm -f "${XDG_CONFIG_HOME:-$HOME/.config}/autostart/yapa2.desktop"

# The GNOME Shell extension: off, and gone.
EXT_UUID=yapa2@yetanotherpomodoroapp.github.io
if gsettings list-keys org.gnome.shell >/dev/null 2>&1; then
    CURRENT="$(gsettings get org.gnome.shell enabled-extensions)"
    if [[ $CURRENT == *"$EXT_UUID"* ]]; then
        gsettings set org.gnome.shell enabled-extensions \
            "$(python3 -c 'import ast,sys; l=[x for x in ast.literal_eval(sys.argv[1].replace("@as ","")) if x!=sys.argv[2]]; print(str(l))' "$CURRENT" "$EXT_UUID")"
    fi
fi
if [[ $SYSTEM == 1 ]]; then sudo rm -rf "/usr/local/share/gnome-shell/extensions/$EXT_UUID"
else rm -rf "${XDG_DATA_HOME:-$HOME/.local/share}/gnome-shell/extensions/$EXT_UUID"; fi

if [[ $PURGE == 1 ]]; then
    rm -rf "${XDG_CONFIG_HOME:-$HOME/.config}/YAPA2" "${XDG_DATA_HOME:-$HOME/.local/share}/YAPA2" "${XDG_CACHE_HOME:-$HOME/.cache}/YAPA2"
    echo "Removed YAPA 2 with its settings and history."
else
    echo "Removed YAPA 2. Settings and history were kept."
fi
