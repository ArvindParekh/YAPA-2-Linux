// YAPA 2's bridge to GNOME Shell. On Wayland an X11 client (YAPA runs under XWayland) can't see other
// windows, the pointer over them, or the shell's own chrome; the shell can. This exports three read-only
// questions on the session bus, answered only to YAPA's own process: window titles are exactly what
// Wayland keeps from other programs. Nothing here changes a window or the shell.

import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import Meta from 'gi://Meta';
import Shell from 'gi://Shell';
import * as Main from 'resource:///org/gnome/shell/ui/main.js';
import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';

const BUS_NAME = 'io.github.yapa2.Shell';
const OBJECT_PATH = '/io/github/yapa2/Shell';
const INTERFACE = `
<node>
  <interface name="io.github.yapa2.Shell1">
    <property name="ApiVersion" type="u" access="read"/>
    <method name="GetFocus">
      <arg type="s" name="wmClass" direction="out"/>
      <arg type="s" name="appId" direction="out"/>
      <arg type="s" name="title" direction="out"/>
      <arg type="u" name="pid" direction="out"/>
      <arg type="b" name="desktop" direction="out"/>
    </method>
    <method name="GetPointer">
      <arg type="i" name="x" direction="out"/>
      <arg type="i" name="y" direction="out"/>
      <arg type="u" name="modifiers" direction="out"/>
    </method>
    <method name="GetChrome">
      <arg type="a(iiii)" name="rects" direction="out"/>
    </method>
  </interface>
</node>`;

// The executables allowed to ask: the installed app, and a development build.
const ALLOWED = ['yapa2', 'YAPA.Avalonia'];

class Bridge {
    constructor() {
        // Unique bus names are never reused, so a caller once checked stays checked.
        this._callers = new Map();
    }

    get ApiVersion() {
        return 1;
    }

    GetFocusAsync(_params, invocation) {
        this._whenAllowed(invocation, () => {
            const w = global.display.focus_window;
            let wmClass = '', appId = '', title = '', pid = 0, desktop = false;
            if (w) {
                wmClass = w.get_wm_class() ?? '';
                title = w.get_title() ?? '';
                pid = Math.max(0, w.get_pid());
                desktop = w.get_window_type() === Meta.WindowType.DESKTOP;
                const app = Shell.WindowTracker.get_default().get_window_app(w);
                appId = (app?.get_id() ?? '').replace(/\.desktop$/, '');
            }
            invocation.return_value(new GLib.Variant('(sssub)', [wmClass, appId, title, pid, desktop]));
        });
    }

    GetPointerAsync(_params, invocation) {
        this._whenAllowed(invocation, () => {
            const [x, y, modifiers] = global.get_pointer();
            invocation.return_value(new GLib.Variant('(iiu)', [Math.round(x), Math.round(y), modifiers]));
        });
    }

    GetChromeAsync(_params, invocation) {
        this._whenAllowed(invocation, () => {
            // The chrome that takes clicks: the top bar, the dock (Ubuntu Dock / Dash to Dock add
            // theirs the same way). Tracked by the layout manager; it has no public list of them.
            const rects = [];
            for (const tracked of Main.layoutManager._trackedActors ?? []) {
                const actor = tracked.actor;
                if (!tracked.affectsInputRegion || !actor || !actor.visible || !actor.mapped)
                    continue;
                const [x, y] = actor.get_transformed_position();
                const [width, height] = actor.get_transformed_size();
                if (width >= 1 && height >= 1)
                    rects.push([Math.round(x), Math.round(y), Math.round(width), Math.round(height)]);
            }
            invocation.return_value(new GLib.Variant('(a(iiii))', [rects]));
        });
    }

    _whenAllowed(invocation, answer) {
        const sender = invocation.get_sender();
        const known = this._callers.get(sender);
        if (known === true) {
            answer();
            return;
        }
        if (known === false) {
            this._refuse(invocation);
            return;
        }
        Gio.DBus.session.call(
            'org.freedesktop.DBus', '/org/freedesktop/DBus', 'org.freedesktop.DBus', 'GetConnectionUnixProcessID',
            new GLib.Variant('(s)', [sender]), new GLib.VariantType('(u)'), Gio.DBusCallFlags.NONE, 1000, null,
            (connection, result) => {
                let allowed = false;
                try {
                    const [pid] = connection.call_finish(result).deep_unpack();
                    const exe = GLib.file_read_link(`/proc/${pid}/exe`);
                    allowed = ALLOWED.includes(GLib.path_get_basename(exe));
                } catch (_e) {
                    allowed = false;
                }
                this._callers.set(sender, allowed);
                if (allowed)
                    answer();
                else
                    this._refuse(invocation);
            });
    }

    _refuse(invocation) {
        invocation.return_dbus_error('org.freedesktop.DBus.Error.AccessDenied', 'Only YAPA 2 may ask.');
    }
}

export default class YapaExtension extends Extension {
    enable() {
        this._bridge = new Bridge();
        this._exported = Gio.DBusExportedObject.wrapJSObject(INTERFACE, this._bridge);
        this._exported.export(Gio.DBus.session, OBJECT_PATH);
        this._name = Gio.bus_own_name_on_connection(Gio.DBus.session, BUS_NAME, Gio.BusNameOwnerFlags.NONE, null, null);
    }

    disable() {
        if (this._name) {
            Gio.bus_unown_name(this._name);
            this._name = 0;
        }
        this._exported?.unexport();
        this._exported = null;
        this._bridge = null;
    }
}
