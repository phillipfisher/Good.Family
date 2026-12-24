# Good Family

Good Family is the optional, offline-first family administration app for the Good Games collection. It manages shared local player identities, avatars, casual PINs, game access and daily time limits. Games keep their own saves, achievements and settings.

**Good games. No ads. No strings attached.**

## Start here

- [Requirements](docs/REQUIREMENTS.md) — authoritative product decisions.
- [Architecture and storage](docs/ARCHITECTURE.md) — cross-application data and platform requirements.
- [Usage accounting](docs/PLAYTIME.md) — precise session and limit rules.
- [Backup and restore](docs/BACKUP.md) — family identity only.
- [Screen designs](docs/UI.md) — app and shared game UI wireframes.
- [Client integration contract](docs/CLIENT-CONTRACT.md) — integration with [Good.Frame](https://github.com/phillipfisher/Good.Frame).
- [Implementation plan and acceptance tests](docs/IMPLEMENTATION.md).
- [CLAUDE.md](CLAUDE.md) — entry point for Claude Code.

## Status

Initial implementation specification; application and packages have not yet been implemented or tested. Build the production vertical slice with Good.Frame before claiming platform support.

Good Family manages convenience-based household restrictions, not a hardened security boundary. PINs and portable backups are intentionally readable. There is no online account, telemetry, advertising, purchase, subscription or cross-device synchronization.
