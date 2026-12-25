# Place in the Good Games ecosystem

Reviewed 24 December 2026 against Good.Games 1.0.0 (`34ac672`), Good.Frame (`2f61f63`) and GoodPixel (`7bace63`).

## What is shared, and from where

| Subject | Source | How Good Family uses it |
|---|---|---|
| Official games and IDs | Good.Frame `catalog/` | Copied at a pinned commit, checked in CI, refreshed at run time |
| Profiles, PINs, limits, their screens and theme | `Good.Family.Client` | The app uses the same avatar view, styles and store code as the games |
| Game shell, player badge, frames | Good.Frame | Not used: Good Family is not a game, and a reference back would be circular |
| Portfolio rules | Good.Games | Read by people and coding agents, never by the app |
| Versions | .NET SDK 11.0.101, MAUI 11.0.20, SkiaSharp 4.159.0, xUnit 4.0.4 | Equal to Good.Frame and GoodPixel |

## Conflicts found and how they were settled

| Conflict | Resolution |
|---|---|
| Good Family had its own green icon, while Good.Games wants the dark blue and purple look (`docs/BRAND.md`) | The owner chose the Good.Games Good Family icon on 24 December 2026; its two layers are copied unchanged |
| Good.Games lists Good Draw as a product; Good.Frame's catalog does not have it (`docs/CATALOG.md`) | Resolved: owner approved Good Draw in Good.Frame catalog revision 2; the bundled copy now includes planned `good-draw` and online refresh uses the same source. |
| `CLAUDE.md` still described the first build phases | Rewritten for a released test app |
| `LICENSE` is AGPL-3.0, but the package metadata said GPL-3.0 | Metadata corrected to AGPL-3.0-only |
| UI colors: Good.Games previously had approved icon colors only | Resolved by owner-approved shared UI palette, native typography and component style in Good.Games; adopting them in existing screens is a separate app implementation task. |

## Changes other repositories need

Nothing here was changed from this repository.

- **Good.Frame:** correct the same license metadata in `Directory.Build.props`; update `CLAUDE.md`, which still starts at phase 1; record the real iPhone test in `docs/STATUS.md`.
- **Good.Games:** update the Good Family and Good Pixel rows in `docs/ROADMAP.md` with the iPhone test.
- **GoodPixel:** mention shared players, PINs and play time in `PRIVACY.md`; check whether picked photos and backups also stay in the Android cache, as they did here.
- **Good.Frame:** pin `Good.Family.Client` 0.1.0-preview.3 (`GoodFamilyVersion` and `eng/good-family.ref`), raise its own version, link [DELETE-PROTECTION.md](DELETE-PROTECTION.md) from its quick start, and add a reset button to a sample. Its job in this repository's CI fails until then, because the pin is exact.
- **Good.Games:** name Prevent In-Game Deletes in `docs/FAMILY-INTEGRATION.md` and the release checklist, so that every game brief includes it.
- **GoodPixel and every other game:** adopt the new packages and call `FamilyDeleteGuard` before each delete, reset, "clear completed" and replacing restore. Until then a game ignores the setting.
- **Every Android app:** choose one signing key before the first Google Play upload.
