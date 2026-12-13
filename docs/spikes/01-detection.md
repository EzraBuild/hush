# Spike 1: detection accuracy

Issue #2. Run on 13 December 2026, Windows 11 Pro 25H2 (build 26200.10075), with two mics (Intel array, DroidCam Audio), a laptop camera and DroidCam Video. Tool: `spikes/probe` (`hushprobe`).

## Verdict: go, with a different method than the brief planned

- **The privacy registry is no longer reliable.** On this PC, `CapabilityAccessManager\ConsentStore` stopped changing: its newest entry is from 3 October 2026. While Edge held the mic and camera, no key was written or updated, and `RegNotifyChangeKeyValue` saw nothing. Windows now keeps usage in a `CapabilityUsageHistory` database under `C:\ProgramData`, which a normal user cannot read.
- **Mic: Core Audio sessions work, and work better.** Every app that records creates an audio session on a capture device, with its process ID and state. Events (`IAudioSessionNotification`, `IAudioSessionEvents`) arrive in the same millisecond the app starts or stops. We also learn **which mic** each app uses, and its **own level**.
- **Camera: Media Foundation's sensor activity monitor works.** `MFCreateSensorActivityMonitor` reports which process is streaming which camera, by event.

So Hush reads the live sources directly, with no polling. The registry is dropped.

## Measurements

| Test | Result |
| --- | --- |
| Registry: probe (unpackaged) opens the mic | no key created, no change seen |
| Registry: Edge opens mic and camera | no key created, no change seen |
| Mic session: probe starts capture at 17:27:52.269 | `Active` event at 17:27:52.269 (under 1 ms) |
| Mic session: probe stops at 17:27:55.298 | `Inactive` event at 17:27:55.298 (under 1 ms) |
| Mic session: Edge killed at 17:28:11.276 | `Inactive` at 17:28:12.317 (1.0 s, process teardown) |
| Camera: Edge streaming DroidCam Video | reported `msedge streaming=True` |
| Camera: Edge killed at 17:28:11.276 | `streaming=False` at 17:28:14.055 (2.8 s) |

Log from the mic latency test:

```text
17:27:52.078 MIC session created pid=2284 hushprobe state=Inactive on Microphone Array (Intel...)
17:27:52.269 MIC state pid=2284 hushprobe -> Active on Microphone Array (Intel...)
17:27:55.298 MIC state pid=2284 hushprobe -> Inactive on Microphone Array (Intel...)
17:27:55.389 MIC state pid=2284 ? -> Expired on Microphone Array (Intel...)
```

Per-app level from the session meter while Edge recorded: `Active pid=7096 msedge peak=0.0174`.

## How each app shows up

| App | How it records | What Hush sees | Name we show |
| --- | --- | --- | --- |
| Meet in Chrome | Chrome's audio process | `chrome.exe`, no package | "Chrome", plus "Meet" when a Chrome window title starts with `Meet - ` |
| Meet in Edge | Edge's audio process | `msedge.exe` (tested live) | "Edge", plus "Meet" the same way |
| New Teams | `ms-teams.exe` and WebView2 helpers | every Teams process, **including its WebView2 helpers**, carries package `MSTeams_8wekyb3d8bbwe` (checked live) | "Teams" |
| WhatsApp desktop | `WhatsApp.Root.exe` (WebView2) | package `5319275A.WhatsAppDesktop_cv1g1gvanyjgm` (checked live) | "WhatsApp" |
| Slack huddles | `Slack.exe` (Electron, packaged) | package `com.tinyspeck.slackdesktop_8yrtsj140pw4g` (checked live) | "Slack" |
| Discord | `Discord.exe` (Electron) | unpackaged, path changes with each version (`app-1.0.9192\Discord.exe`) | "Discord" (by file name, not path) |
| Zoom | `Zoom.exe` | unpackaged (`%APPDATA%\Zoom\bin\Zoom.exe`) | "Zoom" |

Rules that follow:
1. Name by **package family** first (WebView2 helpers inherit it), then by **exe name**, then by the file's description.
2. An unpackaged `msedgewebview2.exe`: walk up the parent processes to the host app.
3. Cache the name when a session first appears: once a process dies we can no longer look it up (seen as `?` above).
4. Count a camera only when `streaming=True`. Chrome briefly opened both cameras with `streaming=False` while listing devices.
5. Ignore the system sounds session (pid 0) and Hush itself.

## Edge cases

- **Two apps at once:** each has its own session; both are listed.
- **App crashes:** the mic session ends within about 1 s and the camera within about 3 s, without a "stop" from the app.
- **An app uses a different mic than the default:** visible, because sessions belong to a device. This decides the mute default (see spike 2).
- **Sleep, or the audio service restarts:** COM objects die. The detection service must rebuild its watchers on resume, on device changes and on any COM error.
- **Meet in a background tab:** only the active tab's title is visible, so we'd show "Chrome" rather than "Meet · Chrome". Acceptable: the app is still right.

## Not tested live in this spike

Zoom, Teams, Discord, Slack and WhatsApp were not put in real calls here. The method doesn't depend on the app: any app that records shows up as a session on a capture device. Each one is in the v1 test matrix (`docs/TESTING.md`, issue #13).
