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
- [Prevent In-Game Deletes](docs/DELETE-PROTECTION.md): what every game has to add.
- [Place in the ecosystem](docs/ECOSYSTEM.md): what is shared, settled conflicts and open requests.
- [Status and evidence](docs/STATUS.md) and the [platform acceptance checks](docs/IMPLEMENTATION.md).
- [Privacy policy](PRIVACY.md) and [third-party notices](THIRD-PARTY-NOTICES.md).
- [CLAUDE.md](CLAUDE.md) and [AGENTS.md](AGENTS.md) — for coding agents.
- [Good.Games](https://github.com/phillipfisher/Good.Games) — brand, UI, privacy and release standards of the whole collection.

## Status

Source preview, package version 0.1.0-preview.4 (not released). The app runs on a real iPhone through TestFlight and shares players with Good Pixel there. It is also tested on an Android emulator and on Windows. No package or public release exists. [docs/STATUS.md](docs/STATUS.md) lists the evidence and what is not verified yet.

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

## Screenshot Maker

The **Screenshot Maker** action photographs the real app on a fresh large iPhone and a fresh 13-inch iPad simulator, and puts each picture into the approved Good Games layout. Start it by hand from any branch. It uses an invented family, needs no Apple account or secrets, and uploads nothing to Apple.

Download `app-store-screenshots-iphone-…` and `app-store-screenshots-ipad-13-…` from the run. `raw/` holds the untouched captures, `store/` the pictures for the App Store, and `capture.json` the source commit, device, sizes and hashes. Use them only when the run passed, and look at each one first. Chosen pictures go into `appstore/assets/iphone` and `appstore/assets/ipad` with a note of where they came from.

The screens and headlines are listed in `appstore/screenshots.json`; the steps are in `.github/scripts/good-games/capture.py`. The workflow itself comes from [Good.Games](https://github.com/phillipfisher/Good.Games/blob/main/docs/APPLE-WORKFLOWS.md), pinned to an exact commit.

Good Family manages convenience-based household restrictions, not a hardened security boundary. PINs and portable backups are intentionally readable. There is no online account, telemetry, advertising, purchase, subscription or cross-device synchronization.
