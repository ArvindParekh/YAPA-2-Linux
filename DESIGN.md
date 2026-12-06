# YAPA 2 — the redesign

This is the redesign on the `redesign` branch: what it is, why it looks the way it does,
and where things live. `./preview.sh` runs it next to the installed app, on a copy of
your settings and history.

## What changed

| Before | After |
|---|---|
| Three themes; the classic big-digit timer by default | **Studio**: one card. A status line, the time, one button. Since then, 36 designed themes in seven layouts and 28 palettes; Classic and Motivational are still there. |
| Separate windows for Your day, Statistics and Settings | **One hub window**: a sidebar with *Your time* (Today, Week, Insights) and *Settings*, a breadcrumb, a live mini timer at the foot. |
| Ask YAPA: a chat panel | **The command bar**: one field that runs any action, and asks YAPA anything else. |
| Each window with its own palette | **One design system** (`YAPA.Avalonia/Design/Theme.axaml`) that every surface draws from. |

## Principles

1. **Monochrome, except for meaning.** Everything is a near-black zinc scale. Colour shows
   up in one place only: the timer's state. Focus is ember, rest is mint, held is amber,
   and off the record is violet. When something is coloured, it is telling you something.
2. **The timer is a glance.** At rest the card shows the state, the time and the one next
   step. Skip, stop and the window's buttons wait for the pointer. A hairline along the
   bottom is the progress, in the state's colour.
3. **Keyboard first, mouse never punished.** Every action is reachable from the command
   bar (`/` on the timer, `Ctrl K` in the hub). Navigation chords work as in Linear (`G T`,
   `G W`, `G I`, `G S`). Keycaps are shown wherever a key works.
4. **Hairlines, not boxes.** Surfaces step up in lightness by a few percent. Separation
   comes from 6–10% white lines and spacing, not borders and shadows. Shadows are for
   things that float: the timer, the command bar, menus.
5. **One window per job.** The timer floats; everything you *read* lives in the hub;
   everything you *do* is one keystroke away in the command bar.

## Tokens

Defined once in `Design/Theme.axaml`; use `{StaticResource …}`.

| Group | Tokens |
|---|---|
| Surfaces (darkest first) | `Canvas` #09090B · `Sunken` #0C0C0F · `Surface` #111114 · `Raised` #18181C · `Overlay` #1E1E23 |
| Lines | `Line` 6% white · `LineStrong` 10% · `LineFocus` 25% |
| Fills | `FillSubtle` 3% · `FillHover` 6% · `FillActive` 9% |
| Text | `Text1` #EDEDEF · `Text2` #A1A1AA · `Text3` #71717A · `Text4` #4C4C55 |
| State | `Focus` #FF6A3D · `Rest` #34D3A0 · `Hold` #F5B544 · `Quiet` #9B8AFB, each with a `…Soft` 14% tint |
| Shadows | `ShadowCard` (a lift) · `ShadowFloat` (a floating panel) |

Radii: 6 controls · 8–10 rows · 14 cards · 16–18 floating panels. Spacing on a 4 px grid.

**Type.** Geist for words and Geist Mono for keys, counts and code (both are bundled).
The timer's digits use Geist with tabular figures (`+tnum`), not Geist Mono: the
monospace colon leaves a gap in the middle of the time. Classes: `display`, `h1`, `h2`,
`body`, `small`, `eyebrow`, `mono`.

**Components** are opt-in classes, so older surfaces keep their look until they're
ported: `Button.primary` (white on black, the one thing to press), `.secondary`, `.quiet`,
`.square`; `Border.kbd`, `.panel`, `.well`, `.hairline`, `.pill`. Menus everywhere are
Fluent's own controls, retoned through Fluent's resource keys (`MenuFlyout…`), so the
behaviour stays stock.

## Surfaces

**Timer themes** (`Themes/`, `Windows/ThemedTimerWindow`). Studio is now one of 36 designed
themes, each a *layout* (a face, `Themes/Faces/*Face.axaml`), a *palette* (`TimerPalettes`) and
a type treatment (`TimerThemes`), tuned together. Seven layouts: the Card (Studio's status line,
time and round button), the Capsule (a pill, progress as a ring round its button), the Ring (a
dial: solid, sixty ticks or dots), Floating digits (no plate), the Bar (a slim strip the progress
fills), Blocks (a colour slab, ten segments, a dot per pomodoro) and the Terminal (a prompt, a
block cursor, an ASCII bar). Twenty-eight palettes, from Graphite (Studio's) to Paper, Snow,
Braun, Signal (the surface is the state's colour), Nord, Catppuccin, Rosé Pine, Tokyo Night,
Gruvbox, Dracula and phosphor screens. Any palette goes on any layout (Appearance → Colours);
picking a theme brings its own back.

How it fits together: `ThemeResources.Build` turns a theme and palette into the resources a face
draws from (`TText1`, `TButton`, `TDigitFont`, …), set on the face's host, so a new theme is a
new dictionary and, if the layout changed, a new face: never a new window. `TimerFace` is
everything a face shows (the state's word and colour, the time, counts, goal, note, progress),
live from the timer or a fixed sample for the gallery, so previews are the real faces.
`TabularText` gives any font tabular digits (Instrument Serif has none). The window keeps a
transparent margin for the shadow, and an X11 input shape lets clicks there through; it scales
with the Size setting and its height follows the face. A theme change or a growing face keeps
the timer on its corner of the screen (`WindowPlacement.Anchored`). `T` on the timer goes to the
next theme (Shift back); the command bar knows every theme by name; Ask YAPA has
`appearance.theme` and `appearance.palette`. A contrast test holds every palette to 4.5:1 for
its text, which is how Mint ended up with dark numerals and Signal with deeper colours.

**The companion** (`Companion/`, behaviour in `YAPA.Shared/Companion/CompanionBrain`, looks in `Companion/Art`).
A small character that sits on the timer's top edge, in every theme (Classic and Motivational too). Five to
choose from (Settings → Appearance → Companion, Ask YAPA's `companion.character`, or "dog companion" in the
command bar):

- **Line** (the default): a one-stroke figure in the timer's own text colour, so it belongs to every theme. It
  types on a laptop while you focus, holds a coffee on breaks; a potted plant beside it grows with your hours.
- **Cat**: a cream cat, tail over the edge. Kneads the notebook while you work, tea on breaks, a loaf at
  night; its collar gets a bell, then a flower behind the ear.
- **Dog**: a golden floppy-eared puppy. Studies the notebook with you, chews a bone on breaks with its tail
  going; a collar, a tag, then a bandana.
- **Eyes**: just a pair of eyes on the edge, lidded in the card's own colour (they follow Signal's changing
  surface), so the timer itself seems to look. No stack, no growth.
- **Pip**: the first one, a peach gumdrop whose sprout grows.

Whichever it is, it lives the timer's day: works along with a pomodoro, rests on breaks, cheers when an
interval ends, holds still when paused, and sleeps at night or after 40 idle minutes. Finished pomodoros
fly onto a stack of notebooks beside it (piles of six); its growth follows all the focus ever recorded
(stages at 10, 50, 150 and 400 h). Its eyes follow the pointer, a click makes it hop with a heart, and off
the record it wears shades.

How it's drawn: all vector, from the pose the brain gives each frame (pure, clocked from outside, unit
tested); a `CompanionArt` draws a pose its own way, given the timer's text and card colours. It is three layers (the character, the stack, a flying notebook) so a frame repaints as little as
it can, and it only redraws when the picture changed, moving in spurts (a couple of seconds of writing,
then a pause) rather than continuously. Breathing is only at rest. On software rendering that's about
1.5 redraws a second while writing; the window grows upward for it (`Perch`) and the X11 input region
lets clicks through the room around it.

**The graph** (`Graph/`, model and layout in `YAPA.Shared/Graph`). Your time → Graph (`G G`): everything
you've worked on as an Obsidian-style graph. Every written-up pomodoro is a node linked to its projects
(projects are hubs sized by their hours; names match regardless of case, spaces and punctuation), and to
the two pomodoros whose titles are most like its own, so threads hold together and project-less pomodoros
still find their kind. Zoomed out it's projects and hours; zoomed in, every title. Hover lights a node's
neighbours; a click opens a panel (a project's last twelve weeks, the projects it shares pomodoros with,
its latest pomodoros; a pomodoro's detail and "Open in Your day"); a double-click zooms to a project.
Search lights what matches (Enter goes there); Week / Month / All; "Watch it grow" replays the graph in
the order things happened, the totals counting up. Colours are per project, assigned in order of first
appearance over the whole history, so they hold in any range. The layout is d3-force's model (links,
Barnes–Hut repulsion, a weak pull to the middle, cooling) and stops when settled, so a still graph costs
nothing. It reads the journal's stored write-ups and the history: nothing is sent anywhere.

**Wrapped** (`Wrapped/`, numbers in `YAPA.Shared/Wrapped/WrappedStats`). Insights → Wrapped, or "wrapped"
in the command bar: a month or a year as eight portrait story cards. The hours (and against the period
before, or hours a day worked), where they went (a pomodoro on two projects gives each half), the hour and
the weekday you work best, your biggest day with its journal headline, your longest streak on a calendar,
the words of your titles, and a send-off in the top project's colour. Click the right of a card or press →
for the next. "Save these as images" writes each as 1080 × 1920 PNG to Pictures/YAPA Wrapped/(period).
Early in a month it opens on the month just gone. All local: nothing is asked of Claude.

**Hub** (`Hub/HubWindow`). It is the old Settings window, grown: a 248 px sidebar and a
content area with its own title bar (no system decorations; drag and double-click on the
bar, resize grips at the edges). Your day and Insights are now `UserControl`s
(`Journal/JournalView`, `Statistics/InsightsView`) hosted by DataTemplates. The mini
timer at the foot of the sidebar shows the state, the time and a scaled progress hairline.
Clicking it brings the timer back.

**Command bar** (`Assistant/AssistantWindow`, ranking in `Assistant/CommandPalette.cs`,
the actions in `Assistant/PaletteActions.cs`). The field is on top and the orb is its
mark. Under it is a list that depends on what you've typed:

- *Nothing typed:* the timer's next step, a few questions worth asking, then places.
  Timer first because Enter on it is cheap and undoable; Enter on a question spends a
  request.
- *Something typed:* actions whose title or keywords start with each typed word, best
  first. Ask YAPA is always on offer. A word or two that names an action ("pause",
  "week") puts the action first. A sentence, a question, or nothing to run puts asking
  first. Enter does the obvious thing either way.
- *In a conversation:* Enter replies. `/` brings the actions back without leaving the
  conversation.

Esc clears what's typed, then closes. The foot shows what the orb is doing and the keys
that work right now. It opens beside the timer, or over the hub when called from there.

**Your day and the week** (`Journal/JournalView`). Built for a glance. The day opens on
a card with a headline of a few words, one or two plain sentences, three big numbers
(focused, pomodoros, time at the computer that wasn't timed), the timeline and the top
few projects. Under it, everything done that day is one line each: time, title, project
and length. Lines are grouped by part of the day (Morning, Afternoon, Evening), and time
outside a pomodoro is a quieter grey line. A line opens to its one detail and what was
recorded. The week is the same card over one line per day. The write-ups follow the same
rules (`JournalPrompt.System`): everyday words, titles of at most 6 words, no tool or site
names, and project names reused from earlier days. `JournalPrompt.Style` is part of every
fingerprint, so a change of style rewrites each day once, when it's next opened.

## Wayland

YAPA stays an X11 app and runs under XWayland on a Wayland session (Avalonia 12.0 has no Wayland
backend, and native Wayland clients can't place themselves or stay on top). Mutter still runs its X11
window manager for XWayland clients, so keep-on-top, positioning, the transparent click-through margin and
Show Desktop all behave as on X11. What a Wayland session hides from an X11 client comes from YAPA's GNOME
Shell extension (`packaging/gnome-shell-extension`, Shell 46–50), over D-Bus (`ShellBridge`), answered
only to YAPA's own process: the window in front (Your day's recording), the pointer and its buttons (the
companion's eyes; closing the command bar on a click elsewhere) and the shell's clickable chrome (keeping
the timer out of the dock). Idle time comes from Mutter's IdleMonitor. `DesktopSources` picks X11 or the
bridge for the session. install.sh installs and turns the extension on (it starts at the next log-in; on
X11 it sits idle). Checked end to end in a nested Wayland GNOME Shell 46: the timer stays above a native
Wayland window, the command bar closes on a click in it, windows are recorded and the dock is avoided.
Fractional scaling on GNOME 50 is untested.

## Decisions worth knowing

- **Existing profiles move to Studio once.** The classic timer used to be the default, so
  older profiles store it whether or not anyone chose it. `AvaloniaThemeSettings` switches
  `YAPA 1.0` to Studio a single time (`StudioIntroduced`); a theme picked after that
  sticks.
- **Transparent windows render text in greyscale** (`TextOptions.TextRenderingMode=Antialias`).
  Subpixel antialiasing on an ARGB surface fringes against whatever is behind the window.
- **The hub handles its chords on the way down** (a tunnel handler). Your day has
  single-letter keys of its own: `W` toggles day and week, so `G W` from the week has to
  be caught before the page sees the `W`.
- **Progress bars scale rather than size.** The hub's mini-timer hairline is full width
  with `scaleX(progress)`, so it never depends on layout having run first.
- **The heatmap ramps the other way on dark.** More work is brighter, so busy days stand
  out instead of sinking into the background.
- **Names line up.** Statistics is now Insights everywhere (menu, tray, hub, keys), and
  Your day's calendar key moved from G to C, because G now starts a chord.

## Not done yet

- The Classic and Motivational timers keep their own looks. They're still there for
  anyone who prefers them, but they don't draw from the tokens.
- Settings pages use the retuned `SettingsStyles.axaml` palette, not the new components
  throughout.
- No light theme for the hub. The tokens are laid out so one could be added as a second
  dictionary. (The timer has light themes: Paper, Snow, Mist, Braun, Field, Latte, Dawn.)
