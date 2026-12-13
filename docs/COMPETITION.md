# Competition

Checked on 13 December 2026. Prices and features come from each product's own site or store page unless marked otherwise.

## Verdict

Nothing already does this whole job on Windows. Plenty of tools mute the mic with one key, and a few show an overlay, but none of them combines:

- live mic **and** camera state,
- **which app** is using them,
- a call timer,
- one key that mutes every app, with push-to-talk,
- the next meeting with a Join button,
- free and open source.

The closest products each cover a slice. Hush's gap is real, so the build goes ahead.

## The two claims in the brief

| Claim | Status | Evidence |
| --- | --- | --- |
| PowerToys' Video Conference Mute was removed | **True.** Deprecated and removed in PowerToys 0.88.0 (January 2025). Microsoft's docs page is kept only for people on older versions. A request to bring it back (#37218) was closed. | [Microsoft Learn](https://learn.microsoft.com/windows/powertoys/video-conference-mute), [BetaNews](https://betanews.com/2025/01/30/microsoft-releases-powertoys-v0-88-0-killing-off-video-conference-mute-to-make-way-for-a-new-utility/), [Winaero](https://winaero.com/powertoys-0-88-adds-a-new-zoomit-tool-but-removes-conference-mute) |
| Windows 11's Win+Alt+K only works in supported apps | **True.** It launched for Teams only (2021). Discord users get "No supported apps in use for mic mute". Users also report it failing in new Teams. There is no public list of supported apps. | [Microsoft Teams blog](https://techcommunity.microsoft.com/blog/microsoft365insiderblog/mute-and-unmute-yourself-from-windows-taskbar-in-microsoft-teams/4226422), [Tech Community thread](https://techcommunity.microsoft.com/t5/microsoft-teams/windows-11-global-mute-windows-alt-k-not-working-in-new/td-p/4052383), [Discord forum](https://support.discord.com/hc/fr/community/posts/6558205626391-Win-Alt-K-support-for-Windows-11) |

Safe wording for marketing: "PowerToys dropped its conference mute in 2025, and Windows' own Win+Alt+K only works in apps that support it, mainly Teams."

## At a glance

| Product | Windows | Price | Open source | Mic state on screen | Camera state | Which app | Call timer | Mutes every app | Push-to-talk | Next meeting + Join |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **Hush (planned)** | Yes | Free | Yes | Yes | Yes | Yes | Yes | Yes | Yes | Yes |
| NotchPixel | Yes | $9.99 once | No | Not stated | No | No | Yes | Yes (Ctrl+Alt+M) | Not stated | Calendar, no Join stated |
| MicSwitch | Yes | Free | Yes, but **archived Jan 2023** | Yes (overlay) | No | No | No | Yes | Yes | No |
| SoundSwitch | Yes | Free | Yes (GPL-3.0) | Banner while muted | No | No | No | Yes (default or all mics) | No | No |
| MicMute (itsnateai) | Yes | Free | Yes (MIT) | Optional indicator | No | No | No | Yes | Yes | No |
| MuteDeck | Yes | Paid once, 7-day trial | No | Partly | Partly | No | No | Per app, falls back to the mic | Not stated | No |
| MuteMe | Yes | $24.99 to $39.99 **hardware** | No | Light on the device | No (coming) | No | No | Per app sync, "varies" | Yes | No |
| Krisp | Yes | No free plan (7-day trial) | No | No | No | No | No | Not its job | No | No |
| Mic Drop | **Mac only** | Free, paid Pro | No | Menu bar | No | No | No | Yes | Yes | No |
| Shush | **Mac only** | Paid | No | Menu bar | No | No | No | Yes | Yes | No |
| Teams' own features | Teams only | With Teams | No | In Teams | In Teams | n/a | In Teams | Teams only, and only when focused | Ctrl+Space (opt-in) | Teams calendar |
| Windows built-in | Yes | Free | No | Tray icon only while in use | Tray icon | Via Settings > Privacy | No | Win+Alt+K, supported apps only | No | No |

## Each one

### NotchPixel (closest paid product)
A "Dynamic Island" for Windows, sold in the Microsoft Store for $9.99 once. Its site says "Ctrl+Alt+M mutes your mic in every app at once, with a call timer on the island", and lists a calendar. It does not mention camera state, which app is using the mic, push-to-talk or a Join button. Closed source, paid. Its vendor publishes a round-up of 13 "Dynamic Island" apps for Windows; NotchPixel is the only one there with a call timer and a mute key. A few others (Smart Notch, the Windhawk Island mod, V-Notch) show generic mic and camera dots, and none names the app.
Sources: [notchpixel.com](https://notchpixel.com/), [vendor round-up](https://notchpixel.com/guides/dynamic-island-for-windows).

### MicSwitch (closest free product, now dead)
Free, system-wide hotkey, overlay, push-to-talk, push-to-mute, sounds. Exactly the "global mute" half of Hush. Its GitHub repo was **archived in January 2023** (last release 1.0.253), with no license file. No camera, no app detection, no calendar.
Source: [github.com/iXab3r/MicSwitch](https://github.com/iXab3r/MicSwitch).

### SoundSwitch
Popular (3.6k stars, release 7.5.0 on 11 Dec 2026, GPL-3.0). Its main job is switching audio devices. It added a mic mute hotkey (Ctrl+Alt+M), a banner that stays while muted, and in 7.5.0 an "All microphones" mute target. No camera, no detection, no calendar. Good proof that "mute all mics" matters: its 7.5.0 note says it fixes "the mute button does nothing" when an app listens on a different mic.
Sources: [GitHub](https://github.com/Belphemur/SoundSwitch), [Neowin](https://www.neowin.net/software/soundswitch-70/).

### MicMute and other small open-source mute tools
Several small tools share the name. itsnateai/MicMute (MIT, .NET 8, last release June 2026) has a hotkey, push-to-talk and a deafen key. iAlturki/MicMute (C, Win32) has a click-through overlay on every monitor. Others: MicKey, SimplePTT, silence!, StreamerMicIcon, AHK_MicMute. All of them do mute only: no camera, no app detection, no timer, no calendar.
Sources: [itsnateai/MicMute](https://github.com/itsnateai/MicMute), [iAlturki/MicMute](https://github.com/iAlturki/MicMute), [gHacks](https://www.ghacks.net/2020/09/10/mute-the-microphone-system-wide-with-a-global-hotkey-on-windows/).

### MuteDeck
Paid (pay once after a 7-day trial), Windows and Mac. It talks to each meeting app (Zoom, Teams, Meet, Webex) to keep the app's own mute button in sync, and "falls back to controlling your microphone directly" for others. Aimed at Stream Deck owners. No call timer or calendar Join on its homepage.
Source: [mutedeck.com](https://mutedeck.com/).

### MuteMe (hardware)
A physical button with a light: MuteMe Original $39.99, Mini $24.99, Mutesync $29.99. Push-to-talk and push-to-mute. Its app syncs with meeting apps, and the site says "actual sync support varies by platform and operating system". You must buy and plug in a device.
Source: [muteme.com](https://muteme.com/).

### Krisp
An AI noise-cancelling microphone plus meeting notes. A November 2026 review says there is no free plan any more, only a 7-day trial. Not a mute or status tool; it is a complement, not a competitor.
Source: [Voibe pricing review](https://www.getvoibe.com/resources/krisp-pricing.md) (secondary).

### Mic Drop and Shush (Mac only)
Both are Mac menu-bar mute tools with push-to-talk. Mic Drop is free to mute from the menu bar, with a paid Pro for shortcuts and push-to-talk. They prove the demand, but neither runs on Windows. MeetingBar (Mac, open source) is the model for "next meeting with a Join button"; it has no Windows version.
Sources: [Mic Drop](https://apps.apple.com/app/mic-drop/id1489816366), [Six Colors](https://sixcolors.com/post/2024/12/mic-drop-mutes-your-microphone-everywhere/), [Shush](https://apps.apple.com/app/id496437906), [MeetingBar](https://github.com/leits/meetingbar).

### Teams' own features
Ctrl+Shift+M toggles mute, but users report it works only when the Teams call window has focus. New Teams shows a mute button on the Windows taskbar during a call. Ctrl+Space can temporarily unmute, after you turn it on in settings. All of this works in Teams only.
Sources: [Teams keyboard shortcuts](https://support.microsoft.com/office/2e8e2a70-e8d8-4a19-949b-4c36dd5292d2), [Tech Community](https://techcommunity.microsoft.com/discussions/microsoftteams/muteunmute-hotkey-stopped-working-in-main-windows-during-presentation/2368379).

### Windows' built-in features
A microphone icon appears in the tray while any app uses the mic. It cannot be pinned (Microsoft calls it a security feature), and to see which app it is you open Settings > Privacy > Microphone. Win+Alt+K mutes only in supported apps (see above). Windows reads the same privacy data Hush will read.
Source: [Microsoft Q&A](https://learn.microsoft.com/en-us/answers/questions/5939050/microphone-access).

## What this means for Hush

1. **The free, open-source slot is empty.** MicSwitch was the free answer and it is archived. NotchPixel, MuteDeck and MuteMe all cost money.
2. **No one shows which app is live.** That, plus camera state and a call timer, is Hush's clearest difference. Lead with it.
3. **"Mute every mic" matters.** SoundSwitch only just added it. Hush should default to the default mic and offer "all mics" plainly.
4. **Calendar Join on Windows is thin.** Logi Tune (Logitech hardware only) and paid reminder apps cover it. Hush can own "next meeting + Join" for free.
5. **Don't promise that the app's own mute button changes.** MuteDeck and MuteMe both hedge on per-app sync. Hush mutes the system mic, which always works; matching each app's button is an optional extra, and we measure it before we claim it.

## Things to borrow

- Push-to-mute as well as push-to-talk (MicSwitch, MuteMe).
- A banner that stays while muted, and clicking it unmutes (SoundSwitch).
- Hiding the bar from screen shares (none of them advertise this; Windows supports it with `WDA_EXCLUDEFROMCAPTURE`).
