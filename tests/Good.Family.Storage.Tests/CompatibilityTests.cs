using Good.Family.Core;
using Good.Family.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Good.Family.Storage.Tests;

/// <summary>
/// Opens files written by 0.1.0-preview.1, the version already on people's devices. The fixtures are synthetic and frozen:
/// never regenerate them to make a test pass. Add a new pair when the schema or backup format changes.
/// </summary>
public sealed class CompatibilityTests : IDisposable
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly Guid Kid = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Old = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private readonly string _dir = Directory.CreateTempSubdirectory("goodfamily").FullName;
    private readonly FakeTimeProvider _time = new(DateTimeOffset.Parse("2026-12-21T12:00:00Z"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dir, true);
    }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Fact]
    public async Task Existing_database_keeps_identities_rules_and_default_player()
    {
        var path = Path.Combine(_dir, "family.db");
        File.Copy(Fixture("family-v1.db"), path);
        var store = new SqliteFamilyStore(path, _time);

        await AssertFamilyAsync(store);
        Assert.Equal(Kid, (await store.EnsureDefaultProfileAsync("good-pixel", Ct)).Profiles.Single().Id);
        Assert.Equal(2, (await store.GetOverviewAsync(Ct)).Profiles.Count);
    }

    [Theory]
    [InlineData(RestoreMode.Merge)]
    [InlineData(RestoreMode.Replace)]
    public async Task Existing_backup_restores_the_same_identities_and_rules(RestoreMode mode)
    {
        await using var file = File.OpenRead(Fixture("family-v1.goodfamilybackup"));
        var store = new SqliteFamilyStore(Path.Combine(_dir, "family.db"), _time);
        await store.RestoreAsync(await BackupFile.ReadAsync(file, Ct), mode, RestoreConflict.KeepExisting, Ct);

        await AssertFamilyAsync(store);
    }

    private static async Task AssertFamilyAsync(SqliteFamilyStore store)
    {
        var family = await store.GetOverviewAsync(Ct);
        Assert.Equal(("0099", StartupBehavior.AlwaysShowPicker), (family.Settings.FamilyPin, family.Settings.Startup));

        var kid = family.Profiles.Single(p => p.Id == Kid);
        Assert.Equal(("Kid", "0012", AutoLockDelay.Never, false), (kid.Name, kid.Pin, kid.AutoLock, kid.Archived));
        Assert.Equal((AvatarKind.Photo, "fox"), (kid.Avatar.Kind, kid.Avatar.AssetId));
        Assert.NotEmpty((await store.GetPhotoAsync(Kid, Ct))!);
        Assert.Equal(new WeeklyAllowance(TimeSpan.FromHours(2), null), kid.Combined);
        Assert.Equal(new GamePolicy(true, new WeeklyAllowance(TimeSpan.Zero, TimeSpan.FromMinutes(45))), kid.Games["good-gulp"]);
        Assert.True(kid.Games["never-heard-of-it"].Blocked);

        var old = family.Profiles.Single(p => p.Id == Old);
        Assert.Equal(("Old", true, (string?)null), (old.Name, old.Archived, old.Pin));

        var seenByGame = (await store.GetSnapshotAsync("good-gulp", Ct)).Profiles.Single();
        Assert.Equal((Kid, ProfileAccess.Blocked), (seenByGame.Id, seenByGame.Access));
    }
}
