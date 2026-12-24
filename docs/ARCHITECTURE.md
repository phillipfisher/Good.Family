# Architecture and storage

## Dependencies and stack

Good.Family.App → internal family core/storage; Good.Family.Client → family contracts/core/storage as needed; Good.Frame → Good.Family.Client; individual games → Good.Frame. Never reference Good.Frame from any family project. The official catalog is fetched as data, not as a runtime code dependency.

Use C#, .NET MAUI, XAML, SQLite, System.Text.Json, DI, nullable reference types, async I/O, centralized package versions, GitHub Actions and xUnit v3. GoodPixel main at setup uses SDK 11.0.101, Microsoft.Maui.Controls 11.0.20 and xunit.v3 4.0.4. Check actual versions/workloads and build support before implementation; document and coordinate any necessary pin changes. Targets iPhone/iPad, Android and Windows. macOS outside initial scope.

Proposed projects (adjust implementation details without changing ownership):
- src/Good.Family.Core — domain and policy/time logic, storage contracts, portable backup models.
- src/Good.Family.Storage — migrations, SQLite repositories and platform adapters; choose minimal compatible package structure.
- src/Good.Family.Client — public integration facade, MAUI reusable views, session and lifecycle orchestration. Package dependencies via NuGet, making client consumption straightforward.
- src/Good.Family.App — admin UI, photos, backup, catalog refresh, Android central provider.
- tests/Good.Family.Core.Tests, Storage.Tests, Client.Tests; integration harnesses alongside Good.Frame.
- Good.Family.slnx, global.json, Directory.Build.props, Directory.Packages.props, CI, sample fixtures and docs.

## Data ownership

Model logical records with actual SQL/migration design documented as implementation proceeds:
- Profile: GUID ID, name, avatar kind/asset ID or custom photo reference, optional PIN TEXT, archive flag, background-lock duration, revision.
- Family settings: singleton including optional Family PIN TEXT, startup selector preference, stable default Player mapping, schema/version metadata.
- Profile policy: combined weekday/weekend finite duration or unlimited sentinel.
- Per-game policy: profile ID + stable game ID, explicit blocked flag, weekday/weekend allowance; missing record = allowed/unlimited.
- Daily usage: profile + local gameplay-day + game ID, counted duration; combined usage derived from atomic accounting across games. Current-day overrides and idempotency/session checkpoints only; prune old days.
- Catalog cache + last attempted/successful check, error, ETag/version; not needed for authoritative gameplay enforcement.
- Revision/change mechanism and tombstone IDs if necessary, to reconcile stale clients. No gameplay data or frame unlocks in shared storage.

A default profile is a stable shared GUID, not a hard-coded universal identity across different households. Maintain the default pointer and ensure a migration target exists; if a restored store has active profiles but no usable designated default, propose a deterministic mapping or explicit conflict recovery that never silently overwrites game saves. Never create extra default profiles solely because all active profiles are inaccessible.

## Same-device platform storage

- iOS/iPadOS: one shared App Group container with SQLite and avatar bytes (BLOBs or managed files). Coordinate common Team ID, App Group entitlement and provisioning with all games; inspect GoodPixel existing bundle ID before choosing the identifier. Validate container accessibility after app update and removal. No mandatory Good Family app installation while participating games have access to the group. If entitlement misconfigured, surface error; do not silently use a parallel empty store.
- Windows: SQLite and photos under a stable current-user shared application data location. Validate actual packaged/MSIX and unpackaged application identity/access behavior, per-user isolation, multiple processes and upgrade/removal. Good Family optional; game can initialize shared store. Document exact supported packaging/configuration.
- Android: Good.Family.App owns private centralized SQLite and exposes a narrowly scoped signature-protected Content Provider to authorized same-signed games. Use a stable provider authority and supported discovery (including package visibility declarations), atomic operations and content change notifications. Verify signing arrangement for all distribution channels including Play App Signing; same signature assumption must be tested with realistic signed packages. Do not treat arbitrary filesystem sharing as a replacement. Clients use provider operations, not another application's DB file. Confirm unauthorized caller rejected. No central provider available because app is not installed: game uses a single local standalone Player, with local save storage. Distinguish missing provider from installed-but-failing/unauthorized; failure is an error, not silent fallback bypass.
- Android standalone → central: automatically associate existing local progress with the designated family Player and preserve per-game settings/earned frames. Game owns an idempotent transactional migration; on conflict preserve both copies or stop for explicit recovery rather than overwrite/diverge. Keep standalone mapping to migrated save so uninstalling provider does not erase gameplay or accidentally create a second save. If central is later removed, switch to standalone Player after a safe save (or on next launch); retain all other profile game data inaccessible until its ID returns. Reinstallation reconnects restored/current family store, not fabricated IDs. Test new install, migration, reinstall with/without backup and conflict cases. Restrictions and combined usage are unavailable while Good Family is absent; this is intentional and documented.

## Consistency and lifecycle

Use one stable accessor abstraction. Transactions/SQLite contention handling across processes; use bounded waits, cancellation, schema migration lock and durable writes. Avoid read-modify-write races; do not let stale clients overwrite whole records. Include schema/API version negotiation, reject unsupported future writes without destroying files, and compatible migrations/tests for mixed releases. Do not migrate on background threads without synchronization. Expose change notification and reconcile on launch, resume, profile picker, foreground checkpoint and before starting/resuming play. Recheck current identity/access/PIN/limits when revisions change. Use polling where supported platform notifications cannot guarantee delivery; define and test bounded detection on active sessions. Never allow stale cached profile identities/policies to silently replace authority. Save before ending affected session. Handle errors without treating a failing store as empty.

## Public repo hygiene

Both repositories are public at project initialization. Application data is NEVER repository data: no real family exports, PINs/photos, secrets, signing certificates, local device logs, stores or credentials. Prevent system/cloud backup of sensitive app data where feasible without breaking explicit manual backup; document platform behavior. No telemetry. Native OS protection is normal app sandboxing, not an authentication gate for the family app.
