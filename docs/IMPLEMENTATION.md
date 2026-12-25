# Acceptance checks

Phases 1 to 7 of the original plan are finished; [STATUS.md](STATUS.md) has the evidence. Phase 8, production validation, is still open. The lists below remain the checks for it and for later changes. For a release, also use the [Good.Games release checklist](https://github.com/phillipfisher/Good.Games/blob/main/docs/RELEASE-CHECKLIST.md).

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
