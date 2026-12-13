# Spike 2: mute correctness

Issue #3. Run on 13 December 2026, Windows 11 Pro 25H2, Intel Smart Sound mic array (hardware volume, mute and meter: `QueryHardwareSupport = 0x7`) and DroidCam Audio (hardware volume only: `0x1`). Tool: `spikes/probe`.

## Verdict: go

Muting the capture device with Core Audio (`IAudioEndpointVolume::SetMute`) is fast, and every way the mute could silently come undone can be seen by event and fixed within a few milliseconds.

| Question | Result |
| --- | --- |
| How fast is the mute call? | **0.8 to 6.2 ms** over 12 calls (budget for the whole hotkey: 30 ms) |
| Does it silence what apps receive? | Yes. The device meter reads **0.0000 from the first reading after mute**. The captured audio falls about 60 dB at once and settles near -150 dB within 1.5 s (the mic's DSP filter tail). |
| Another app unmutes while we want mute | Seen by event, identified as "not us" by the change context, **re-muted 0.4 to 6.4 ms later** (3 of 3 tries) |
| The default mic changes | New default **muted 2.4 to 2.8 ms after** the Communications-role event (about 26 ms after the first event of the switch) |
| A mic appears (headset plugged in, Bluetooth reconnects) | Simulated by disabling and re-enabling a mic: **muted 2.1 ms after** it became active |
| Can we warn "you're talking while muted"? | **No, not with this mute.** The device meter and every app's session meter read exactly 0 while muted, because the mute happens in the hardware, before any meter. Dropped from v1. |

## Evidence

Another process unmutes three times while the guard holds the mic muted:

```text
17:34:06.243 guard: external change muted=False ctx=3ea5931f-...
17:34:06.247 guard: re-muted 3.7 ms after the callback
17:34:07.265 guard: external change muted=False ctx=4707b17c-...
17:34:07.265 guard: re-muted 0.4 ms after the callback
17:34:08.327 guard: external change muted=False ctx=9909f668-...
17:34:08.334 guard: re-muted 6.4 ms after the callback
```

Default mic switched to DroidCam and back:

```text
17:34:34.104 follow: default capture (Communications) -> {...12ebd56c...}
17:34:34.106 follow: new default: muted=True on Microphone (DroidCam Audio) in 2.4 ms
17:34:36.288 follow: default capture (Communications) -> {...0e6fa1dc...}
17:34:36.290 follow: new default: muted=True on Microphone Array (Intel...) in 2.8 ms
```

A mic is disabled and comes back:

```text
17:34:55.947 follow: state 2 {...12ebd56c...}
17:34:58.233 follow: state 1 {...12ebd56c...}
17:34:58.235 follow: device became active: muted=True on Microphone (DroidCam Audio) in 2.1 ms
```

Capture while muting, 500 ms windows (mute at 17:33:12.354, unmute at 17:33:15.137):

```text
muted=False maxAbs=1.74E-004 meterPeak=0.0201
muted=True  maxAbs=3.05E-004 meterPeak=0.0000   <- window still holds audio from before the mute
muted=True  maxAbs=8.36E-005 meterPeak=0.0000
muted=True  maxAbs=7.59E-006 meterPeak=0.0000
muted=True  maxAbs=6.02E-007 meterPeak=0.0000
muted=True  maxAbs=5.73E-008 meterPeak=0.0000
muted=False maxAbs=1.05E-003 meterPeak=0.0650
```

## Decisions for the build

1. **Mute every mic by default.** Detection (spike 1) shows each app's device, and an app can record from a mic that isn't the default. "All mics" is never wrong; "default mic only" stays as a setting. SoundSwitch shipped the same fix in December 2026 for "the mute button does nothing".
2. **Keep me muted (on by default).** While Hush has you muted, anyone else's unmute is undone and shown on the bar ("Teams tried to unmute you"). An outside *mute* is accepted, because muting is always safe.
3. **Follow devices.** On a new default, a device becoming active, or after sleep, apply the wanted state again.
4. **The bar shows the device's real state, never the wanted one.** If a mute fails (device gone, access denied), the bar says LIVE and explains why.
5. **Do all mute work off the notification thread.** Core Audio callbacks must not call back into the device; the probe hands off to a worker and so will Hush.
6. **No "talking while muted" warning in v1.** The mic level meter shows only while live.

## Not tested here

- A real Bluetooth profile switch (the EarPods were not connected). The disable and re-enable test covers the same event path: a capture device moving to Active.
- Each meeting app hearing silence with a real voice. This laptop's DSP removes speaker sound (echo cancelling), so a test tone can't stand in for a person. Both go into the v1 test matrix (`docs/TESTING.md`).

## Method notes

The default switch in this spike uses `IPolicyConfig`, the undocumented interface Windows' Sound panel uses (definition copied from EarTrumpet). It is only used to simulate a user changing devices. Hush never changes the default device. After each test both mics were set back to unmuted, with the Intel array as the default for all roles.
