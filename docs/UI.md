# Screen and interaction design

Design direction: calm, profile-centric, family-friendly, light neutral surfaces and simple controls; no monetization or marketing clutter. The shared [UI](https://github.com/phillipfisher/Good.Games/blob/main/docs/UI-STANDARDS.md), [accessibility](https://github.com/phillipfisher/Good.Games/blob/main/docs/ACCESSIBILITY.md) and [brand](https://github.com/phillipfisher/Good.Games/blob/main/docs/BRAND.md) standards apply. The palette (warm off-white, deep green accent, charcoal text) is Good Family's own; Good.Games has approved icon colors only, no UI colors. Use native accessible text sizes, focus, screen reader names and touch targets. Responsive layouts for phone portrait/landscape, tablets and Windows. Every game can theme the shared picker/PIN/limit components to its own aesthetic. Keep all controls functional; no fake buttons.

## Good Family home

    Good Family                         Settings
    Your family
    [avatar] Player              >    PIN/no PIN · summary
    [avatar] Mom                 >
    [avatar] Child               >
    + Add family member
    Family PIN     Backup & Restore
    Archived       Game Catalog

Top-level profile list is central. Selecting card opens one scrollable editor. Settings includes shared startup preference, version, privacy and license information, all readable offline. No playtime history or scheduled-hours screens. No installed-game badges or detection.

## Single scrollable profile editor

    < Back       Edit profile       Done
                    (avatar)
                  Change avatar
    Profile name [ editable name ]
    Profile PIN  [ •••• ] [show/hide]    (blank = none)
    Automatically lock [5 minutes v]
    Prevent In-Game Deletes [toggle]     (off; warns when no Family PIN is set)
    Combined daily playtime
      Weekdays     [2 hours v]
      Weekends     [3 hours v]
    Game access and limits
      Good Pixel     Allowed [toggle]
        Weekdays     [1 hour v]
        Weekends     [2 hours v]
      Good Merge     Allowed [toggle]
        Weekdays     [1 hour v]
        Weekends     [unlimited v]
      Good Gulp      Blocked [toggle]
      ...every catalog entry, with planned labels where applicable
    Archive profile
    Permanently delete profile

Use optional time fields with clear unlimited state and validation; offer reasonable presets plus exact custom duration if needed. Blocked game's configured limits preserved, hidden/disabled until reallowed. Provide current-day additional-time action within management, not reporting. Changes persist transactionally on Done; cancel/back handles unsaved edits clearly. Add profile uses the same editor with default values; archive/deletion confirm consequences (game progress is retained); archived screen allows restore or confirmed deletion.

## Avatar picker

Original illustrated gallery, immediately available. Import local photo action → system picker → preview/crop → confirm. Stable default fallback for missing images. No earned avatar panel; no frame editing in Good Family. Create original family-friendly artwork set (~30 suggested), review visual consistency and rights, export square high-resolution source and optimized app assets; no emoji as final default artwork. Use asset manifest stable IDs. This repo initialization does not supply final art.

## Family PIN and settings

Family PIN field masked, reveal/edit/remove; no fixed digit count and empty disables. Explain it permits only time extensions and single protected deletes inside games. No account/password recovery. Shared startup: remember last player vs show picker each launch. Game Catalog settings: list all catalog games, last check/success, refresh action, error only here; offline cache. Backup & Restore: export full family, import validated file → replace/merge → matching-data precedence once, default keep existing → summary/confirm; show readable-PIN/photo warning, validation error and completion status. Archived profiles list with restore. No global access gate.

## Reusable in-game screens (theme from host)

- Profile selection: cards with avatar, name, game-specific frame, optional progress, lock indicator. Blocked cards visible disabled (not just hidden); exhausted profiles show time explanation/extension option if permitted. CTA to Good Family (open or offer store/install info as appropriate; do not require installation). No profile mutation tools inside game. Only select from main menu or initial/locked/expired entry.
- PIN modal: profile name, numeric input masked, submit/back; wrong PIN error and visible 5s retry countdown; cancellation doesn't unlock. Separate Family PIN modal for time extension; correct family PIN cannot authenticate a profile.
- Delete approval: opened by the game's own visible delete or reset button for a protected player. Names the action, takes the Family PIN once, Allow once or Back. Without a Family PIN it explains what a parent can do.
- Warning: unobtrusive five-minute remaining notice, dismissible; expiry stops play and saves, then returns to picker.
- Time expired: explain restriction, Family PIN extension option if set, alternative eligible profiles; no bypass of game block. Extra time chooser +5/+15/+30/+60 minutes or Unlimited for today; explain scope and 4 AM reset.
- New avatar frame reward (host owned): preview, name, Equip Frame, Maybe Later; selection gallery owns earned frames only + no frame. Display game-specific frame on profile picker and menu.

Verify light/dark theme contrast, localization/long text, keyboard/Touch, VoiceOver/TalkBack/Narrator, reduced-motion and orientation. Don't disable system accessibility. Screen inventory can consolidate pages/modals, preserving behaviors.
