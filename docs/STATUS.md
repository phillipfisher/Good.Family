# Implementation status

Version 0.1.0-preview.1, 24 December 2026. No public release or published package; one build was uploaded to TestFlight.

| Phase | State |
|---|---|
| 1 Scaffold and contracts | Done |
| 2 Shared storage slice | Done on Android emulator and Windows. Done on the iOS simulator |
| 3 Profiles, avatars, PINs, locking | Done |
| 4 Catalog and access | Done |
| 5 Time limits and extensions | Done |
| 6 Backups | Done |
| 7 Reusable UI and packages | Done |
| 8 Production validation | Open: signed devices, store signing, accessibility review |

## Evidence

Automated: rules, storage (concurrent first launch, damaged/newer/foreign databases, atomic restore), Android protocol, and the client session engine with simulated time. CI runs them on every push to main.

**Android emulator (x64, debug signing key), three separately installed apps, 24 Dec 2026**

| Scenario | Result |
|---|---|
| Game installed first plays standalone; saves survive a relaunch | Pass |
| Good Family installed later: permission granted, same Player adopted, save kept | Pass |
| Second game sees the same Player with its own save | Pass |
| Add profile, avatar, PIN, custom limit, blocked game; visible in both games | Pass |
| Wrong PIN delays the next try; right PIN starts | Pass |
| Low-time notice, then the session ends with the save kept | Pass |
| Earned avatar frame, equip, shown in the picker | Pass |
| Upgrade of the app and a game in place | Pass |
| Good Family process killed during play: game stays shared, does not fall back | Pass |
| Game signed with another key is refused with an explanation | Pass |
| Good Family uninstalled: games continue with the family Player's save | Pass |
| Reinstall, and restore of a backup with photo: saves reconnect | Pass |
| Extra time with the Family PIN; archive and restore of a profile; dark mode, also when switched live | Pass |
| Trimmed Release build of the app: restore, export, catalog refresh | Pass |

**Windows 11 (x64, unpackaged):** three processes shared one store, and a save made by closing the window was kept. This used the development store override, not the default `%LOCALAPPDATA%\\GoodGames\\GoodFamily` folder.

**iOS simulator (iOS 27.2, ad-hoc signed), 24 Dec 2026:** Sample A, Sample B and Good Family were installed as separate apps in that order. All three used one App Group store with the same Player, also after a relaunch and after Good Family was removed. CI repeats this in the Good.Frame repository, but a simulator timeout ends that check without an error, so read its log before counting it as a pass. The check launches the apps and reads the store; nobody has used the iOS screens by hand.

**TestFlight, 24 Dec 2026:** the action built and signed 0.1.0 (1.2) with the App Group, and App Store Connect accepted the upload. The owner then tried it on a real iPhone and reported that it seems to work; the exact steps, device and iOS version were not recorded.

## Not verified

- Android phones and tablets, iPad layouts, and sharing players between two signed apps on a real iPhone.
- By hand on a device: auto-lock delays, permanent deletion, and "replace" restore. Their rules have automated tests.
- Windows default folder with several real users, Windows on Arm.
- Screen readers, large text and landscape. Labels exist, but nobody has listened to them yet.

## Known limits

- **Android signing.** Good Family and every game must be signed with the same key. With Play App Signing each app gets its own key unless the same one is chosen at enrolment, so decide this before the first Play upload.
- **Windows packaging.** Apps must be unpackaged. An MSIX package has a private LocalAppData, so the client refuses it with an explanation instead of showing an empty family.
- **Moving to a new iPhone.** The family store is not in iCloud backups. A game's saves are, keyed by profile ID. Restore a Good Family backup on the new phone before playing, or a new Player will not match the old saves.
- After a crash up to two seconds of play may not be counted.
- Good Family's own screens are English only. The screens shown inside games take localized text through `FamilyStrings`.
- On Android the status bar icons can be too light on full-screen dialogs in light mode.
