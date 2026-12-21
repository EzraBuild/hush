# r/sysadmin

**Before posting:** r/sysadmin moderators have said they "frown upon and often remove threads initiated by a vendor" promoting a product, and its posting rules (as mirrored) say users "must disclose any affiliation with a product". A standalone launch thread is likely to be removed. Better: reply in an existing thread where someone asks about a global mute, conference-room setups, or the PowerToys VCM removal, disclose that it's yours, and keep it to the facts an admin cares about. Check the sidebar first.

**Reply draft (for an existing thread):**

Disclosure: I wrote this. Hush is a free, MIT-licensed Windows tray app that mutes the mic device itself (Core Audio IAudioEndpointVolume), so it works in any conferencing app, focused or not, which is what PowerToys' VCM used to do before 0.88.

Admin-relevant bits:

- Per-user install via Velopack (no admin), %LOCALAPPDATA%\Hush; updates from GitHub Releases. Startup via HKCU Run.
- No telemetry. Network: GitHub update checks, plus a user-supplied iCal link if they connect one (stored DPAPI-encrypted).
- Detection uses Core Audio sessions and the Media Foundation sensor activity monitor (the CapabilityAccessManager registry stopped updating on 25H2).
- Settings are a JSON file in %APPDATA%\Hush; logs in %LOCALAPPDATA%\Hush\logs.
- ~17 MB RAM idle.

Source: https://github.com/EzraBuild/hush
