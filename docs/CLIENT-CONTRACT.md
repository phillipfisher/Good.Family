# Client integration contract (v1)

Implemented in `Good.Family.Client`. The game side is `IGameProfileHost`; the session is `FamilyClient`. Good.Frame wires both up, so a game normally touches only Good.Frame's `IGoodGame`; see its [quick start](https://github.com/phillipfisher/Good.Frame/blob/main/docs/QUICKSTART.md). The text below is the design the implementation follows; where a name differs, the code is authoritative.

Compatibility: the store records the schema version and the oldest client schema that may write to it. A client that is too old, or a store that is too new or damaged, reports an error and changes nothing.

Good.Family owns the public Good.Family.Client NuGet API; Good.Frame must consume this API and never access its database directly. Exact C# signatures to be agreed in phase 1 and committed alongside API tests; names below communicate intent rather than impose unimplemented signatures.

## Composition

Register client with DI and a stable GameId string, theme resources/localization, lifecycle adapter, and host callbacks. Supply a game-owned profile data interface:
- GetSummary(profileId): optional progress/selected frame for picker, no family read of actual save data.
- SaveAndCloseAsync(profileId, reason, cancellation): safe persistence and session termination.
- LoadAsync(profileId): open a game's own save/settings namespace.
- MigrateStandaloneAsync(oldLocalProfileId, familyDefaultId): idempotent; returns success/recoverable conflict explicitly.
- GetFramePresentation(profileId): selected frame (game owns achievement and artwork).
- NavigateMainMenu / NavigateProfileSelector / OpenFamilyManagement / ShowWarning or default themed UI.
- Clock/lifecycle and UI dispatcher abstractions injected for testability.

Client provides:
- Initialize, discover active profile list and last known revision, ensure default only when no active identities exist.
- Get per-profile eligibility result (Allowed, Blocked, TimeExhausted, Archived/Deleted, NeedsPin, StoreUnavailable); distinguish permanent block and transient conditions.
- Select/authenticate/start, end/save, lock, resume, switch from main menu, reconcile on shared changes, expose state/events.
- Read usage/remaining, record/checkpoint, warn/expire, validate Family PIN and grant scoped daily extension.
- Reusable profile selection, masked PIN entry with retry countdown, lock/limit warning, extension dialog, restricted/empty state, and Good Family CTA. Theme resources replace defaults; native UI accessible and localizable.
- No direct client admin write interface available to ordinary game UI for profile mutation/permanent policy changes. Client internal store operations necessary for default creation, usage and valid overrides only. Family App owns administrative views.

Separate profile-authenticated state and foreground play session. Maintain game-local remembered profile, frame data/progress and authentication state. Callbacks serialize transition and handle cancellation; do not allow gameplay until successful load/eligibility. Never expose plaintext PINs through picker DTO or logging; plaintext is retrievable to Good Family admin only by design. Family app can reveal them without auth.

Use versioned types and backward-compatible package updates; explicitly describe supported older provider/schema versions. Family library must not reference Good.Frame. Include package metadata, example host, quick-start usage, local feed packaging and deterministic test fixtures. Use stable game IDs defined by Good.Frame catalog. Provide a migration guide for existing games without modifying them during initial vertical slice.

## Prevent In-Game Deletes

Every game must call `FamilyDeleteGuard.AllowAsync` (or `FamilyClient.RequestDeleteAsync`) before it deletes, resets or replaces a player's progress, and must keep those buttons visible. A protected player then needs the Family PIN for that one action. Rules, code and a test list: [DELETE-PROTECTION.md](DELETE-PROTECTION.md).

## Error behavior

Store absence on Android has intentional standalone mode; all other store failures must be surfaced separately. A missing/corrupt/too-new database must not be interpreted as an empty family. UI should explain unavailable controls, retry or open Good Family. Do not force app installation on iOS/Windows shared mode; Android fallback documented. Validate entitlement/signature/package identity on real platform builds.

## Host acceptance

Two independently packaged sample games using Good.Frame and the same family store must show the same profiles and policies, but maintain independent saves, frames, last active profile, authentication and navigation. The host's own theme must work without forking family UI. Prove cross-app updates, time accounting, fallback/migration and safe saves before integration into Good Merge, Good Pixel, Good Gulp and later games.
