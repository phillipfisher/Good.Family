namespace Good.Family.Core;

public enum FamilyStoreError
{
    /// <summary>Busy or temporarily unreachable. Retrying is reasonable.</summary>
    Transient,

    /// <summary>The file exists but is damaged or is not a Good Family store. It is never reset automatically.</summary>
    Damaged,

    /// <summary>Written by a newer, incompatible version. The app needs an update.</summary>
    TooNew,

    /// <summary>The OS or the provider refused access (signature, permission or sandbox).</summary>
    AccessDenied,

    /// <summary>The app is missing an entitlement or uses unsupported packaging.</summary>
    Misconfigured,

    /// <summary>Disk full or an I/O failure.</summary>
    StorageFailure,

    /// <summary>Someone else changed or removed the record being edited.</summary>
    Conflict,

    InvalidRequest,
}

/// <summary>Every store failure. A failure is never the same thing as an empty family.</summary>
public sealed class FamilyStoreException : Exception
{
    public FamilyStoreException(FamilyStoreError error, string message, Exception? inner = null)
        : base(message, inner) => Error = error;

    public FamilyStoreError Error { get; }
}

/// <summary>Operations a game is allowed to perform. There is no profile or permanent policy editing here.</summary>
public interface IFamilyClientStore
{
    Task<FamilySnapshot> GetSnapshotAsync(string gameId, CancellationToken cancellationToken = default);

    /// <summary>Atomically creates the default Player only when there is no active profile, then returns a snapshot.</summary>
    Task<FamilySnapshot> EnsureDefaultProfileAsync(string gameId, CancellationToken cancellationToken = default);

    Task<ProfileStatus> GetProfileStatusAsync(Guid profileId, CancellationToken cancellationToken = default);

    Task<byte[]?> GetPhotoAsync(Guid profileId, CancellationToken cancellationToken = default);

    Task<bool> VerifyProfilePinAsync(Guid profileId, string pin, CancellationToken cancellationToken = default);

    /// <summary>Records usage once per session and sequence. Returns the current profile, or null when it was deleted.</summary>
    Task<ProfileSummary?> RecordUsageAsync(UsageCheckpoint checkpoint, CancellationToken cancellationToken = default);

    /// <summary>False for a wrong PIN and also when no Family PIN is set.</summary>
    Task<bool> VerifyFamilyPinAsync(string pin, CancellationToken cancellationToken = default);

    Task<GrantResult> GrantWithFamilyPinAsync(Guid profileId, string gameId, string familyPin, TimeGrant grant, CancellationToken cancellationToken = default);
}

/// <summary>Full administration. Only the Good Family app uses this.</summary>
public interface IFamilyAdminStore : IFamilyClientStore
{
    Task<FamilyOverview> GetOverviewAsync(CancellationToken cancellationToken = default);

    Task<Guid> CreateProfileAsync(ProfileEdit edit, CancellationToken cancellationToken = default);

    /// <summary>Fails with <see cref="FamilyStoreError.Conflict"/> when the profile changed after it was read.</summary>
    Task UpdateProfileAsync(Guid profileId, ProfileEdit edit, long expectedRevision, CancellationToken cancellationToken = default);

    Task SetArchivedAsync(Guid profileId, bool archived, CancellationToken cancellationToken = default);

    Task DeleteProfileAsync(Guid profileId, CancellationToken cancellationToken = default);

    Task SetFamilyPinAsync(string? pin, CancellationToken cancellationToken = default);

    Task SetStartupBehaviorAsync(StartupBehavior startup, CancellationToken cancellationToken = default);

    /// <param name="profileId">The profile.</param>
    /// <param name="gameId">A game ID, or null for the combined allowance.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    Task<AllowanceToday> GetAllowanceTodayAsync(Guid profileId, string? gameId, CancellationToken cancellationToken = default);

    Task<AllowanceToday> GrantTodayAsync(Guid profileId, string? gameId, TimeGrant grant, CancellationToken cancellationToken = default);

    Task<AllowanceToday> ClearGrantTodayAsync(Guid profileId, string? gameId, CancellationToken cancellationToken = default);

    Task<CatalogState> GetCatalogStateAsync(CancellationToken cancellationToken = default);

    Task SaveCatalogStateAsync(CatalogState state, CancellationToken cancellationToken = default);

    Task<FamilyBackup> ExportAsync(CancellationToken cancellationToken = default);

    Task<RestoreSummary> RestoreAsync(FamilyBackup backup, RestoreMode mode, RestoreConflict conflict, CancellationToken cancellationToken = default);
}
