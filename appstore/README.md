# Good Family App Store release

The marketing version in the app project and listing.json must match. The library package version is independent and remains pinned by Good.Frame.

## Standard Good.Games actions (1.8.0)
- **iOS TestFlight**: confirm_upload on main; builds, runs tests, signs, verifies, uploads; preserves IPA and report.
- **Screenshot Maker**: main, no secrets; captures 8 screens on iPhone and 13-inch iPad; download both artifacts. Review the actual store PNGs, then place the selected PNGs in appstore/assets/iphone and appstore/assets/ipad in filename order.
- **Apple App Store Connect Metadata Upload**: enter 1.0.0 and preview first, then apply. Check upload_screenshots only with reviewed images present. App identity is discovered by exact registered bundle ID. Existing unmanaged media is never deleted or replaced. The app listing, Utilities category, supported age-rating content fields, review notes, review contact (copied from existing Good Pixel if missing), and processed build selection are separate from review submission.

## Owner checklist before submitting
- Verify the TestFlight build has processed and is selected. If initially absent, rerun metadata upload with apply checked.
- Confirm actual public listing screenshots, free price, availability, final age rating result and any remaining questionnaire fields, app privacy disclosures (no data collected; optional public catalog download), export compliance, content rights, and review contact. The script does not claim to complete account/legal declarations.
- Verify support and privacy pages on Good.Games.Website. The initial release needs no What's New text.
- The owner alone submits for review and releases: manual release.

Reviewed and committed store PNGs: [Screenshot Maker run 2](https://github.com/phillipfisher/Good.Family/actions/runs/51716476820) for 0.1.0. Eight images each, hashes in screenshot-selection.json. The marketing version changed without a visible UI change; new 1.0.0 capture is also queued. [Apple confirmed all 16 placements and supported age-rating fields](https://github.com/phillipfisher/Good.Family/actions/runs/51724395164). The existing 16 images have been visually inspected and chosen for the initial listing.

App Store Connect app ID: 6851855875. [Prepare listing](https://appstoreconnect.apple.com/apps/6851855875). [Initial 1.0.0 release preparation](https://github.com/phillipfisher/Good.Family/actions/runs/51723877133).

The one-time commerce readiness script verifies the existing free price schedule and enabled territory count, initializing an absent price as free only if the app is still unpublished. It never replaces price schedules, opens pre-orders, changes distribution regions or submits for review.

**Initial listing verified:** Apple accepted the listing metadata, review contact, Utilities, age-rating fields, and all 16 screenshots. [Pricing/availability check](https://github.com/phillipfisher/Good.Family/actions/runs/51724796860): base territory present, no readable manual prices, no configured availability. Set/confirm Free and select release territories in App Store Connect; no price overwrite or pre-order was attempted. App privacy and other owner declarations still need verification in App Store Connect. The automatic build-selection job runs for up to 60 minutes; if it times out, re-run the standard metadata action with apply enabled and screenshots unchecked after Apple processing.

**25 Dec 2026 — release selection:** Apple verified the latest eligible, processed TestFlight build 1.0.0 (4.1), selected it in place of 1.1, and re-verified all 16 existing reviewed screenshots (eight iPhone and eight iPad 13-inch) in the correct listing. [Verification and exact-source refresh run](https://github.com/phillipfisher/Good.Family/actions/runs/51743196891). The existing reviewed screenshot set predates the new profile-editor switch; replacement exports are being captured from the exact 4.1 source, pending visual validation. The explicit helper `.github/scripts/good-games/app-store-select-build.py --expected-build 4.1 --apply --verify-screenshots` verifies and selects only a specifically authorized eligible build, refuses to overwrite if a newer candidate exists, and verifies media without deleting unrelated placements. Do not use it to select an untested build. Final review and release remain the owner's decision.

**25 Dec 2026 — creative artwork:** the two reviewed creative PNGs are in `appstore/assets/promo` (universal header, 5244 × 2950) and `appstore/assets/search` (dedicated search image, 1920 × 1280), with SHA-256 hashes and source provenance in `creative-selection.json`. The artwork uses the approved Good.Family icon and an actual synthetic sample profile-screen capture. Reproduce the composition with `appstore/creative/generate.ps1`. Standard metadata sync can verify these reviewed files; the separate explicit `--creative-only --replace-creatives` operation may replace single-slot creative placements only and retains all previous assets in the library. No build, screenshot, review, or release changes are authorized by this creative operation.
