# Good Family — authoritative product requirements

## Product and boundaries

Portfolio-wide rules are in the [Good.Games charter](https://github.com/phillipfisher/Good.Games/blob/main/docs/PRODUCT-CHARTER.md). This document decides how profiles, access and time limits work.

Good Family replaces the original Good.Profiles concept with a separate optional administration app. Same-device sharing only, across participating Good Games titles. No account, email, network service, subscriptions, ads, purchases, telemetry, cloud/P2P/LAN sync, or cross-device playtime enforcement. Manual backup/restore moves family data between devices. The only automatic Internet request in this app is refresh of the public game catalog. All normal administration and play work offline.

Good Family owns shared profile identities, preferences and family restrictions. A game's own progress, downloaded content, save files, achievements, audio/haptics, gameplay preferences, themes, selected and earned game-specific avatar frames, last active profile and authentication session belong to that game. Downloaded content can be reused among local players within a game. Good Family never enumerates, reads, edits or deletes game saves, nor tries to back up all games universally. Games may offer independent backups.

## Profiles, launch and switching

- Unlimited profiles subject only to storage. Each has an immutable globally unique ID, display name, selected avatar, optional PIN, active/archived status and auto-lock preference. Newly created profiles receive new IDs; restoring original IDs reconnects existing game saves.
- No setup wizard is required. First game launch checks the shared store. If there are no active profiles, atomically create a default unprotected Player with a default illustration; open its main menu. Do not create another Player if active profiles exist but are all blocked, time-expired or PIN protected. Show the appropriate disabled selection state instead.
- Good Family is the sole administration interface for shared profile creation, removal, editing, recovery, game restrictions and permanent limit changes. It is not itself a game and is not counted against playtime. Games offer a clear way to find/open or install Good Family when appropriate; no requirement to install it in order to play.
- Each game remembers its own last active profile. By default, automatically resume the eligible remembered identity at startup; require its PIN every fresh launch if protected. Shared startup preference can instead always show profile selection. If last profile cannot be used, display eligible profiles without automatically changing another game's session.
- Main menu shows active player's name/avatar/frame and provides profile switching, not during gameplay. Save current progress, end session, lock outgoing protected profile, authenticate target if necessary, and load target data before resuming.
- Profile picker displays every active profile, including protected, blocked and exhausted profiles. Display avatar, name, selected game-specific frame (if any), lock icon when applicable, and host-supplied overall game progress if available. Blocked profiles remain visible but disabled with a clear restricted-access indicator; a correct PIN cannot bypass blocking. Exhaustion offers a permitted extension flow when a Family PIN exists. All blocked: explain restrictions and direct to Good Family; never create a loophole.
- Archive is reversible and the preferred removal path. Archived profiles are not in ordinary pickers; recovery retains ID, PIN, avatar, settings and saves. Permanent deletion removes identity and its family policy metadata only, after explicit confirmation. Neither operation removes gameplay data. Games stop an active archived/deleted profile safely after detecting the change, save and return to selection. Never recreate a deleted ID due to a stale snapshot. Restoring an explicit backup is allowed to recover the original ID.
- On last active profile removal, allow the empty store; next game launch creates a default Player. Do not erase other archived identities.

## PINs and automatic locking

PINs represent lightweight household controls, not strong security. Profile PINs and Family PIN are OPTIONAL and disabled by default. They are variable-length numeric strings; preserve leading zeros, do not convert to integers, no fixed length, empty disables protection. Store plaintext. Mask in interfaces by default with a reveal toggle inside Good Family; parents can view, edit, reset or remove without authentication. Good Family itself is not PIN-gated and no OS passcode is required to administer its family data or enable PINs. Do not require account recovery, hash or application-level encryption. Use OS app access boundaries nonetheless; never log PINs or upload them. Clearly caution not to reuse sensitive credentials. This is not an anti-tamper security product.

- Each incorrect attempt produces an error and fixed five-second retry delay, including Family PIN. No escalation, permanent lockouts or attempt limits. Keep countdown independent of navigation within an authentication flow.
- Profile PIN protects only that profile in games. Unlocking one game never unlocks another. Lock on switching, fresh application launch, or background timeout. Timeout choices: immediately, 1, 5 (default), 15 minutes, never while application remains running. Save before locking; no lost progress. Background time never counts as gameplay.
- Family PIN is one optional family-wide numeric PIN set/viewed/changed/removed exclusively in Good Family. In games it authorizes only temporary time allowances and single deletes for players with Prevent In-Game Deletes; cannot bypass game blocking, unlock profile PINs, change restrictions, administer the family or permanently change limits. A valid family PIN does not give blanket parental authority. If absent, direct a parent to Good Family to adjust time.
- Prevent In-Game Deletes is a per-profile setting, off by default, meant for young children. While it is on, a game asks for the Family PIN before that player deletes, resets or replaces progress. The game keeps its delete and reset controls visible and enabled. One correct PIN allows one action. Without a Family PIN the action is refused with an explanation. Backups include the setting. Games follow [DELETE-PROTECTION.md](DELETE-PROTECTION.md).
- Keep any existing game-specific native authentication policies under game ownership; do not create new mandatory native authentication requirements for family administration.

## Avatars and frames

All predefined avatars are original, family-friendly illustrated designs (animals, plants, nature and friendly characters), immediately available without unlocking or purchase. Target ~30 illustrations as a production starting point, subject to asset review. Allow local photo import with preview, crop and replace; profile name and avatar changes are done in Good Family only. Photos are local, shared on the same device, included in backups, never uploaded. Use stable asset IDs, default illustration for missing assets, normalize reasonable dimensions and discard unnecessary photo metadata.

Games, not Good Family, can award their own persistent cosmetic avatar frames through gameplay. Frames are not shared or carried in a family backup. The game owns frame design, eligibility and unlock state; no paid or expiring rewards. On earning one, display a small notification: New frame unlocked, preview, Equip Frame, Maybe Later. Do not automatically equip. Players choose any unlocked frame or no frame in that game, and the locally selected frame is visible around the avatar on that game's picker and menu. Good.Frame provides reusable host presentation hooks; Good Family does not expose a frame selector.

## Game catalog and access

Good.Frame owns the official game roster at https://github.com/phillipfisher/Good.Frame (catalog/games.json). Good Family lists the complete repertoire, not an installed-app inventory. Distinguish planned entries from publicly released ones; never falsely label an unreleased title installed or playable. Parents may configure restrictions against catalog IDs without installation. Stable IDs are independent of names and package identifiers.

Refresh once daily when Good Family is running, or on demand via Game Catalog settings. Bundled initial catalog and last-known-good cache support offline operation. Validate before atomic replacement, retain policies for missing/retired/renamed entries, don't prompt or notify on success/failure; status, timestamps and errors appear only in catalog settings. No background service. No secret/token embedded in the app.

Each game is allowed by default for every profile, including newly cataloged games. Parents explicitly block/allow per profile. A game's own stable ID determines enforcement even with an old catalog; unknown IDs default allowed unless an existing explicit policy says blocked. Policies persist across app install/uninstall while the store exists. Blocking does not delete progress; unblocking makes it available.

## Time limits

Per active profile, support combined daily time across participating games and individual game time limits. Separate Monday–Friday and Saturday–Sunday allowances for both, unlimited by default. Earliest applicable limit wins. Daily cutoff 4:00 AM local time. Use device system clock; no anti-tamper logic or trusted time server. See PLAYTIME.md.

Count all usage while foregrounded with an active profile, including menus, settings, paused gameplay and idle time. Exclude background, profile picker, PIN entry and time-extension authentication. Warn five minutes before expiration; save and end the session at expiration, return to selector, do not leave player able to resume restricted mode. Temporary extension choices 5/15/30/60 minutes or unlimited for current day; expire next 4 AM. Parents can administer current-day exceptions in Good Family or use Family PIN in the game. Permanent weekday/weekend policy unchanged.

No playtime reporting/history, graphs, scheduled hours or remote monitoring. Retain only usage required for current-day enforcement. Cross-device combined limits are explicitly not supported.

## Backups

Manual complete family database backup including plaintext PINs, profiles, archived status, custom photos, stable IDs, restrictions, startup/lock settings, weekday/weekend limits and Family PIN. Unencrypted, no backup password or authorization. Exclude ephemeral daily usage counters/temporary extensions, active sessions, game saves, frame rewards and downloaded content. Merge by ID, ask once whether matching current or backup data wins (default keep current). See BACKUP.md. Game-specific backups remain outside this app. No universal backup of gameplay progress.

## Accepted limitations

Device owner/anyone able to use Good Family can change these convenience controls. On Android, uninstalling Good Family may remove central storage and parental enforcement is unavailable until installed again; games run independently on a standalone Player. Manual backups are the recovery path. The same household IDs may be manually transferred across devices but usage and changes do not synchronize. No system clock manipulation countermeasures.
