# Coordinated implementation and acceptance plan

Phase gating means build real production increments, not throwaway proof of concept. Work with sibling Good.Frame, maintaining synchronized client contract and local packages. Do not edit existing production games or ship binaries until these gates are satisfied.

| Phase | Deliverable / gate |
|---|---|
| 1 | Solutions, SDK pin, package references, API and schema v1 design, CI, synthetic tests and docs. Confirm actual GoodPixel stack, App Group/Android authority/signing/Windows package requirements and backup/catalog schema. |
| 2 | Cross-app vertical slice: actual signed Family app and 2 independently packaged Good.Frame sample hosts discover/create/update one GUID, observe revisions, save independent state, demonstrate native storage and Android no-provider/migration behavior. Record real devices/config and limitations. |
| 3 | Profile admin, default, lifecycle, archives/deletion, PINs, retry delay, locking, original avatar assets/local photo import, themed picker. |
| 4 | Catalog refresh/cache/manual status, ID policies, permitted/blocked UI, enforcement on profile/session changes. |
| 5 | Combined/per-game weekday/weekend accounting, 04:00 reset, checkpoints, five-minute warning, safe stop and Family PIN grants. |
| 6 | Validated logical backup/export, restore/merge conflict handling, plaintext PIN/photo round trip, identity-only data ownership. |
| 7 | Harden reusable client UI and Good.Frame integration, versioned NuGet builds, host sample, localized/accessibility-ready views and migration guidance. |
| 8 | Platform/update/install/uninstall/device matrix, concurrent load, regression/manual UI checks, package/release instructions. No automatic publication. |

## Required automated tests (xUnit v3)

- Empty store default creation under concurrent startup; no duplicate; active profiles all blocked/exhausted never generate fallback; archive last active then create Player next game launch; unlimited profiles; stable IDs on rename/edit/restore; deletion leaves host save untouched; deletion reconciliation against stale clients.
- Independent last active profile/authentication per app; startup preference; switching and save failures/cancellation; archive/delete/access change while foreground; protected profile relaunch and all background thresholds (including never); variable numeric string and leading zeros; plaintext storage/export/reveal; 5s retry for both PINs; family PIN cannot unblock, unlock or set permanent policy.
- Profile/avatar selection, stable assets, image normalization and missing asset fallback; photo backup; independent game frame unlock/select/CTA and no frame in family exports.
- Catalog schema, version validation, malformed/oversized/incompatible cache retention, daily attempt cadence, manual refresh, no notification; stable game ID, new allowed, explicit block works independently of installation or stale catalog.
- Finite versus unlimited, independent profiles, weekday/weekend and 04:00 boundary (including Sunday/Monday, DST, foreground crossing), all foreground menus/paused/idle count; exclude background/selection/PIN/auth; idempotent repeated checkpoint, simultaneous sessions and app switch/crash/close; save on expiration and no bypass; warning thresholds; extra grant scope, repeated grants and unlimited today expiration; policy changes; no usage history.
- Safe concurrency, transactional upgrades, schema migration lock, invalid/future schema, old supported library versions, provider transient failure distinguished from absent, permission denial, stale DB snapshot, malformed backup, failure atomicity and restore with original IDs.

## Platform evidence matrix

Run portable tests in CI; platform restore/build on supported agents; signed integration validation with real packages and actual installed applications. For every result record OS/device, versions and distribution/signing setup, exact steps, actual observations and limitations.

- iPhone and iPad: App Group shared DB/photo access with entitlements, two apps + Family, startup/update/removal, locked/resume background behavior, rotation/size classes; actual devices before production.
- Android: initially absent Family independent Player, pre-Family gameplay → install Family → default migration, same-signed provider, unauthorized app rejected, provider process death, family absence/uninstall/reinstall and backup restore, realistic store-signing and visibility, no lost saves. Prove fallback is not triggered by transient provider errors.
- Windows: current-user path and actual package isolation/permissions; app processes concurrently update same DB, usage increments, view changes, uninstallation/upgrade, another OS user separated; keyboard/focus/resize.
- Shared: mixed client versions, competing launches, simultaneous game usage, checkpoint/forced kill, midnight-to-04:00 rollover, invalid photos/backups, cancellation/interrupted saves and storage failure. Confirm no network needed except optional catalog.

Build package locally and run both sample apps against same version. Provide manual test scripts, CI logs, and any skipped tests. Document measured enforcement latency/crash tolerance rather than promise impossible exactness. Use semantic versioning and explicit approval for release/signing/publishing. Test store signing separately from local debug when relevant.

## Definition of done

All user-visible behaviors work, actual platform gates verified (or clearly marked unsupported/blocking), verified no game data touched by admin, no secret/real family data in commits, docs and API examples accurate, builds/tests reproducible, original artwork reviewed, no advertisements, purchases or telemetry. Resolve conflicts without inventing features. Update STATUS.md per phase.
