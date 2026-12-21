# The 10-second GIF

Goal: "press one key and you're muted in Zoom, Teams and Meet at once", with nothing faked.

Why it's honest: each meeting app shows its own live mic-level indicator for you (Zoom's mic icon fills, Teams' tile rings, Meet's bars move). Hush mutes the mic device, so all three indicators go flat together. The apps' mute buttons won't change (that's expected and true); the indicators are the proof.

## Setup

- 1920x1080, dark Windows theme, a clean desktop.
- Three windows tiled across the screen: Zoom (left), Teams (middle), Meet in Chrome (right), each in a test meeting (Zoom test meeting, Teams "Meet now", Meet "Start an instant meeting").
- Hush bar at top centre. In Settings, turn **off** "Hide the bar from screen shares and recordings" for the recording only.
- Turn on the keystroke overlay (PowerToys or any key viewer) so the key press shows.
- Record with ScreenToGif (or ShareX), 30 fps, then export at 15 fps, width 1200 px.

## Shots (10 s)

| Time | What happens |
| --- | --- |
| 0.0 to 3.0 s | Talk ("one, two, three"). All three apps' mic indicators move. Bar: **LIVE**, "Zoom, Teams and Meet in Chrome", meter moving, timer running. |
| 3.0 s | Press Ctrl+Alt+Shift+M (overlay shows the keys). |
| 3.0 to 6.5 s | Keep talking. All three indicators go flat at the same moment. Bar flashes, says **MUTED**. |
| 6.5 s | Press the key again. |
| 6.5 to 10 s | All three indicators come back. Bar: **LIVE**. |

Caption under the GIF: "One key. Every app. Hush mutes the mic itself."

Afterwards, turn "Hide the bar from screen shares" back on.
