# Agent instructions — Good.Family

Read CLAUDE.md and all linked docs before changing code. The newer Good Family requirements supersede the earlier Good.Profiles design (name, ownership, PIN storage, avatar unlocks, backup boundaries, and Android architecture in particular).

- Build C#/.NET MAUI/XAML for iOS, iPadOS, Android and Windows, in coordinated phases with Good.Frame. Inspect GoodPixel's actual SDK/package settings before selecting versions.
- Good.Family.Client is a reusable NuGet package and must not reference Good.Frame. Good.Frame consumes it as standard functionality.
- Keep identity/parental data separate from game saves. Never read, delete or modify game progress from Good Family.
- Preserve all confirmed product decisions; do not add cloud accounts, encrypted PINs/backups, unlockable shared avatars, reporting, play-hour schedules, monetization, installed-app inventory, anti-clock-tamper mechanisms or an administrator password.
- Maintain migrations and mixed-version compatibility; never silently reset a damaged or newer database. Use atomic transactions, cancellation, and explicit error handling. Document limitations honestly.
- Do not commit real family profiles/photos/PINs, developer credentials, signing keys, exported backups or device data. Keep test fixtures synthetic.
- Test before claiming a phase complete. Mark device tests not run if runners/devices are unavailable. Never conflate a mock with successful end-to-end validation.
- Use existing repository license and GitHub workflow conventions; do not rewrite history, change unrelated games, activate store submissions, or publish packages without owner approval.
- Prefer straightforward implementation. Clarify only decisions that materially alter requirements; document reasonable technical choices.
