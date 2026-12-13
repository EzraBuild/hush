# Spike 3: always-on-top bar

Issue #4. Run on 13 December 2026, Windows 11 Pro 25H2, one 1920x1080 monitor at 100%. Tool: `spikes/bar` (`barspike`), a 320x40 WPF window with the bar's window styles, logging its own memory, CPU and what's in the foreground.

## Verdict: go, with software rendering

| Question | Result |
| --- | --- |
| Keep the bar out of screen shares? | **Yes.** `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` succeeds on plain, layered and click-through windows. A screen capture of the bar's area found **0** bar pixels with it, **3,160** without. |
| RAM (budget under 50 MB) | **GPU rendering fails:** 78.8 MB in Task Manager (private working set), 118.5 MB private bytes. **Software rendering passes:** 12.9 MB in Task Manager, 41.0 MB private bytes. A 320x40 bar doesn't need the GPU. |
| Idle CPU | 0.13% with a once-a-second timer doing work. Hush's idle state has no timer at all (detection and mute are event-driven). |
| Out of Alt+Tab and the taskbar | `WS_EX_TOOLWINDOW` plus `ShowInTaskbar=false` (documented Windows behaviour); styles confirmed on the live window (`exstyle=0x8000088`). |
| Clicking the bar doesn't steal focus | `WS_EX_NOACTIVATE` set and confirmed on the live window. A live click test was **skipped**: the PC was in use, and simulating a click moves the real mouse. To check in the bar issue (#7). |
| Detect fullscreen apps | **Windows' own signal isn't enough.** `SHQueryUserNotificationState` stayed at 5 (normal) while Edge was fullscreen. A maximized window with an auto-hiding taskbar also covers the whole monitor, so "covers the monitor" alone is wrong too. |

## Evidence

```text
control-noexclude      magenta pixels sampled: 3160
plain-exclude          magenta pixels sampled: 0     affinity=0x11
layered-exclude        magenta pixels sampled: 0     affinity=0x11
clickthrough-exclude   magenta pixels sampled: 0     affinity=0x11
layered-noexclude      magenta pixels sampled: 3160

gpu       privateWS=78.8MB ws=144.5MB privateBytes=118.5MB cpu=0.13%
software  privateWS=12.9MB ws=75.6MB  privateBytes=41.0MB  cpu=0.13%

17:42:41.790 quns=5 fgCoversMonitor=False fg="... - Google Chrome"
17:42:42.798 quns=5 fgCoversMonitor=True  fg="Meet - probe-test ... - Microsoft Edge"   <- Edge fullscreen
```

## Decisions for the build

1. `RenderOptions.ProcessRenderMode = SoftwareOnly` for the whole app.
2. The bar is a plain (not layered) borderless window; it becomes layered only when click-through is on. Rounded corners come from Windows 11's DWM.
3. Hidden from screen shares by default (setting to show it).
4. Fullscreen rule: hide when Windows reports busy, D3D fullscreen or presentation mode (`QUNS` 2, 3, 4), **or** the foreground window covers its whole monitor, isn't maximized (`IsZoomed`), and isn't the desktop or taskbar. Checked on foreground changes (`SetWinEventHook`), only while the bar would be shown. Unit-tested as a pure function.
5. Re-assert topmost on foreground changes, so another topmost window can't bury the bar for long.

## Not tested here

- Exclusive-fullscreen D3D games (no game installed); covered by `QUNS_RUNNING_D3D_FULL_SCREEN`.
- PowerPoint slideshows (PowerPoint not installed). A slideshow is a non-maximized window covering the monitor, so the rule above catches it; PowerPoint on the web runs in a fullscreen browser, which was tested.
- Screen share in Zoom, Teams and Meet. They capture with Windows' capture APIs, which honour the same flag as the GDI capture tested here. In the v1 test matrix.
