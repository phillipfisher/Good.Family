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
