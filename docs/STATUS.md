# Status

Updated 13 December 2026.

## Done
- Competition checked: [COMPETITION.md](COMPETITION.md). Nothing does the whole job; the free, open-source slot is empty.
- Private repo `EzraBuild/hush`, `main` protected (PRs only).
- v1 issues #1 to #14 under the `v1` milestone.
- CI (build with warnings as errors, format check, unit tests) and `scripts/merge`.
- Spike 1, detection: go. The privacy registry no longer updates on Windows 11 25H2, so Hush reads Core Audio sessions (mic) and the Media Foundation sensor monitor (camera) instead. Both are live, event-driven and name the app. [spikes/01-detection.md](spikes/01-detection.md)

## Not done
- Risk spikes #3 and #4, then the v1 build (#5 to #14).

## Risks
- Detection in real Zoom, Teams, Discord, Slack and WhatsApp calls is not yet tested live (the method doesn't depend on the app; covered in the test matrix).

## What Ezra must do himself
- Nothing yet.
