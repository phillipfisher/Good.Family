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

Preview, version 0.1.0-preview.1. The app and packages are implemented and tested on an Android emulator and on Windows. No app or package has been published. [docs/STATUS.md](docs/STATUS.md) lists the evidence and everything that is not verified yet.

## Build

Needs the .NET SDK from `global.json` and `dotnet workload install maui`.

```bash
dotnet test --project tests/Good.Family.Core.Tests      # also .Storage.Tests and .Client.Tests
bash eng/pack.sh                                         # Good.Family.* packages into artifacts/packages
dotnet build src/Good.Family.App -f net11.0-ios -p:RuntimeIdentifier=iossimulator-arm64
```

Games should use [Good.Frame](https://github.com/phillipfisher/Good.Frame) rather than Good.Family.Client directly.

## TestFlight

The **iOS TestFlight** action signs the app and uploads it to App Store Connect. It runs only when started by hand from `main` with the confirmation box ticked. It needs an App Store Connect app record for `com.phillipfisher.goodfamily`, and a provisioning profile that includes the App Group `group.com.phillipfisher.goodgames`. The repository secrets have the same names as in GoodPixel.

Good Family manages convenience-based household restrictions, not a hardened security boundary. PINs and portable backups are intentionally readable. There is no online account, telemetry, advertising, purchase, subscription or cross-device synchronization.
