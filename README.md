# Hush

A small floating bar for Windows: always see whether you're live, and one key mutes you in every meeting app.

![The Hush bar: LIVE in Zoom with the camera on](docs/screenshots/bar-live-zoom-camera-dark.png)

- **See it.** During a call, a bar at the top of your screen shows whether your mic is live or muted, whether your camera is on, which app is using them, your mic level and how long the call has lasted. It disappears when the call ends.
- **One key.** <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>M</kbd> mutes your microphone itself, so Zoom, Teams, Meet, Discord, Slack, WhatsApp and every other app hear silence. The meeting window doesn't need to be in front.
- **Stays right.** If an app turns your mic back on while you're muted, Hush mutes it again and tells you. A headset plugged in mid-call starts muted too.
- **Push to talk** (hold Right Ctrl, or any key you pick) and push to mute.
- **Next meeting.** Paste your calendar's private iCal link; two minutes before an online meeting the bar shows it with a Join button.
- **Out of your way.** Hidden from screen shares, hidden in fullscreen apps and slideshows, never takes focus. About 17 MB of memory and no CPU when you're not in a call.

Windows 11 (tested on 25H2); Windows 10 version 2004 or later should work but isn't tested yet. Free and open source (MIT). Website: https://ezrabuild.github.io/hush/

## Install

Download [`Hush-win-Setup.exe`](https://github.com/EzraBuild/hush/releases/latest/download/Hush-win-Setup.exe) (from [Releases](https://github.com/EzraBuild/hush/releases/latest)) and run it. The installer isn't code-signed yet: if SmartScreen says "Windows protected your PC", click More info, then Run anyway. It installs for your user only (no admin), adds a Start menu shortcut, and installs the .NET 8 Desktop Runtime if your PC doesn't have it. Hush lives in the notification area; it updates itself.

To uninstall: Settings > Apps > Installed apps > Hush > Uninstall.

## Using it

| | |
| --- | --- |
| Mute or unmute | <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>Shift</kbd>+<kbd>M</kbd> (change it in Settings), or click LIVE / MUTED on the bar |
| Push to talk | Settings > Mode > Push to talk, then hold Right Ctrl |
| Show the bar outside a call | Click the tray icon |
| Settings | Right-click the tray icon > Settings… |
| Quit | Right-click the tray icon > Quit Hush, or run `Hush.exe --quit` |

If your mute key is already used by another app, Hush picks a free one and tells you, and Settings suggests alternatives.

## Privacy

- Hush never records your audio and never sends it anywhere. The level meter reads the volume Windows already reports.
- Your calendar link is stored only on your PC, encrypted with Windows (DPAPI). The last downloaded calendar is cached the same way.
- No telemetry, no account. The only network requests are your calendar link (every 5 minutes, if you connected one) and update checks to GitHub.

## How it works

- **Who's live:** Windows' audio sessions on every microphone (Core Audio) and Windows' camera activity monitor (Media Foundation), both by event. Apps are named from their package or file (Teams' WebView2 helpers still show as "Teams"). Browser tabs titled "Meet - …" show as "Meet in Chrome".
- **Mute:** the microphone device itself (`IAudioEndpointVolume`), on every mic by default. Changes Hush didn't make are noticed by event.
- **Calendar:** the private iCal link, read with Ical.Net (recurrences and time zones included).

The research behind these choices is in [docs/spikes](docs/spikes). Test results and the per-app matrix are in [docs/TESTING.md](docs/TESTING.md).

## Build from source

Needs Windows and the .NET 8 SDK.

```powershell
dotnet build -c Release            # warnings are errors
dotnet test -c Release             # 181 unit tests
dotnet format --verify-no-changes  # style
src\Hush.App\bin\Release\net8.0-windows\Hush.exe
```

Installer: `dotnet tool install -g vpk --version 1.2.161`, then `scripts/package.ps1 -Version 0.1.0`. CI builds it and runs an install, update and uninstall test on every pull request.

```text
src/Hush.Core/   detection, mute, calendar, lenso, settings: no UI, unit-tested
src/Hush.App/    WPF: the bar, tray, settings, installer hooks
tests/           xUnit
site/            the landing page (static HTML/CSS)
docs/            brief, competition, spikes, testing, status, launch drafts
```

## License

MIT. Geist and Geist Mono fonts are under the SIL Open Font License (`src/Hush.App/Fonts/OFL.txt`).
