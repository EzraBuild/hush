# Status

Updated 30 December 2026. **v1 is built** (issues #1 to #14 closed). What's left needs a real call or a decision from Ezra.

## Done
- Competition checked: [COMPETITION.md](COMPETITION.md). Nothing does the whole job; the free, open-source slot is empty.
- Repo `EzraBuild/hush` (public since 2026-12-24), `main` protected (PRs only).
- v1 issues #1 to #14 under the `v1` milestone.
- CI (build with warnings as errors, format check, unit tests) and `scripts/merge`.
- Spike 1, detection: go. The privacy registry no longer updates on Windows 11 25H2, so Hush reads Core Audio sessions (mic) and the Media Foundation sensor monitor (camera) instead. Both are live, event-driven and name the app. [spikes/01-detection.md](spikes/01-detection.md)
- Spike 2, mute: go. Mute takes 0.8 to 6.2 ms; outside unmutes are undone in under 7 ms; new or returning mics are muted in about 2 ms. Hush mutes all mics by default. "Talking while muted" can't work with a hardware mute, so it's out of v1. [spikes/02-mute.md](spikes/02-mute.md)
- Spike 3, bar: go. Hidden from screen captures (0 vs 3,160 pixels). With software rendering the bar uses 12.9 MB in Task Manager (GPU rendering: 78.8 MB). Windows' fullscreen signal misses browser fullscreen, so Hush uses its own rule. [spikes/03-bar.md](spikes/03-bar.md)
- #5 App shell and detection: tray icon, one instance, live mic and camera detection by event, names (Teams, WhatsApp, Slack, Zoom, Discord, browsers, "Meet in Chrome"), call timer with a 5 s grace, rebuild after sleep. Idle: 13.5 MB in Task Manager, 0.000% CPU.
- #6 Global mute: Ctrl+Alt+Shift+M mutes every mic (or the default only); falls back to a free key if taken; keeps you muted if something else unmutes; follows device changes; push-to-talk and push-to-mute; optional app shortcut (Zoom, Teams, Meet, Slack). Key to mute in a call: 3.2 ms (budget 30 ms).
- #7 Floating bar: LIVE/MUTED, apps, camera, level meter, call timer; top centre, drag and snap, remembers its spot per monitor; hidden outside calls, in fullscreen apps and from screen shares (all optional); click-through; dark and light. Settings saved to %APPDATA%\Hush\settings.json. Screenshots in docs/screenshots. In a call: ~23 MB in Task Manager, 0.2-0.6% CPU while live; 0.00% outside calls.
- #8 Feedback: quiet mute/unmute sounds made in code (no audio files), the bar pulses on every change and peeks outside calls, "Kept you muted" on the bar when something unmutes you, optional red border on every screen while the camera is on (hidden from screen shares). "Talking while muted" is out (spike 2).
- #9 Tray, settings, start with Windows: tidy tray menu; a Settings window (numbered sections, keyboard-first, visible focus, dark and light) where every change applies and saves at once; mute key capture with clash detection and a one-click free alternative; push-to-talk tested live (Right Ctrl); start with Windows via the user's Run key (only synced for installed copies); a second launch opens Settings; Hush.exe --quit closes it cleanly; push-to-talk releases its mute on quit.
- #10 Calendar: paste a private ICS link (Google secret address, Outlook published calendar); stored encrypted (DPAPI) with an encrypted offline copy; refreshed every 5 min, on wake and when the network returns; recurrences and time zones (IANA and Windows names) via Ical.Net; Zoom, Meet and Teams join links found in conference fields, location or description. The bar shows "Design sync · in 2 min" with JOIN from 2 min before an online meeting; a notification 1 min before (click to join); next meeting and Join in the tray. Clear states: not connected, dead link, web page instead of a calendar, offline with the last copy.
- #11 lenso: when lenso's receiver is running (pid in %LOCALAPPDATA%\Lenso\runtime.json), Hush asks its local /api/status every 5 s; camera.in_use counts as camera on and the bar says LENSO, even though Windows' camera monitor can't see lenso's virtual camera. Reads only the port and pid, never the token. No lenso, no requests.
- #12 Installer and auto-update (Velopack 1.2.161): Hush-win-Setup.exe is 10.0 MB (2.8 MB update package), installs per user without admin to %LOCALAPPDATA%\Hush, Start menu shortcut, installs the .NET 8 Desktop Runtime if missing. Checks for updates a minute after start and daily (and from the tray), downloads in the background, installs on "Restart to update" or when Hush quits. Uninstall removes the startup entry. CI builds the installer and runs an install, update 0.1.0 to 0.1.1 and uninstall smoke test on every PR.
- #13 Tests and test matrix: docs/TESTING.md (per-app matrix, edge cases, budgets, coverage, a 10-minute check for Ezra). 181 unit tests; mute state machine 93.5% and ICS parsing 91.7% line coverage. Final budgets: 17.0 MB idle / 23.9 MB in a call, 0.000% idle CPU, 3.2 ms key in a call, 10.0 MB installer. Tests no longer write into the user's real log.

- #14 Landing page, README and launch drafts: `site/` (static, design language, real product renders, light and dark), checked headlessly at 1440, 1024 and 390 px with a clean console and no overflow; README with install, privacy and build steps; MIT LICENSE; drafts in docs/launch (GIF plan, Show HN, three subreddits, Product Hunt, X). Nothing deployed or posted.

- #29 Reminder, Join and wake-from-sleep: reminder logic moved to Core and unit-tested; Join refuses anything but https links on Zoom, Meet or Teams hosts; the wake-from-sleep rebuild passes on real devices mid-call (call keeps its start time, mute stays on, a returning mic comes back muted).
- #31 Code review fixes: 13 findings from a review of src/ fixed, each with a test or a live check (details in the PR). 215 unit tests.
- #33 Second review: six problems in the first review's fixes fixed (moved/cancelled meeting instances, names of just-exited apps, never unmuting a mic you muted yourself, Remove-calendar race, stale restore state, fallback key no longer saved). Chrome detection verified live. 223 unit tests.
- #35 Final review pass: a repeating event that can't be expanded no longer breaks the calendar (it threw an uncaught exception); protected processes on a reused PID are named afresh; a stale Settings warning clears. 226 unit tests.
- #37 Protected processes (System, csrss, lsass…) are no longer counted as exited when naming, so a reused PID can't inherit an old app's name. 228 unit tests.
- #39 Guided live check: `scripts/live-check.ps1` walks through each app's call and records what Hush saw from its log; Hush now logs each change between muted and live.
- #43 The repo is public (Ezra's call, 2026-12-24); that also unblocked CI, which had stopped when the private repo's free Actions minutes ran out. #41 fixed a timing race in the installer smoke test.
- v0.1.0 released on GitHub (https://github.com/EzraBuild/hush/releases/tag/v0.1.0): installer, portable zip, update package and feed; the download links serve the same bytes as the build. #45 The landing page is live at https://ezrabuild.github.io/hush/ (Pages workflow publishes site/ from main), checked at 1440, 1024 and 390 px with a clean console; Download goes straight to the installer; the Windows line says Windows 11 is tested and Windows 10 2004+ isn't yet.
- #49 Found in real use (hush.log, 2026-12-24): the Alt+Tab / Task View overlay counted as a fullscreen app, so the bar blinked off for a second each time you switched windows mid-call. Fixed; 230 unit tests. The same log shows Telegram detected and named in real use, and a wired headset plugged in and out without trouble.

## Not done
- The live per-app test matrix in docs/TESTING.md: one real call each in Zoom, Teams, Meet, Discord, Slack and WhatsApp, with a second device as the other person.

## Risks
- The first mute after the mic has been idle for a while can take ~48 ms on this laptop's Intel mic: the device waking, measured outside Hush too. In a call the mic is awake and the key takes ~3 ms.
- Win+Shift+A, Win+Alt+K, Ctrl+Alt+M and Win+Alt+M are already taken on a stock Windows 11 25H2 PC; the default is Ctrl+Alt+Shift+M.
- Detection in real Zoom, Teams, Discord, Slack and WhatsApp calls is not yet tested live (the method doesn't depend on the app; covered in the test matrix).
- A real Bluetooth profile switch and a real voice reaching each app while muted are not yet tested (simulated with a device disable and re-enable).
- Not yet tested live: clicking the bar keeps focus on the meeting window; dragging and snapping by hand; a second monitor and DPI other than 100% (this PC has one 100% monitor); exclusive-fullscreen games; PowerPoint desktop slideshows.
- Not verified live: the 1-minute reminder notification appearing and clicking JOIN. Their logic is now unit-tested (#29), and Join only opens https links on known meeting hosts.
- Private bytes are ~50 MB in a call (Task Manager memory ~23 MB). The budget is measured as Task Manager memory.

## What Ezra must do himself
- Run the 10-minute check: `powershell -ExecutionPolicy Bypass -File scripts\live-check.ps1`, one real call each in Zoom, Teams, Meet (Chrome and Edge), Discord, a Slack huddle and WhatsApp, with a phone as the other person. It records the results in docs/live-check-results.md.
- Decide when to post the launch drafts (docs/launch/). Before posting: run the live check (the posts say the key works in every app), record the GIF, and read each subreddit's rules. Posting needs your accounts. The repo is public, v0.1.0 is released and the site is live (2026-12-24).
- Code signing: the installer is unsigned, so SmartScreen warns on first run (the release notes and README say how to get past it). A code-signing certificate costs money; your call.
- Updates come from GitHub Releases of EzraBuild/hush. To ship an update: `scripts/package.ps1 -Version 0.1.1 -Output out/release-0.1.1`, then `gh release create v0.1.1` with Hush-win-Setup.exe, Hush-win-Portable.zip, the -full.nupkg, releases.win.json and RELEASES from that folder. Installed copies pick it up within a few hours.
