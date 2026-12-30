# Testing

Updated 21 December 2026. Hush 0.1.0 on Windows 11 Pro 25H2 (build 26200), one 1920x1080 monitor at 100%, Intel Smart Sound mic array + DroidCam Audio, laptop camera + DroidCam Video.

How each result was obtained:

- **Live**: run on this PC with real devices (see the spikes and PRs for logs).
- **CI**: run on a clean GitHub Windows runner on every PR.
- **Unit**: covered by `tests/Hush.Tests` (230 tests).
- **Not yet**: needs a real call with another person or device. See "Ezra's 10-minute check" below.

## Meeting apps

Hush doesn't talk to any meeting app. It reads Windows' own audio sessions (mic) and camera activity, and mutes the mic device itself. So detection and mute work the same way for every app; what differs per app is the name we show.

| App | Detected and named | Camera detected | Mute silences the app | Kept muted if the app unmutes | Bar hidden from its screen share | Own mute key (experimental) |
| --- | --- | --- | --- | --- | --- | --- |
| Zoom | Unit (named by `Zoom.exe`) · Not yet in a call | Not yet | Not yet | Not yet | Not yet | Not yet (Alt+A) |
| New Teams | Live: every Teams process, incl. WebView2 helpers, carries package `MSTeams_8wekyb3d8bbwe` → "Teams" · Not yet in a call | Not yet | Not yet | Not yet | Not yet | Not yet (Ctrl+Shift+M) |
| Meet in Chrome | **Live** (headless Chrome using the real mic and camera → "Chrome", cleared 0.2 s after it closed); "Meet in Chrome" from the tab title is Unit | **Live** | Not yet | Not yet | Not yet | Not yet (Ctrl+D) |
| Meet in Edge | **Live** (Edge using the real mic and camera → "Edge"); "Meet in Edge" from the title is Unit | **Live** | Not yet | Not yet | Not yet | Not yet (Ctrl+D) |
| Discord | Unit (named by `Discord.exe`, any version folder) · Not yet in a call | Not yet | Not yet | Not yet | Not yet | n/a (no documented key) |
| Slack huddles | Live: package `com.tinyspeck.slackdesktop` → "Slack" · Not yet in a huddle | Not yet | Not yet | Not yet | Not yet | Not yet (Ctrl+Shift+Space) |
| WhatsApp desktop | Live: package `5319275A.WhatsAppDesktop` → "WhatsApp" · Not yet in a call | Not yet | Not yet | Not yet | Not yet | n/a |
| Telegram desktop | **Seen in real use** (2026-12-24): Telegram's mic → "Telegram", bar shown 0.17 s later, cleared 5 s after the mic closed | Not yet | Not yet | Not yet | Not yet | n/a |
| Any other app (native, unpackaged) | **Live** (spike probe: shown 14 ms after it opened the mic) | n/a | **Live** (device meter 0 while muted) | **Live** (re-muted 0.4 to 6.4 ms after an outside unmute) | **Live** (GDI capture: 0 bar pixels) | n/a |

Why "mute silences the app" is likely to hold everywhere: Hush mutes the capture device (the same switch as Windows' Sound settings), so every app reading that mic gets silence. Spike 2 showed the device meter reads exactly 0 from the first sample after mute. What can't be shown on this laptop is a real voice reaching another person: its mic DSP cancels sound from the speakers, so a test tone can't stand in for a person.

## Mute correctness

| Case | Result | How |
| --- | --- | --- |
| Key mutes every mic | Pass | Live: both mics muted=True after Ctrl+Alt+Shift+M |
| Default mic only (setting) | Pass; a mic an app is recording from is muted too, whatever the setting | Unit + Live (app on the non-default DroidCam mic: muted by the key) |
| Another app unmutes while you're muted | Re-muted in 0.4 to 6.4 ms, "Kept you muted" on the bar | Live |
| Default mic changes mid-call | New default muted 2.4 to 2.8 ms after the event | Live (spike 2) |
| Headset plugged in / Bluetooth reconnects | New mic muted 2.1 ms after it became active | Live (simulated by disabling and re-enabling a mic) |
| Real Bluetooth profile switch | Not yet | Seen in real use: a wired EarPods headset plugged in and out (watched mics 2 → 3 → 2, new default picked up, no errors), but not during a call and not Bluetooth |
| A mic in use but unmuted while the default is muted | Shows LIVE | Unit |
| Mute fails (device refuses) | Bar stays LIVE; the next press tries again | Unit |
| Push-to-talk (Right Ctrl) | Muted at rest, live while held, muted on release | Live |
| Push-to-mute | Live at rest, muted while held | Unit |
| Quit in push-to-talk mode | Each mic gets back the mute state it had before Hush changed it (a mic you had muted stays muted) | Live (`Hush.exe --quit`) + Unit |
| Push-to-talk to push-to-mute | Goes live (push-to-talk's mute isn't kept); a held key doesn't carry over | Unit |
| Mic unplugged mid-call | Cleared from the live state at once | Live (disabling the mic an app was using) |

## Edge cases

| Case | Result | How |
| --- | --- | --- |
| No mic | Bar says NO MIC, the key does nothing harmful | Unit + rendered screenshot |
| Several mics | All muted by default; "live" judged on the mics in use | Live (2 mics) |
| A mic used by two apps | Both listed, one timer | Unit |
| Hotkey already taken | Falls back to a free key and says so; Settings shows why and offers a free key | Live (Win+Shift+A was taken on this PC) |
| ICS link wrong or expired | "Your calendar link no longer works… paste the new one" | Live (local server, 404) + Unit (401/403/410) |
| A moved instance of a repeating meeting | Replaces the original (no double listing) | Unit |
| A cancelled instance of a repeating meeting | Not listed, not reminded | Unit |
| A repeating event that can't be fully expanded (rule running past year 9999) | Its real instances and every other meeting still show; overrides still applied | Unit |
| ICS link over plain http | Refused (the private link would travel unencrypted) | Unit |
| ICS file can't be parsed | Not saved; says it couldn't be read | Unit |
| Calendar removed during a download | Stays removed; no cache written back | Unit |
| ICS link is a web page | "That link opened a web page, not a calendar" | Live + Unit |
| Offline | Keeps the last meetings and says from when | Unit (fake server); encrypted cache Live |
| Sleep and resume | The rebuild Hush runs on wake, run mid-call on real devices: the call keeps its start time, every mic stays muted, a mic that comes back is muted too | Live (no-UI harness running the real services). A real sleep cycle: Not yet |
| Audio service restart | Watchers rebuild on device changes and COM errors | Code path only |
| Several monitors and DPI | Placement stored per monitor as fractions; snap math | Unit only (this PC has one 100% monitor) |
| Fullscreen apps | Rule: Windows' busy/D3D/presentation state, or a non-maximized window covering the monitor | Unit + Live (Edge fullscreen seen; auto-hide taskbar not mistaken). The Alt+Tab / Task View overlay was mistaken for fullscreen in real use; excluded in #49 (Unit) |
| Second launch | Opens Settings; one instance | Live |
| Settings file corrupt | Defaults, old file kept as settings.bad.json, notification | Unit |
| lenso not installed / not running | No requests, nothing shown | Unit + Live (this PC) |
| lenso camera in use | Camera on, bar says LENSO, counts as a call | Live (fake receiver) + Unit |
| Meeting reminder | Once per occurrence, online meetings only, 45 to 75 s before start (30 s tick), not once you're a minute late | Unit |
| Join | Opens only https links on Zoom, Meet or Teams hosts (no look-alikes, no credentials in the URL) | Unit |
| Install, update, uninstall | 0.1.0 installs, finds and downloads 0.1.1, applies it on quit, uninstall removes files and the startup entry | **CI** (every PR) |

## Performance budgets

| Budget | Result | How |
| --- | --- | --- |
| Under 50 MB of RAM | **17.0 MB** idle, **23.9 MB** in a call (Task Manager memory, private working set). Private bytes: 41.8 MB idle, 49.3 MB peak in a call | Live, final build |
| Near-zero CPU when idle | **0.000%** over 30 s with no call; 0.009% just after a call | Live |
| CPU in a call (not budgeted) | 0.50% of all cores while live (level meter at 10 Hz), ~0.2% while muted | Live |
| Hotkey under 30 ms | **3.2 ms** in a call; 0.5 to 4.7 ms otherwise. The first mute after the mic has idled for minutes can take ~48 ms on this laptop's Intel mic: the device waking, measured with no Hush involved too | Live |
| Small installer | **10.0 MB** Setup.exe (framework-dependent; installs .NET 8 Desktop Runtime if missing); 2.8 MB update package | CI + local build |

## Unit tests

230 tests (`dotnet test`). Line coverage of the logic the definition of done names:

| Area | Line coverage |
| --- | --- |
| Mute state machine (`MuteStateMachine`) | 93.5% |
| ICS parsing (`CalendarParser`) | 91.7% |
| Next meeting (`NextMeeting`), join links (`JoinLinks`), link checks (`IcsLink`) | 100% |
| Live state (`LiveTracker`), naming (`AppNames`), hotkeys (`Hotkey`), bar text (`BarState`), geometry and fullscreen rule | 100% |
| Calendar service, lenso watcher, settings store | 76 to 93% |

Overall `Hush.Core` line coverage is 56.9%: the rest is Windows interop (Core Audio, Media Foundation) that only runs against real devices, and is covered by the live tests above.

## Ezra's 10-minute check

Needs: the installed Hush, a second device (phone) to join each call as the "other person", headphones on the phone so the PC mic doesn't hear it.

**Easiest:** run `powershell -ExecutionPolicy Bypass -File scripts\live-check.ps1` (or `-Apps Teams,Discord` for some). It walks you through steps 1–5 and 7 for each app, reads what Hush saw from its log (name, bar, mute, unmute, re-mute, clearing), asks only "does your phone hear you?" and "can you see the bar in the share?", and saves the results to `docs/live-check-results.md`. Tell Claude when it's done and the table above gets updated from it.

For each of Zoom, Teams, Meet in Chrome, Meet in Edge, Discord, a Slack huddle and a WhatsApp call:

1. Join a call from the PC and from the phone.
2. **Detection:** the bar appears with the right name ("Zoom", "Teams", "Meet in Chrome"…), the camera shows as CAM when you turn video on, and the timer runs.
3. **Mute:** press Ctrl+Alt+Shift+M and talk. The phone hears nothing; the bar says MUTED. Press again; the phone hears you; the bar says LIVE.
4. **Keep muted:** while muted in Hush, click the app's own unmute button. The bar says "Kept you muted" and the phone still hears nothing.
5. **Screen share:** share your screen; on the phone the bar isn't visible in the share.
6. Optional: turn on "Also press the meeting app's own mute key" in Settings and check whether the app's button follows Hush. Note how often it drifts.
7. Leave the call: the bar disappears about 5 seconds later.

Also worth a minute: a Bluetooth headset connecting mid-call (the new mic should come up muted if you were muted), and putting the PC to sleep and waking it during a call.

Record results in the table above (replace "Not yet").
