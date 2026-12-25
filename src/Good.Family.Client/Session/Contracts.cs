using Good.Family.Core;

namespace Good.Family.Client;

public enum SessionEndReason
{
    SwitchPlayer,
    Locked,
    TimeExpired,
    Blocked,
    ProfileRemoved,

    /// <summary>The shared store stopped answering, or Good Family was uninstalled on Android.</summary>
    StoreUnavailable,
}

/// <summary>Optional per-game text and frame for one profile card. Good Family itself never sees this.</summary>
public sealed record GameProfileInfo(string? Progress = null, AvatarFrame? Frame = null);

/// <summary>A game-owned cosmetic frame. The image is drawn over the avatar and should be a transparent square.</summary>
public sealed record AvatarFrame(string Id, string Name, ImageSource Image);

/// <param name="FromProfileId">The local Player, or null for saves made before the game knew about profiles.</param>
/// <param name="ToProfileId">The shared profile that receives the data.</param>
/// <param name="Resolution">Set only after a conflict was shown and somebody chose.</param>
public sealed record MigrationRequest(Guid? FromProfileId, Guid ToProfileId, MigrationResolution Resolution = MigrationResolution.None);

public enum MigrationResolution
{
    None,

    /// <summary>Keep using the target's save. The other save must stay stored.</summary>
    KeepTarget,

    /// <summary>Make the source's save current. The target's previous save must stay stored.</summary>
    UseSource,
}

public enum MigrationResult
{
    /// <summary>Data is now under the target, or there was nothing to move.</summary>
    Completed,

    /// <summary>Both sides hold progress. Nothing was changed.</summary>
    Conflict,
}

/// <summary>
/// Implemented by each game, which alone owns its saves. Calls are serialized and arrive on the UI thread.
/// Do not call back into <see cref="FamilyClient"/> from these methods and await the result.
/// </summary>
public interface IGameProfileHost
{
    Task<GameProfileInfo> GetInfoAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>Opens the save and settings of this profile. Throwing leaves the player on the picker.</summary>
    Task LoadAsync(ProfileSummary profile, CancellationToken cancellationToken);

    /// <summary>Durably saves without ending play. Called when the app goes to the background.</summary>
    Task SaveAsync(Guid profileId, CancellationToken cancellationToken);

    /// <summary>
    /// Stops play and durably saves. Throw when saving fails: play stays blocked and the call is retried later,
    /// so unsaved progress must be kept in memory until this succeeds.
    /// </summary>
    Task SaveAndCloseAsync(Guid profileId, SessionEndReason reason, CancellationToken cancellationToken);

    /// <summary>True while saves from before profiles existed still have to be given to the default player.</summary>
    Task<bool> HasPreProfileDataAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    /// <summary>Idempotent and transactional. Never overwrite a non-empty target; return <see cref="MigrationResult.Conflict"/>.</summary>
    Task<MigrationResult> MigrateAsync(MigrationRequest request, CancellationToken cancellationToken);
}

public enum StoreMode
{
    Shared,

    /// <summary>Android without the Good Family app: one local Player and no restrictions.</summary>
    Standalone,
}

/// <summary>Finds the authoritative store on this platform.</summary>
public interface IFamilyStoreLocator
{
    /// <summary>
    /// Returns the shared store, or null only when central storage is legitimately not installed (Android).
    /// Every other problem must throw <see cref="FamilyStoreException"/>.
    /// </summary>
    Task<IFamilyClientStore?> LocateAsync(CancellationToken cancellationToken);

    /// <summary>Raised when the platform reports a shared change. Polling covers platforms without notifications.</summary>
    event EventHandler? Changed;
}

/// <summary>Runs host callbacks where the game expects them.</summary>
public interface IFamilyDispatcher
{
    Task InvokeAsync(Func<Task> action);
}

public sealed class DirectDispatcher : IFamilyDispatcher
{
    public Task InvokeAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return action();
    }
}

public sealed record FamilyClientOptions(string GameId, string LocalStatePath)
{
    /// <summary>How often usage is stored and shared rules are re-read. Also the most time a crash can leave uncounted.</summary>
    public TimeSpan CheckpointInterval { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan WarningThreshold { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>How long a running session tolerates a failing store before it saves and stops.</summary>
    public TimeSpan StoreFailureTolerance { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Off only in tests that drive checkpoints by hand.</summary>
    public bool AutomaticCheckpoints { get; init; } = true;
}

public enum FamilyClientState
{
    NotInitialized,
    SelectingProfile,

    /// <summary>A protected profile was locked, or resumes at startup, and needs its PIN.</summary>
    Locked,
    Playing,

    /// <summary>Play has stopped but the game could not save. Call RetryAsync.</summary>
    SaveFailed,
    MigrationConflict,
    StoreUnavailable,
}

public enum SelectOutcome
{
    Started,
    NeedsPin,
    WrongPin,

    /// <summary>A wrong PIN was entered less than five seconds ago.</summary>
    RetryLater,
    Blocked,
    TimeExhausted,
    Unavailable,
    LoadFailed,
    SaveFailed,
    StoreUnavailable,
}

public sealed record SelectResult(SelectOutcome Outcome, TimeSpan RetryAfter = default);

public enum ExtendOutcome
{
    Granted,
    WrongPin,
    RetryLater,
    NoFamilyPin,
    Blocked,
    Unavailable,
    StoreUnavailable,
}

public sealed record ExtendResult(ExtendOutcome Outcome, TimeSpan RetryAfter = default, TimeSpan? Remaining = null);

public enum DeleteOutcome
{
    /// <summary>Go ahead, with this one action only.</summary>
    Allowed,

    /// <summary>Prevent In-Game Deletes is on. Ask for the Family PIN.</summary>
    NeedsFamilyPin,
    WrongPin,
    RetryLater,

    /// <summary>Prevent In-Game Deletes is on, but no Family PIN exists. A parent has to use Good Family.</summary>
    NoFamilyPin,

    /// <summary>Nobody is playing any more, or the player was removed.</summary>
    Unavailable,
    StoreUnavailable,
}

public sealed record DeleteResult(DeleteOutcome Outcome, TimeSpan RetryAfter = default);

public sealed record ProfileCard(ProfileSummary Profile, GameProfileInfo Info);

public sealed record PickerModel(IReadOnlyList<ProfileCard> Cards, bool CanExtendTime, StoreMode Mode)
{
    public bool NothingPlayable => Cards.Count > 0 && Cards.All(c => c.Profile.Access != ProfileAccess.Allowed);
}

public sealed class TimeWarningEventArgs(TimeSpan remaining) : EventArgs
{
    public TimeSpan Remaining { get; } = remaining;
}
