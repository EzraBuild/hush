# Status

Updated 13 December 2026.

## Done
- Competition checked: [COMPETITION.md](COMPETITION.md). Nothing does the whole job; the free, open-source slot is empty.
- Private repo `EzraBuild/hush`, `main` protected (PRs only).
- v1 issues #1 to #14 under the `v1` milestone.
- CI (build with warnings as errors, format check, unit tests) and `scripts/merge`.
- Spike 1, detection: go. The privacy registry no longer updates on Windows 11 25H2, so Hush reads Core Audio sessions (mic) and the Media Foundation sensor monitor (camera) instead. Both are live, event-driven and name the app. [spikes/01-detection.md](spikes/01-detection.md)
- Spike 2, mute: go. Mute takes 0.8 to 6.2 ms; outside unmutes are undone in under 7 ms; new or returning mics are muted in about 2 ms. Hush mutes all mics by default. "Talking while muted" can't work with a hardware mute, so it's out of v1. [spikes/02-mute.md](spikes/02-mute.md)
- Spike 3, bar: go. Hidden from screen captures (0 vs 3,160 pixels). With software rendering the bar uses 12.9 MB in Task Manager (GPU rendering: 78.8 MB). Windows' fullscreen signal misses browser fullscreen, so Hush uses its own rule. [spikes/03-bar.md](spikes/03-bar.md)
- #5 App shell and detection: tray icon, one instance, live mic and camera detection by event, names (Teams, WhatsApp, Slack, Zoom, Discord, browsers, "Meet in Chrome"), call timer with a 5 s grace, rebuild after sleep. Idle: 13.5 MB in Task Manager, 0.000% CPU.
- #6 Global mute: Ctrl+Alt+Shift+M mutes every mic (or the default only); falls back to a free key if taken; keeps you muted if something else unmutes; follows device changes; push-to-talk and push-to-mute; optional app shortcut (Zoom, Teams, Meet, Slack). Key to mute in a call: 3.2 ms (budget 30 ms).

## Not done
- The v1 build (#7 to #14).

## Risks
- The first mute after the mic has been idle for a while can take ~48 ms on this laptop's Intel mic: the device waking, measured outside Hush too. In a call the mic is awake and the key takes ~3 ms.
- Win+Shift+A, Win+Alt+K, Ctrl+Alt+M and Win+Alt+M are already taken on a stock Windows 11 25H2 PC; the default is Ctrl+Alt+Shift+M.
- Detection in real Zoom, Teams, Discord, Slack and WhatsApp calls is not yet tested live (the method doesn't depend on the app; covered in the test matrix).
- A real Bluetooth profile switch and a real voice reaching each app while muted are not yet tested (simulated with a device disable and re-enable).
- Not yet tested live: clicking the bar keeps focus on the meeting window; exclusive-fullscreen games; PowerPoint desktop slideshows.

## What Ezra must do himself
- Nothing yet.
