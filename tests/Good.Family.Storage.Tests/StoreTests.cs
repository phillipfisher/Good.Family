using Good.Family.Core;
using Good.Family.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Good.Family.Storage.Tests;

public sealed class StoreTests : IDisposable
{
    private const string A = "game-a";
    private const string B = "game-b";
    private static readonly byte[] Photo = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private readonly string _dir = Directory.CreateTempSubdirectory("goodfamily").FullName;
    private readonly FakeTimeProvider _time = new(DateTimeOffset.Parse("2026-12-21T12:00:00Z")); // Monday, UTC zone
    private readonly SqliteFamilyStore _store;

    public StoreTests() => _store = new SqliteFamilyStore(DbPath, _time);

    private string DbPath => Path.Combine(_dir, "family.db");

    private DateOnly Today => GameplayDay.Today(_time);

    public void Dispose() => Directory.Delete(_dir, true);

    private static ProfileEdit Edit(string name = "Kid") => ProfileEdit.CreateNew(name);

    private static TimeSpan M(int minutes) => TimeSpan.FromMinutes(minutes);

    private Task<ProfileSummary?> UseAsync(Guid id, string game, int minutes, Guid? session = null, long sequence = 1, DateOnly? day = null) =>
        _store.RecordUsageAsync(new UsageCheckpoint(session ?? Guid.NewGuid(), sequence, id, game, [new UsageSlice(day ?? Today, M(minutes))]), Ct);

    private async Task<ProfileSummary> GetAsync(Guid id, string game = A) => (await _store.GetSnapshotAsync(game, Ct)).Profiles.Single(p => p.Id == id);

    [Fact]
    public async Task Concurrent_first_launches_create_exactly_one_default()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 16).Select(i => new SqliteFamilyStore(DbPath, _time).EnsureDefaultProfileAsync(i % 2 == 0 ? A : B, Ct)));
        var id = Assert.Single(results.SelectMany(r => r.Profiles).Select(p => p.Id).Distinct());
        Assert.All(results, r => Assert.Equal(id, r.DefaultProfileId));
        Assert.Equal(ProfileRules.DefaultName, results[0].Profiles[0].Name);
    }

    [Fact]
    public async Task Reading_an_empty_store_creates_no_profile() => Assert.Empty((await _store.GetSnapshotAsync(A, Ct)).Profiles);

    [Fact]
    public async Task Inaccessible_profiles_never_cause_a_new_default()
    {
        await _store.CreateProfileAsync(Edit("Blocked") with { Games = new Dictionary<string, GamePolicy> { [A] = new(true, WeeklyAllowance.Unlimited) } }, Ct);
        await _store.CreateProfileAsync(Edit("Exhausted") with { Combined = new WeeklyAllowance(TimeSpan.Zero, TimeSpan.Zero) }, Ct);
        await _store.CreateProfileAsync(Edit("Locked") with { Pin = "0" }, Ct);
        var snapshot = await _store.EnsureDefaultProfileAsync(A, Ct);
        Assert.Equal([ProfileAccess.Blocked, ProfileAccess.TimeExhausted, ProfileAccess.Allowed], snapshot.Profiles.Select(p => p.Access));
    }

    [Fact]
    public async Task Archiving_the_last_profile_leads_to_a_new_player_on_next_launch()
    {
        var first = (await _store.EnsureDefaultProfileAsync(A, Ct)).Profiles[0].Id;
        await _store.SetArchivedAsync(first, true, Ct);
        Assert.Empty((await _store.GetSnapshotAsync(A, Ct)).Profiles);
        var next = await _store.EnsureDefaultProfileAsync(A, Ct);
        Assert.NotEqual(first, Assert.Single(next.Profiles).Id);
        Assert.Equal(ProfileStatus.Archived, await _store.GetProfileStatusAsync(first, Ct));
        await _store.SetArchivedAsync(first, false, Ct);
        Assert.Equal(2, (await _store.GetSnapshotAsync(A, Ct)).Profiles.Count);
    }

    [Fact]
    public async Task Edits_keep_identity_and_detect_stale_writes()
    {
        var id = await _store.CreateProfileAsync(Edit() with { Pin = "0012", NewPhoto = Photo, AvatarKind = AvatarKind.Photo }, Ct);
        var details = (await _store.GetOverviewAsync(Ct)).Profiles.Single();
        Assert.Equal("0012", details.Pin);
        await _store.UpdateProfileAsync(id, Edit("Renamed") with { AvatarKind = AvatarKind.Photo }, details.Revision, Ct);
        var after = (await _store.GetOverviewAsync(Ct)).Profiles.Single();
        Assert.Equal((id, "Renamed", null), (after.Id, after.Name, after.Pin));
        Assert.Equal(details.Avatar.PhotoRevision, after.Avatar.PhotoRevision);
        Assert.Equal(Photo, await _store.GetPhotoAsync(id, Ct));
        var ex = await Assert.ThrowsAsync<FamilyStoreException>(() => _store.UpdateProfileAsync(id, Edit("Stale"), details.Revision, Ct));
        Assert.Equal(FamilyStoreError.Conflict, ex.Error);
    }

    [Fact]
    public async Task Deleted_profiles_are_remembered_and_never_recreated_by_usage()
    {
        var id = await _store.CreateProfileAsync(Edit(), Ct);
        await _store.DeleteProfileAsync(id, Ct);
        Assert.Null(await UseAsync(id, A, 5));
        Assert.Equal(ProfileStatus.Deleted, await _store.GetProfileStatusAsync(id, Ct));
        Assert.Equal(ProfileStatus.Unknown, await _store.GetProfileStatusAsync(Guid.NewGuid(), Ct));
        Assert.Empty((await _store.GetSnapshotAsync(A, Ct)).Profiles);
    }

    [Fact]
    public async Task Pin_verification_is_exact_text()
    {
        var id = await _store.CreateProfileAsync(Edit() with { Pin = "007" }, Ct);
        Assert.False(await _store.VerifyProfilePinAsync(id, "7", Ct));
        Assert.False(await _store.VerifyProfilePinAsync(id, "", Ct));
        Assert.True(await _store.VerifyProfilePinAsync(id, "007", Ct));
    }

    [Fact]
    public async Task Usage_is_idempotent_and_combined_across_games_but_not_profiles()
    {
        var limits = Edit() with { Combined = new WeeklyAllowance(M(60), null), Games = new Dictionary<string, GamePolicy> { [A] = new(false, new WeeklyAllowance(M(30), null)) } };
        var id = await _store.CreateProfileAsync(limits, Ct);
        var other = await _store.CreateProfileAsync(limits with { Name = "Other" }, Ct);
        var session = Guid.NewGuid();
        await UseAsync(id, A, 10, session);
        await UseAsync(id, A, 10, session); // repeated delivery
        var a = await UseAsync(id, A, 5, session, 2);
        Assert.Equal((M(45), M(15)), (a!.CombinedRemaining, a.GameRemaining));
        var b = await UseAsync(id, B, 45);
        Assert.Equal((ProfileAccess.TimeExhausted, null), (b!.Access, b.GameRemaining));
        Assert.Equal(M(60), (await GetAsync(other)).CombinedRemaining);
    }

    [Fact]
    public async Task Concurrent_games_never_lose_increments()
    {
        var id = await _store.CreateProfileAsync(Edit() with { Combined = new WeeklyAllowance(M(1000), null) }, Ct);
        await Task.WhenAll(new[] { A, B }.Select(async game =>
        {
            var store = new SqliteFamilyStore(DbPath, _time);
            var session = Guid.NewGuid();
            for (var i = 1; i <= 40; i++)
            {
                await store.RecordUsageAsync(new UsageCheckpoint(session, i, id, game, [new UsageSlice(Today, M(1))]), Ct);
            }
        }));
        Assert.Equal(M(920), (await GetAsync(id)).CombinedRemaining);
    }

    [Fact]
    public async Task New_day_resets_usage_and_extra_time_and_switches_to_weekend_limits()
    {
        _time.SetUtcNow(DateTimeOffset.Parse("2026-12-26T03:00:00Z")); // still Friday
        await _store.SetFamilyPinAsync("0000", Ct);
        var id = await _store.CreateProfileAsync(Edit() with { Combined = new WeeklyAllowance(M(30), M(90)) }, Ct);
        await UseAsync(id, A, 30);
        await _store.GrantWithFamilyPinAsync(id, A, "0000", TimeGrant.UnlimitedToday, Ct);
        Assert.Null((await GetAsync(id)).Remaining);
        _time.Advance(TimeSpan.FromHours(1)); // Saturday 04:00
        Assert.Equal(M(90), (await GetAsync(id)).Remaining);
        await UseAsync(id, A, 1);
        using var connection = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT (SELECT count(*) FROM usage_today) || ',' || (SELECT count(*) FROM extra_today)";
        Assert.Equal("1,0", command.ExecuteScalar()); // no history
    }

    [Fact]
    public async Task Family_pin_grants_time_only()
    {
        var id = await _store.CreateProfileAsync(Edit() with
        {
            Pin = "1",
            Combined = new WeeklyAllowance(TimeSpan.Zero, null),
            Games = new Dictionary<string, GamePolicy> { [B] = new(true, WeeklyAllowance.Unlimited) },
        }, Ct);
        Assert.Equal(GrantOutcome.NoFamilyPin, (await _store.GrantWithFamilyPinAsync(id, A, "", new TimeGrant(5), Ct)).Outcome);
        await _store.SetFamilyPinAsync("0042", Ct);
        Assert.Equal(GrantOutcome.WrongPin, (await _store.GrantWithFamilyPinAsync(id, A, "42", new TimeGrant(5), Ct)).Outcome);
        Assert.Equal(GrantOutcome.GameBlocked, (await _store.GrantWithFamilyPinAsync(id, B, "0042", TimeGrant.UnlimitedToday, Ct)).Outcome);
        var granted = await _store.GrantWithFamilyPinAsync(id, A, "0042", new TimeGrant(15), Ct);
        Assert.Equal((GrantOutcome.Granted, M(15)), (granted.Outcome, granted.Profile!.Remaining));
        Assert.False(await _store.VerifyProfilePinAsync(id, "0042", Ct));
        Assert.Equal(TimeSpan.Zero, (await _store.GetOverviewAsync(Ct)).Profiles[0].Combined.Weekday); // permanent policy untouched
        await Assert.ThrowsAsync<ArgumentException>(() => _store.GrantWithFamilyPinAsync(id, A, "0042", new TimeGrant(500), Ct));
    }

    [Fact]
    public async Task Admin_grant_affects_one_allowance_only()
    {
        var id = await _store.CreateProfileAsync(Edit() with
        {
            Combined = new WeeklyAllowance(TimeSpan.Zero, null),
            Games = new Dictionary<string, GamePolicy> { [A] = new(false, new WeeklyAllowance(TimeSpan.Zero, null)) },
        }, Ct);
        Assert.Equal(M(30), (await _store.GrantTodayAsync(id, A, new TimeGrant(30), Ct)).Remaining);
        Assert.Equal(ProfileAccess.TimeExhausted, (await GetAsync(id)).Access);
        await _store.GrantTodayAsync(id, null, new TimeGrant(5), Ct);
        Assert.Equal(M(5), (await GetAsync(id)).Remaining);
        await _store.ClearGrantTodayAsync(id, null, Ct);
        Assert.Equal(ProfileAccess.TimeExhausted, (await GetAsync(id)).Access);
    }

    [Fact]
    public async Task Backup_round_trip_reconnects_original_ids_and_excludes_daily_state()
    {
        await _store.SetFamilyPinAsync("0000", Ct);
        var id = await _store.CreateProfileAsync(Edit() with { Pin = "01", NewPhoto = Photo, AvatarKind = AvatarKind.Photo, Combined = new WeeklyAllowance(M(60), null) }, Ct);
        await UseAsync(id, A, 20);
        var backup = await _store.ExportAsync(Ct);

        var fresh = new SqliteFamilyStore(Path.Combine(_dir, "other", "family.db"), _time);
        var summary = await fresh.RestoreAsync(backup, RestoreMode.Merge, RestoreConflict.KeepExisting, Ct);
        Assert.Equal(new RestoreSummary(1, 0, 0, 0, true), summary);
        var restored = (await fresh.GetSnapshotAsync(A, Ct)).Profiles.Single();
        Assert.Equal((id, M(60)), (restored.Id, restored.Remaining));
        Assert.Equal(Photo, await fresh.GetPhotoAsync(id, Ct));
        Assert.True((await fresh.GetSnapshotAsync(A, Ct)).HasFamilyPin);
    }

    [Fact]
    public async Task Restore_conflict_choice_applies_to_profiles_and_settings()
    {
        await _store.SetFamilyPinAsync("1", Ct);
        var id = await _store.CreateProfileAsync(Edit("Before") with { Combined = new WeeklyAllowance(M(60), null) }, Ct);
        var backup = await _store.ExportAsync(Ct);
        await _store.SetFamilyPinAsync("2", Ct);
        await _store.UpdateProfileAsync(id, Edit("After") with { Combined = new WeeklyAllowance(M(60), null) }, (await _store.GetOverviewAsync(Ct)).Profiles[0].Revision, Ct);
        await UseAsync(id, A, 10);

        await _store.RestoreAsync(backup, RestoreMode.Merge, RestoreConflict.KeepExisting, Ct);
        var kept = await _store.GetOverviewAsync(Ct);
        Assert.Equal(("After", "2"), (kept.Profiles.Single().Name, kept.Settings.FamilyPin));

        await _store.RestoreAsync(backup, RestoreMode.Merge, RestoreConflict.UseBackup, Ct);
        var used = await _store.GetOverviewAsync(Ct);
        Assert.Equal(("Before", "1"), (used.Profiles.Single().Name, used.Settings.FamilyPin));
        Assert.Equal(M(50), (await GetAsync(id)).Remaining); // today's usage is not reset by a restore
    }

    [Fact]
    public async Task Replace_removes_other_identities_and_restore_overrides_deletion()
    {
        var id = await _store.CreateProfileAsync(Edit(), Ct);
        var backup = await _store.ExportAsync(Ct);
        await _store.DeleteProfileAsync(id, Ct);
        var extra = await _store.CreateProfileAsync(Edit("Extra"), Ct);
        await _store.RestoreAsync(backup, RestoreMode.Replace, RestoreConflict.UseBackup, Ct);
        Assert.Equal(ProfileStatus.Active, await _store.GetProfileStatusAsync(id, Ct));
        Assert.Equal(ProfileStatus.Deleted, await _store.GetProfileStatusAsync(extra, Ct));
        Assert.Equal(id, (await _store.GetSnapshotAsync(A, Ct)).DefaultProfileId);
    }

    [Fact]
    public async Task Failed_restore_changes_nothing()
    {
        var id = await _store.CreateProfileAsync(Edit(), Ct);
        var backup = await _store.ExportAsync(Ct);
        var broken = backup with { Profiles = [backup.Profiles[0] with { Id = Guid.NewGuid() }, backup.Profiles[0] with { Id = Guid.NewGuid(), Name = null! }] };
        await Assert.ThrowsAsync<FamilyStoreException>(() => _store.RestoreAsync(broken, RestoreMode.Replace, RestoreConflict.UseBackup, Ct));
        Assert.Equal(id, (await _store.GetOverviewAsync(Ct)).Profiles.Single().Id);
    }

    [Fact]
    public async Task Cancelled_operation_rolls_back()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.CreateProfileAsync(Edit(), cts.Token));
        Assert.Empty((await _store.GetOverviewAsync(Ct)).Profiles);
    }

    [Theory]
    [InlineData("this is certainly not a database file, it is only text that is long enough")]
    public async Task Damaged_store_is_reported_and_left_alone(string content)
    {
        await File.WriteAllTextAsync(DbPath, content, Ct);
        var ex = await Assert.ThrowsAsync<FamilyStoreException>(() => _store.EnsureDefaultProfileAsync(A, Ct));
        Assert.Equal(FamilyStoreError.Damaged, ex.Error);
        Assert.Equal(content, await File.ReadAllTextAsync(DbPath, Ct));
    }

    [Fact]
    public async Task Foreign_database_is_not_adopted()
    {
        Sql("CREATE TABLE something (x)");
        Assert.Equal(FamilyStoreError.Damaged, (await Assert.ThrowsAsync<FamilyStoreException>(() => _store.GetSnapshotAsync(A, Ct))).Error);
    }

    [Fact]
    public async Task Newer_schema_is_used_only_when_declared_compatible()
    {
        var id = await _store.CreateProfileAsync(Edit(), Ct);
        Sql("ALTER TABLE profiles ADD COLUMN future TEXT; PRAGMA user_version = 99;");
        Assert.Equal(id, (await _store.GetSnapshotAsync(A, Ct)).Profiles.Single().Id);
        Sql("UPDATE family SET min_client_schema = 99");
        Assert.Equal(FamilyStoreError.TooNew, (await Assert.ThrowsAsync<FamilyStoreException>(() => _store.EnsureDefaultProfileAsync(A, Ct))).Error);
    }

    [Fact]
    public async Task Long_lock_by_another_process_is_transient()
    {
        await _store.EnsureDefaultProfileAsync(A, Ct);
        using var other = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        other.Open();
        using var tx = other.BeginTransaction(deferred: false);
        var impatient = new SqliteFamilyStore(DbPath, _time, busyTimeoutSeconds: 1);
        Assert.Equal(FamilyStoreError.Transient, (await Assert.ThrowsAsync<FamilyStoreException>(() => impatient.GetSnapshotAsync(A, Ct))).Error);
    }

    [Fact]
    public async Task Protocol_exposes_the_same_behavior_and_errors()
    {
        var server = new FamilyProtocolServer(_store);
        var client = new FamilyProtocolClient(async (method, json, _) => await server.HandleAsync(method, json));
        var player = (await client.EnsureDefaultProfileAsync(A, Ct)).Profiles.Single();
        await _store.SetFamilyPinAsync("09", Ct);
        Assert.Equal(player.Id, (await client.GetSnapshotAsync(A, Ct)).DefaultProfileId);
        Assert.Equal(ProfileStatus.Active, await client.GetProfileStatusAsync(player.Id, Ct));
        Assert.Null(await client.GetPhotoAsync(player.Id, Ct));
        Assert.False(await client.VerifyProfilePinAsync(player.Id, "1", Ct));
        Assert.Equal(GrantOutcome.Granted, (await client.GrantWithFamilyPinAsync(player.Id, A, "09", TimeGrant.UnlimitedToday, Ct)).Outcome);
        Assert.NotNull(await client.RecordUsageAsync(new UsageCheckpoint(Guid.NewGuid(), 1, player.Id, A, [new UsageSlice(Today, M(1))]), Ct));
        Assert.Null(await client.RecordUsageAsync(new UsageCheckpoint(Guid.NewGuid(), 1, Guid.NewGuid(), A, []), Ct));
        Assert.Equal(FamilyStoreError.InvalidRequest, (await Assert.ThrowsAsync<FamilyStoreException>(() => client.GetSnapshotAsync("Not Valid", Ct))).Error);
        Assert.Contains("\"error\"", await server.HandleAsync("delete-everything", "{\"version\":1}"));
        Assert.Contains("\"error\"", await server.HandleAsync(FamilyProtocol.Snapshot, "{\"version\":2,\"gameId\":\"game-a\"}"));
        Assert.Contains("\"error\"", await server.HandleAsync(FamilyProtocol.Snapshot, null));

        var silent = new FamilyProtocolClient((_, _, _) => Task.FromResult<string?>(null));
        Assert.Equal(FamilyStoreError.Transient, (await Assert.ThrowsAsync<FamilyStoreException>(() => silent.EnsureDefaultProfileAsync(A, Ct))).Error);
    }

    [Fact]
    public async Task Game_facing_messages_never_contain_pins()
    {
        await _store.SetFamilyPinAsync("918273", Ct);
        await _store.CreateProfileAsync(Edit() with { Pin = "564738" }, Ct);
        var json = await new FamilyProtocolServer(_store).HandleAsync(FamilyProtocol.Snapshot, "{\"version\":1,\"gameId\":\"game-a\"}");
        Assert.DoesNotContain("918273", json);
        Assert.DoesNotContain("564738", json);
    }

    private void Sql(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={DbPath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
