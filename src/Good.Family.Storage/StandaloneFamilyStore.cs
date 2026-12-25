using Good.Family.Core;

namespace Good.Family.Storage;

/// <summary>
/// Android only, and only while the Good Family app is not installed: one unrestricted local Player.
/// It is never used as a fallback for a store that exists but fails.
/// </summary>
public sealed class StandaloneFamilyStore(Guid playerId, TimeProvider time) : IFamilyClientStore
{
    public Task<FamilySnapshot> GetSnapshotAsync(string gameId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new FamilySnapshot(1, GameplayDay.Today(time), StartupBehavior.RememberLastPlayer, false, playerId, [Player()]));

    public Task<FamilySnapshot> EnsureDefaultProfileAsync(string gameId, CancellationToken cancellationToken = default) => GetSnapshotAsync(gameId, cancellationToken);

    public Task<ProfileStatus> GetProfileStatusAsync(Guid profileId, CancellationToken cancellationToken = default) =>
        Task.FromResult(profileId == playerId ? ProfileStatus.Active : ProfileStatus.Unknown);

    public Task<byte[]?> GetPhotoAsync(Guid profileId, CancellationToken cancellationToken = default) => Task.FromResult<byte[]?>(null);

    public Task<bool> VerifyProfilePinAsync(Guid profileId, string pin, CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task<bool> VerifyFamilyPinAsync(string pin, CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task<ProfileSummary?> RecordUsageAsync(UsageCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        return Task.FromResult(checkpoint.ProfileId == playerId ? Player() : null);
    }

    public Task<GrantResult> GrantWithFamilyPinAsync(Guid profileId, string gameId, string familyPin, TimeGrant grant, CancellationToken cancellationToken = default) =>
        Task.FromResult(new GrantResult(GrantOutcome.NoFamilyPin, null));

    private ProfileSummary Player() => new(
        playerId,
        ProfileRules.DefaultName,
        new AvatarRef(AvatarKind.Illustration, AvatarCatalog.DefaultId),
        false,
        AutoLockDelay.Never,
        ProfileAccess.Allowed,
        null,
        null,
        1);
}
