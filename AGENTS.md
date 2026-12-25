# Agent instructions: Good.Family

Also read [CLAUDE.md](CLAUDE.md). The owner's current instructions come first, then this table for who decides what.

| Subject | Decided in |
|---|---|
| Portfolio rules, brand, UI, accessibility, privacy and release standards | [Good.Games](https://github.com/phillipfisher/Good.Games) (reference only, never fetched by the app) |
| Profiles, PINs, limits, access, shared storage, `Good.Family.*` packages | This repository: [requirements](docs/REQUIREMENTS.md), [architecture](docs/ARCHITECTURE.md), [client contract](docs/CLIENT-CONTRACT.md) |
| Game shell, frames, official game IDs and catalog | [Good.Frame](https://github.com/phillipfisher/Good.Frame) |
| Saves, progress, gameplay, themes | Each game |

If two of these disagree, name both documents and your proposed resolution in the report. Do not settle a product or brand question alone.

## Rules that must hold

- **Direction:** Good.Family.Core ← Storage ← Client ← Good.Frame ← games. Nothing here references Good.Frame, not even the app. The catalog is copied as data.
- **Permanent identifiers:** profile GUIDs, game IDs, app ID, App Group, Android authority and permission, URL scheme. Never change or reuse them.
- **Deletes in games:** Prevent In-Game Deletes works only if games ask first. Keep [docs/DELETE-PROTECTION.md](docs/DELETE-PROTECTION.md) correct when the client changes.
- **Existing data:** never reset a damaged or newer database. Migrations are append-only, transactional and tested against the frozen files in `tests/Fixtures`. Do not regenerate those files.
- **Game saves:** never read, change or delete them.
- **Packages:** any change to Core, Storage or Client needs a new version in `Directory.Build.props`, coordinated with Good.Frame, which pins an exact version. A version that a game already ships must not change its compiled code.
- **Catalog:** never edit `catalog/bundled-games.json` by hand. Set the commit in `catalog/good-frame.ref` and run `eng/sync-catalog.sh`. Good Family itself is not a game and is never listed.
- **Text:** the app's text belongs in `Resources/Strings/AppResources.resx`; the screens shown in games use `FamilyStrings`.
- **Icons and brand:** only artwork the owner approved. All nine Good.Games app icons are owner-approved, including the legacy `candidates` directory. The portfolio identity, screenshot template and shared UI standards are also approved as documented in Good.Games; no repeat design approval is required for their specified use.
- **Product:** free, no ads, accounts, purchases, telemetry or cloud sync. PINs and backups are readable by design; do not add encryption, an admin password, usage reports, play schedules, installed-app checks or clock-tamper protection.
- **Privacy:** keep [PRIVACY.md](PRIVACY.md) and the app's Privacy page true. Never log PINs, names or photos. Remove temporary copies that contain them.
- **Repository:** public. No real family data, photos, PINs, backups, keys or credentials. Fixtures are synthetic.

Keep the SDK, MAUI, SkiaSharp and xUnit versions equal to Good.Frame and GoodPixel. Prefer simple code; add an abstraction only when something needs it.
