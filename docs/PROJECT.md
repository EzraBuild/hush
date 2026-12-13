# Hush: never wonder "am I muted?" again

> **Kickoff prompt (paste into Claude Code, opened in this folder):**
> Read CLAUDE.md and PROJECT.md fully. First, check the competition listed in PROJECT.md and write docs/COMPETITION.md. If something already does exactly this well, stop and tell me. Otherwise, set up the private repo and CI as CLAUDE.md says, turn the v1 scope into GitHub issues, and do the risk spikes first. If a spike shows the idea can't work well, stop and tell me. If not, build v1 issue by issue, following every rule. When v1 is done, give me a short report.

## The idea

A small floating bar at the top of the Windows screen during calls. It shows:
- whether the mic is live or muted;
- whether the camera is on;
- which app is using them;
- how long the call has lasted.

One global key mutes the mic in every app: Zoom, Teams, Meet, Discord, Slack and WhatsApp. It also shows the next meeting from your calendar, with a Join button.

## Who it's for and the pain

Everyone in remote meetings. People ask "am I muted?" and "is my camera on?" all day. Every app has a different mute shortcut, and the one you need only works when that window is focused.

These need checking before they go in any marketing:
- PowerToys' Video Conference Mute was removed.
- Windows 11's call-mute shortcut (Win+Alt+K) only works in supported apps.

## The hook (one tweet)

"One key mutes you in every meeting app, and you can always see if you're live. Free for Windows."

## Competition (check first and write docs/COMPETITION.md)

These need checking:
- MicMute
- Krisp
- Mute Me (hardware)
- Mac-only tools like Shush and Mic Drop
- SoundSwitch
- Teams' own features
- Windows' built-in call mute

**Our angle:** for Windows, works in every app, a beautiful bar, free and open source.

## v1 scope

1. **The bar.**
   - Always on top, small, top centre. Draggable, and snaps to screen edges.
   - Hides automatically when no call is active.
   - Optional click-through.
   - Hides during fullscreen apps and presentations (optional).
2. **Detection.**
   - Which app is using the mic or camera: read the Windows privacy registry (CapabilityAccessManager ConsentStore, LastUsedTimeStart/Stop) for packaged and unpackaged apps. Watch for changes instead of heavy polling.
   - A tiny mic level meter, so you can see you're actually transmitting.
3. **Global mute.**
   - A configurable hotkey mutes the system mic through Core Audio (IAudioEndpointVolume), on the default capture device or optionally all of them. This works in every app.
   - Push-to-talk mode.
   - Optionally also send the app's own mute shortcut, so its UI matches. Measure how reliable this is.
4. **Feedback.**
   - A subtle sound on mute and unmute.
   - The bar flashes.
   - An optional red screen border while the camera is live.
   - Research item: warn when you're talking while muted. Check whether level metering still works when the device is muted.
5. **Next meeting.**
   - Connect a calendar with a private ICS URL (Google "secret address", Outlook "publish calendar"). No OAuth in v1.
   - Show "Design sync in 5 min" with a Join button that detects Zoom, Meet and Teams links.
   - A notification 1 minute before.
6. **The basics:** a tray menu, settings, start with Windows, and update checks.
7. **lenso:** if the lenso camera is active, show it on the bar.

## Not in v1

macOS, calendar OAuth, transcription or recording (never), and team features.

## Stack (suggested; check current docs)

- **App:** C# .NET 8, matching Ebb and Tidal's UI stack (WinUI 3 or WPF).
- **Audio:** NAudio or the Core Audio API.
- **Hotkeys:** RegisterHotKey for key combos, and a low-level keyboard hook for push-to-talk.
- **Calendar:** Ical.Net.
- **Installer:** Velopack (auto-update) or MSIX.
- **Secrets:** store the ICS URL with DPAPI.

## Hard parts (spike these first)

1. **Detection accuracy:**
   - new Teams (WebView2);
   - Meet in Chrome or Edge (shows up as the browser);
   - Discord;
   - WhatsApp desktop.
2. **Mute stays correct:**
   - when a headset is plugged in mid-call or the default device changes;
   - when a Bluetooth headset switches profiles;
   - when an app turns the mic back on.
3. **Always-on-top behaviour** with fullscreen games, PowerPoint slideshows and screen sharing.

## States and edge cases

- No mic.
- Several mics.
- A mic used by two apps at once.
- The hotkey clashes with another app (detect it and suggest another).
- The ICS URL is invalid or expired.
- Offline.
- Sleep and resume.
- Several monitors and DPI scaling.

## Privacy and security

- Audio is never recorded or sent anywhere.
- The ICS URL is stored locally and encrypted.
- No telemetry by default.
- Say all of this plainly in the README.

## Performance budgets

- Under 50 MB of RAM.
- Near-zero CPU when idle.
- The hotkey takes effect in under 30 ms.
- Small installer.

## Launch kit (drafts only, in docs/launch/)

- A 10-second GIF: press a key and you're muted in Zoom, Teams and Meet at once.
- A Show HN post.
- Reddit posts for r/Windows11, r/remotework and r/sysadmin. Check each subreddit's rules.
- Product Hunt copy and an X post.

## Definition of done

- A test matrix written to docs/TESTING.md, covering Zoom, new Teams, Meet (Chrome and Edge), Discord, Slack huddles and WhatsApp desktop. Detection correct, mute never wrong.
- Budgets met.
- Installer and auto-update work.
- Unit tests for the mute state machine and ICS parsing.
- docs/STATUS.md current.

## Suggested v1 issues (in order)

1. Repo, CI, checks and `scripts/merge`.
2. Spike: detection accuracy across apps.
3. Spike: mute correctness across device changes.
4. Floating bar UI and behaviour.
5. Mic and camera detection service.
6. Global mute and push-to-talk.
7. Feedback (sound, flash, camera border).
8. Calendar (ICS), next meeting and Join.
9. Tray, settings and start with Windows.
10. lenso integration.
11. Installer and auto-update.
12. Tests and test matrix.
13. Landing page, README and launch kit drafts.
