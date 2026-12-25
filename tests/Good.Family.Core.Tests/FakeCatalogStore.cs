using Good.Family.Core;

namespace Good.Family.Core.Tests;

/// <summary>Only the catalog members are used by these tests.</summary>
internal sealed class FakeCatalogStore : IFamilyAdminStore
{
    public CatalogState State { get; set; } = new(null, null, null, null, null);

    public Task<CatalogState> GetCatalogStateAsync(CancellationToken cancellationToken = default) => Task.FromResult(State);

    public Task SaveCatalogStateAsync(CatalogState state, CancellationToken cancellationToken = default)
    {
        State = state;
        return Task.CompletedTask;
    }

    public Task<FamilySnapshot> GetSnapshotAsync(string gameId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<FamilySnapshot> EnsureDefaultProfileAsync(string gameId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ProfileStatus> GetProfileStatusAsync(Guid profileId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<byte[]?> GetPhotoAsync(Guid profileId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<bool> VerifyProfilePinAsync(Guid profileId, string pin, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<bool> VerifyFamilyPinAsync(string pin, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ProfileSummary?> RecordUsageAsync(UsageCheckpoint checkpoint, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<GrantResult> GrantWithFamilyPinAsync(Guid profileId, string gameId, string familyPin, TimeGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<FamilyOverview> GetOverviewAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<Guid> CreateProfileAsync(ProfileEdit edit, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task UpdateProfileAsync(Guid profileId, ProfileEdit edit, long expectedRevision, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task SetArchivedAsync(Guid profileId, bool archived, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeleteProfileAsync(Guid profileId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task SetFamilyPinAsync(string? pin, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task SetStartupBehaviorAsync(StartupBehavior startup, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<AllowanceToday> GetAllowanceTodayAsync(Guid profileId, string? gameId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<AllowanceToday> GrantTodayAsync(Guid profileId, string? gameId, TimeGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<AllowanceToday> ClearGrantTodayAsync(Guid profileId, string? gameId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<FamilyBackup> ExportAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<RestoreSummary> RestoreAsync(FamilyBackup backup, RestoreMode mode, RestoreConflict conflict, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
