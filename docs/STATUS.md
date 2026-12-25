# Implementation status

Source version 0.1.0-preview.4, 25 December 2026. No public release or published package; existing TestFlight build evidence below predates this catalog-only change.

| Phase | State |
|---|---|
| 1 Scaffold and contracts | Done |
| 2 Shared storage slice | Done on Android emulator and Windows. Done on the iOS simulator |
| 3 Profiles, avatars, PINs, locking | Done |
| 4 Catalog and access | Done |
| 5 Time limits and extensions | Done |
| 6 Backups | Done |
| 7 Reusable UI and packages | Done |
| 8 Production validation | Open: Android devices and signing, iPad, screen readers |

Reviewed against [Good.Games](https://github.com/phillipfisher/Good.Games) 1.0.0 at `34ac672` and Good.Frame at `2f61f63`; see [ECOSYSTEM.md](ECOSYSTEM.md).

## Evidence

**App Store build 4.1 and media verification, 25 Dec 2026:** [TestFlight run 51728879607](https://github.com/phillipfisher/Good.Family/actions/runs/51728879607) passed release-source tests, verified the signed `com.phillipfisher.goodfamily` 1.0.0 (4.1) IPA from `315760b664793fe4c56a5fa41467139c726257da`, and Apple accepted its upload. [Listing verification run 51743196891](https://github.com/phillipfisher/Good.Family/actions/runs/51743196891) confirmed the editable version 1.0.0, found 4.1 valid/unexpired/App Store eligible and newer than 1.1, replaced the previously selected 1.1, then read back the exact 4.1 selection. All 16 reviewed media hashes matched source and all eight iPhone large/13-inch iPad placements per group were processed and verified; no duplicates, deletion, submission or release. A fresh simulator capture of the exact 4.1 source is queued in the same run for the new Prevent In-Game Deletes switch; the current store assets predate that switch and are retained pending visual review of replacements. Good.Games reference 1.8.1 at `f7664da5c2914922639b193e8922aeb918cd4d13`; existing workflow pins unchanged. No app code or library versions changed.

**Good Puzzles catalog correction, 25 Dec 2026:** the owner corrected the description to sliding picture/number puzzles and traditional jigsaw puzzles. The bundled snapshot was copied by `eng/sync-catalog.sh` from Good.Frame revision 3 at `26d85e4a6d8268f494adee5cffb8c75a09cb9afc`; the script and `--check` passed. IDs, statuses, database schema and delete-protection implementation are unchanged. Source packages advance to 0.1.0-preview.4 because Good.Family.Core embeds the catalog; previous preview package versions remain immutable. Regression assertion and .NET builds require CI (no SDK in this workspace). App marketing version is unchanged; no upload or package publication.

**Prevent In-Game Deletes, 24 Dec 2026** (packages 0.1.0-preview.3, schema 2)

| Check | Result |
|---|---|
| Automated: 152 tests, including the new setting, the one-time Family PIN, a failing store and standalone play; Good.Frame's 19 tests, in a copy pinned to preview.3 | Pass |
| Frozen version 1 database and backup open with the setting off; frozen version 2 pair added | Pass |
| The preview.1 library that Good Pixel ships reads, edits and adds profiles in a version 2 database without losing the setting, and reads a version 2 backup | Pass |
| Android emulator: editor switch with its warning, then a reset button in a Good.Frame sample: free when off, explained without a Family PIN, wrong PIN refused, right PIN allows one reset, next one asks again, system back cancels, archiving the player closes the prompt without a reset | Pass |
| iOS and Windows | Compile only; the new screens have not been run there |
| Good Pixel with preview.3 on the Android emulator: Restart, Delete and Clear completed artwork ask; a wrong PIN and Back keep the artwork; the right PIN leads to the game's own confirmation, checked for Restart and Clear completed | Pass |
| Other games | None asks yet; see [DELETE-PROTECTION.md](DELETE-PROTECTION.md) |

The App Store pictures of the profile editor predate the new switch.

**App Store listing follow-up, 24 Dec 2026:** [metadata and screenshots](https://github.com/phillipfisher/Good.Family/actions/runs/51724395164) succeeded: Apple verified supported age-rating fields, processed and verified all eight iPhone (1320×2868) and eight iPad 13-inch (2064×2752) placements, and retained the earlier verified text/contact/URLs. The same run has a separate pending job that waits for and attaches a processed 1.0.0 build. [Commerce readiness](https://github.com/phillipfisher/Good.Family/actions/runs/51724796860) reported an existing base territory with no readable manual prices and no configured availability; no price/availability changes were made. Owner should confirm Free, select intended territories, check app privacy and applicable declarations, and verify the processed build before submitting. App Store Connect ID 6851855875.

**1.0.0 public release preparation, 24 Dec 2026:** app marketing version is 1.0.0; shared library package versions remain 0.1.0-preview.2 because their code has not changed. The three Good.Games 1.8.0 reusable release actions are adopted. [Initial release run](https://github.com/phillipfisher/Good.Family/actions/runs/51723877133): release source tests passed, signed IPA upload and refreshed screenshots still running at the time of this entry; App Store Connect verified the listing copy, URLs, review notes/contact and Utilities category. [Follow-up listing run](https://github.com/phillipfisher/Good.Family/actions/runs/51724395164) retries the corrected age-rating fields, places the 16 reviewed store PNGs checked into `appstore/assets`, and waits for the matching processed build before attaching it. Source screenshot run 2 was 0.1.0; no visible screens changed for 1.0.0, and the original hashes are in `appstore/screenshot-selection.json`. No one has submitted this version for review or released it. See [App Store release instructions](../appstore/README.md) for manual account/declaration checks.

**Screenshot Maker, 24 Dec 2026:** adopted from Good.Games 1.8.0 (`c2b3e1b`). [Run 2](https://github.com/phillipfisher/Good.Family/actions/runs/51716476820) at `72cf3ff` built the Release app (0.1.0), and drove it on iPhone 18 Pro Max and iPad Pro 13-inch (M5) simulators, iOS 27.2: eight screens each, 1320×2868 and 2064×2752, all looked at. This is also the first iPad run: home, editor, avatars, limits, extra time, Family PIN and backup open and lay out correctly in portrait. No pictures are chosen for the store yet and nothing was uploaded to Apple.

**Offline catalog revision 2, 24 Dec 2026:** Owner approved refreshing the bundled snapshot. `eng/sync-catalog.sh` and `eng/sync-catalog.sh --check` passed against Good.Frame commit `1a6a0873def78717cfc76f21e3212a231c54664e`; JSON Schema and unique-ID/status checks passed, eight games including planned `good-draw`, companion excluded. Because the resource is embedded in Good.Family.Core, the source package version advances to 0.1.0-preview.2; Good.Frame's dependency and source pin must track it. No .NET SDK was available for this change, so the added regression assertions, package build and device refresh remain unverified. No TestFlight upload or package publication was initiated.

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

**Real iPhone, 24 Dec 2026:** the owner installed Good Family 0.1.0 (1.2) and Good Pixel 1.0.2 (10.2) from TestFlight and reported that everything worked. They had been asked to check kept progress, the same players in both apps, switching players, a short time limit and a PIN. The device model and iOS version were not recorded.

**Good.Games alignment, 24 Dec 2026** (after TestFlight build 1.2)

| Check | Result |
|---|---|
| 144 automated tests, including a database and a backup written by the shipped 0.1.0-preview.1 packages | Pass |
| Good.Frame's 19 tests against the packages built from this change | Pass |
| Android emulator (Pixel Fold, API 35), Release build installed over the previous one: profiles, PIN, limits and blocked games kept | Pass |
| Shipped Good Pixel build with it, in airplane mode: shared player, wrong and right PIN, game blocked during a session and saved first | Pass |
| Avatar and photo double tap keeps the editor open; no backup or photo copy stays in the cache, including copies left by the previous version | Pass |
| Unfolded and phone-sized screens, 130% text on the home and settings pages, light and dark, also switched live | Pass |
| Windows 11, unpackaged, development store: existing database opens, home and settings show | Pass |
| iOS simulator in CI: launches, keeps running and creates the shared store in the App Group | Pass. Screens not tapped through |
| iOS TestFlight 0.1.0 (2.1): signed and accepted by App Store Connect | Uploaded. Not yet tried on an iPhone |

## Not verified

- Real Android devices. A real iPad, and iPad in landscape or a resized window.
- By hand on a device: auto-lock delays, permanent deletion, and "replace" restore. Their rules have automated tests.
- Windows default folder with several real users, Windows on Arm.
- Screen readers, landscape phones, and large text on all pages. Labels exist, but nobody has listened to them yet.
- Positioning a photo needs dragging; there is no keyboard alternative.

## Known limits

- **Android signing.** Good Family and every game must be signed with the same key. With Play App Signing each app gets its own key unless the same one is chosen at enrolment, so decide this before the first Play upload.
- **Windows packaging.** Apps must be unpackaged. An MSIX package has a private LocalAppData, so the client refuses it with an explanation instead of showing an empty family.
- **Moving to a new iPhone.** The family store is not in iCloud backups. A game's saves are, keyed by profile ID. With one player the game reconnects its save by itself (automated test, not tried with a real iCloud restore). With several players, restore a Good Family backup on the new phone before playing: only one player's save is reconnected otherwise, and the others stay hidden until their profiles are restored.
- After a crash up to two seconds of play may not be counted.
- English only so far. Good Family's text is in `AppResources.resx`, ready for translation; screens inside games use `FamilyStrings`. Store and file error messages still come from the libraries in English.
- On Android the status bar icons can be too light on full-screen dialogs in light mode. After switching between light and dark while Settings is open, an unselected option circle can stay in the old color until the page is reopened.
