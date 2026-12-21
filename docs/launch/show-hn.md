# Show HN

**Title** (80 chars max):

> Show HN: Hush – one key mutes you in every meeting app on Windows

**URL:** https://github.com/EzraBuild/hush

**Text:**

I kept saying "sorry, I was muted" and checking four different apps' mute buttons, so I built Hush: a small floating bar for Windows that shows whether your mic is live, whether your camera is on, which app is using them and how long the call has run. One key (Ctrl+Alt+Shift+M) mutes you everywhere.

How it works:

- It doesn't talk to Zoom, Teams or Meet at all. It mutes the microphone device with Core Audio (IAudioEndpointVolume), so every app hears silence, focused or not. PowerToys used to have this (Video Conference Mute) but removed it in 0.88; Windows' own Win+Alt+K only works in apps that support it.
- "Which app is live" comes from Windows' audio sessions per mic plus Media Foundation's camera activity monitor, both event-driven. I started with the privacy registry (CapabilityAccessManager\ConsentStore) that most write-ups suggest, but on Windows 11 25H2 it no longer updates; usage moved to an admin-only database. The spike notes are in the repo.
- If an app unmutes your mic while you're muted, Hush sees the change (it tags its own changes with a context GUID) and mutes it again in a few milliseconds. A headset plugged in mid-call starts muted.
- The bar is hidden from screen shares (WDA_EXCLUDEFROMCAPTURE), hides in fullscreen apps, and never takes focus.
- WPF on .NET 8 with software rendering: about 17 MB of memory and no CPU when you're not in a call. Velopack installer, 10 MB.

It also shows your next meeting from a private iCal link with a Join button. No audio is ever recorded or sent; no telemetry; MIT.

Windows only. I'd love to hear where detection gets an app's name wrong, and which headsets misbehave.
