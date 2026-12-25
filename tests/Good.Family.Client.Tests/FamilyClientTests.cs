using Good.Family.Client;
using Good.Family.Core;

namespace Good.Family.Client.Tests;

public sealed class FamilyClientTests : IAsyncDisposable
{
    private readonly Device _device = new();
    private readonly FakeGame _a = new("game-a");
    private readonly FakeGame _b = new("game-b");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _device.DisposeAsync();

    private static TimeSpan M(double m) => TimeSpan.FromMinutes(m);

    private async Task PlayAsync(FamilyClient client, TimeSpan time)
    {
        _device.Time.Advance(time);
        await client.CheckpointAsync(Ct);
    }

    // ---- Startup and identity ----

    [Fact]
    public async Task First_launch_opens_one_shared_player_in_both_games_with_separate_saves()
    {
        var a = await _device.LaunchAsync(_a);
        var b = await _device.LaunchAsync(_b);
        Assert.Equal((FamilyClientState.Playing, FamilyClientState.Playing), (a.State, b.State));
        Assert.Equal(a.CurrentProfile!.Id, b.CurrentProfile!.Id);
        _a.Score = 7;
        await a.SwitchPlayerAsync(Ct);
        Assert.Equal(7, _a.Saves[a.GameId == "game-a" ? b.CurrentProfile.Id : default]);
        Assert.Empty(_b.Saves);
    }

    [Fact]
    public async Task Each_game_remembers_its_own_last_player()
    {
        var mom = await _device.AddAsync("Mom");
        var kid = await _device.AddAsync("Kid");
        var a = await _device.LaunchAsync(_a);
        Assert.Equal(FamilyClientState.SelectingProfile, a.State); // several players, none remembered
        await a.SelectAsync(mom, Ct);
        var b = await _device.LaunchAsync(_b);
        await b.SelectAsync(kid, Ct);
        await a.SwitchPlayerAsync(Ct);
        await b.SwitchPlayerAsync(Ct);
        Assert.Equal(mom, (await _device.LaunchAsync(_a)).CurrentProfile!.Id);
        Assert.Equal(kid, (await _device.LaunchAsync(_b)).CurrentProfile!.Id);
        await _device.Admin.SetStartupBehaviorAsync(StartupBehavior.AlwaysShowPicker, Ct);
        Assert.Equal(FamilyClientState.SelectingProfile, (await _device.LaunchAsync(new FakeGame("game-a"))).State);
    }

    [Fact]
    public async Task Protected_player_needs_the_pin_on_every_launch_and_only_in_that_game()
    {
        var id = await _device.AddAsync("Mom", pin: "0012");
        var a = await _device.LaunchAsync(_a);
        Assert.Equal((FamilyClientState.Locked, id), (a.State, a.CurrentProfile!.Id));
        Assert.Equal(SelectOutcome.NeedsPin, (await a.SelectAsync(id, Ct)).Outcome);
        Assert.Equal(SelectOutcome.Started, (await a.SelectWithPinAsync(id, "0012", Ct)).Outcome);
        Assert.Equal(FamilyClientState.Locked, (await _device.LaunchAsync(_b)).State);
        await a.SwitchPlayerAsync(Ct);
        Assert.Equal(FamilyClientState.Locked, (await _device.LaunchAsync(_a)).State);
    }

    [Fact]
    public async Task All_profiles_unavailable_shows_them_and_creates_nobody()
    {
        await _device.AddAsync("Blocked", blockedGame: "game-a", pin: "1");
        await _device.AddAsync("Out of time", weekdayMinutes: 0);
        var a = await _device.LaunchAsync(_a);
        Assert.Equal(FamilyClientState.SelectingProfile, a.State);
        var picker = (await a.GetPickerAsync(Ct))!;
        Assert.Equal([ProfileAccess.Blocked, ProfileAccess.TimeExhausted], picker.Cards.Select(c => c.Profile.Access));
        Assert.True(picker.NothingPlayable);
        Assert.Equal(SelectOutcome.Blocked, (await a.SelectWithPinAsync(picker.Cards[0].Profile.Id, "1", Ct)).Outcome);
        Assert.Equal(SelectOutcome.TimeExhausted, (await a.SelectAsync(picker.Cards[1].Profile.Id, Ct)).Outcome);
        Assert.Null(_a.Open);
    }

    // ---- PINs ----

    [Fact]
    public async Task Wrong_pin_waits_five_seconds_every_time_without_escalation()
    {
        var id = await _device.AddAsync("Mom", pin: "12");
        var other = await _device.AddAsync("Dad", pin: "34");
        var a = await _device.LaunchAsync(_a);
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(new SelectResult(SelectOutcome.WrongPin, TimeSpan.FromSeconds(5)), await a.SelectWithPinAsync(id, "99", Ct));
            await a.GetPickerAsync(Ct); // leaving the PIN screen does not help
            Assert.Equal(SelectOutcome.RetryLater, (await a.SelectWithPinAsync(id, "12", Ct)).Outcome);
            _device.Time.Advance(TimeSpan.FromSeconds(5));
        }

        await a.SelectWithPinAsync(id, "99", Ct);
        Assert.Equal(SelectOutcome.Started, (await a.SelectWithPinAsync(other, "34", Ct)).Outcome);
    }

    [Fact]
    public async Task Family_pin_only_extends_time()
    {
        await _device.Admin.SetFamilyPinAsync("0000", Ct);
        var id = await _device.AddAsync("Kid", pin: "5", weekdayMinutes: 0);
        var blocked = await _device.AddAsync("Baby", blockedGame: "game-a");
        var a = await _device.LaunchAsync(_a);
        Assert.Equal(ExtendOutcome.WrongPin, (await a.ExtendTimeAsync(id, "5", new TimeGrant(15), Ct)).Outcome);
        Assert.Equal(ExtendOutcome.RetryLater, (await a.ExtendTimeAsync(id, "0000", new TimeGrant(15), Ct)).Outcome);
        _device.Time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(new ExtendResult(ExtendOutcome.Granted, Remaining: M(15)), await a.ExtendTimeAsync(id, "0000", new TimeGrant(15), Ct));
        Assert.Equal(SelectOutcome.WrongPin, (await a.SelectWithPinAsync(id, "0000", Ct)).Outcome);
        Assert.Equal(ExtendOutcome.Blocked, (await a.ExtendTimeAsync(blocked, "0000", TimeGrant.UnlimitedToday, Ct)).Outcome);
    }

    // ---- Locking ----

    [Theory]
    [InlineData(AutoLockDelay.Immediately, 0, true)]
    [InlineData(AutoLockDelay.OneMinute, 59, false)]
    [InlineData(AutoLockDelay.OneMinute, 60, true)]
    [InlineData(AutoLockDelay.FiveMinutes, 299, false)]
    [InlineData(AutoLockDelay.FiveMinutes, 300, true)]
    [InlineData(AutoLockDelay.FifteenMinutes, 899, false)]
    [InlineData(AutoLockDelay.FifteenMinutes, 900, true)]
    [InlineData(AutoLockDelay.Never, 80000, false)]
    public async Task Background_time_locks_after_the_chosen_delay(AutoLockDelay delay, int seconds, bool locks)
    {
        var id = await _device.AddAsync("Mom", pin: "1", autoLock: delay);
        var a = await _device.LaunchAsync(_a);
        await a.SelectWithPinAsync(id, "1", Ct);
        _a.Score = 42;
        await a.OnBackgroundAsync(Ct);
        Assert.Equal(42, _a.Saves[id]); // saved before anything can kill the app
        _device.Time.Advance(TimeSpan.FromSeconds(seconds));
        await a.OnForegroundAsync(Ct);
        Assert.Equal(locks ? FamilyClientState.Locked : FamilyClientState.Playing, a.State);
        if (locks)
        {
            Assert.Null(_a.Open);
            await a.SelectWithPinAsync(id, "1", Ct);
            Assert.Equal(42, _a.Score);
        }
    }

    [Fact]
    public async Task Unprotected_player_never_locks()
    {
        await _device.AddAsync("Kid", autoLock: AutoLockDelay.Immediately);
        var a = await _device.LaunchAsync(_a);
        await a.OnBackgroundAsync(Ct);
        _device.Time.Advance(M(200));
        await a.OnForegroundAsync(Ct);
        Assert.Equal(FamilyClientState.Playing, a.State);
    }

    // ---- Changes made in Good Family while playing ----

    [Fact]
    public async Task Archive_delete_and_block_save_and_end_a_running_session()
    {
        foreach (var (change, reason) in new (Func<Guid, Task>, SessionEndReason)[]
        {
            (id => _device.Admin.SetArchivedAsync(id, true, Ct), SessionEndReason.ProfileRemoved),
            (id => _device.Admin.DeleteProfileAsync(id, Ct), SessionEndReason.ProfileRemoved),
            (id => _device.EditAsync(id, e => e with { Games = new Dictionary<string, GamePolicy> { ["game-a"] = new(true, WeeklyAllowance.Unlimited) } }), SessionEndReason.Blocked),
        })
        {
            var game = new FakeGame("game-a");
            var id = await _device.AddAsync("Kid");
            var a = await _device.LaunchAsync(game);
            await a.SelectAsync(id, Ct);
            game.Score = 3;
            await change(id);
            await a.CheckpointAsync(Ct);
            Assert.Equal((FamilyClientState.SelectingProfile, reason), (a.State, a.LastEndReason));
            Assert.Equal(3, game.Saves[id]);
            Assert.NotEqual(SelectOutcome.Started, (await a.SelectAsync(id, Ct)).Outcome);
        }
    }

    [Fact]
    public async Task Rename_reaches_a_running_game()
    {
        var id = await _device.AddAsync("Kid");
        var a = await _device.LaunchAsync(_a);
        await _device.EditAsync(id, e => e with { Name = "Renamed" });
        await a.CheckpointAsync(Ct);
        Assert.Equal(("Renamed", FamilyClientState.Playing), (a.CurrentProfile!.Name, a.State));
    }

    [Fact]
    public async Task Restored_identity_reconnects_its_save()
    {
        var id = await _device.AddAsync("Kid");
        var a = await _device.LaunchAsync(_a);
        _a.Score = 11;
        var backup = await _device.Admin.ExportAsync(Ct);
        await _device.Admin.DeleteProfileAsync(id, Ct);
        await a.CheckpointAsync(Ct);
        Assert.NotEqual(id, Assert.Single((await a.GetPickerAsync(Ct))!.Cards).Profile.Id); // new Player, no old progress
        await _device.Admin.RestoreAsync(backup, RestoreMode.Merge, RestoreConflict.KeepExisting, Ct);
        Assert.Equal(SelectOutcome.Started, (await a.SelectAsync(id, Ct)).Outcome);
        Assert.Equal(11, _a.Score);
    }

    // ---- Saving failures ----

    [Fact]
    public async Task Failed_save_blocks_play_until_a_retry_succeeds()
    {
        var id = await _device.AddAsync("Kid", weekdayMinutes: 10);
        var other = await _device.AddAsync("Mom");
        var a = await _device.LaunchAsync(_a);
        await a.SelectAsync(id, Ct);
        _a.Score = 9;
        _a.FailSaves = true;
        await PlayAsync(a, M(10));
        Assert.Equal((FamilyClientState.SaveFailed, SessionEndReason.TimeExpired), (a.State, a.LastEndReason));
        Assert.Equal(SelectOutcome.SaveFailed, (await a.SelectAsync(other, Ct)).Outcome);
        await a.RetryAsync(Ct);
        Assert.Equal(FamilyClientState.SaveFailed, a.State);
        _a.FailSaves = false;
        await a.RetryAsync(Ct);
        Assert.Equal((FamilyClientState.SelectingProfile, 9), (a.State, _a.Saves[id]));
        Assert.Equal(SelectOutcome.Started, (await a.SelectAsync(other, Ct)).Outcome);
    }

    [Fact]
    public async Task Failed_load_returns_to_the_picker()
    {
        var id = await _device.AddAsync("Kid");
        _a.FailLoads = true;
        var a = await _device.LaunchAsync(_a);
        Assert.Equal(FamilyClientState.SelectingProfile, a.State);
        Assert.Equal(SelectOutcome.LoadFailed, (await a.SelectAsync(id, Ct)).Outcome);
        _device.Time.Advance(M(5));
        _a.FailLoads = false;
        Assert.Equal(SelectOutcome.Started, (await a.SelectAsync(id, Ct)).Outcome);
    }

    // ---- Time ----

    [Fact]
    public async Task Only_foreground_session_time_counts()
    {
        var id = await _device.AddAsync("Kid", weekdayMinutes: 60);
        var a = await _device.LaunchAsync(_a);
        await PlayAsync(a, M(10));
        await a.OnBackgroundAsync(Ct);
        _device.Time.Advance(M(20)); // background
        await a.OnForegroundAsync(Ct);
        await using (await a.SuspendCountingAsync(Ct))
        {
            _device.Time.Advance(M(20)); // extension dialog
        }

        await a.SwitchPlayerAsync(Ct);
        _device.Time.Advance(M(20)); // picker
        await a.SelectAsync(id, Ct);
        await PlayAsync(a, M(1));
        Assert.Equal(M(49), a.CurrentProfile!.Remaining);
    }

    [Fact]
    public async Task Two_running_games_share_the_combined_allowance()
    {
        await _device.AddAsync("Kid", weekdayMinutes: 60);
        var a = await _device.LaunchAsync(_a);
        var b = await _device.LaunchAsync(_b);
        _device.Time.Advance(M(20));
        await a.CheckpointAsync(Ct);
        await b.CheckpointAsync(Ct);
        await a.CheckpointAsync(Ct);
        Assert.Equal(M(20), a.CurrentProfile!.Remaining);
    }

    [Fact]
    public async Task Warning_fires_once_rearms_after_extension_and_expiry_saves()
    {
        await _device.Admin.SetFamilyPinAsync("1", Ct);
        var id = await _device.AddAsync("Kid", weekdayMinutes: 10);
        var a = await _device.LaunchAsync(_a);
        var warnings = new List<TimeSpan>();
        a.TimeWarning += (_, e) => warnings.Add(e.Remaining);
        await PlayAsync(a, M(4.9));
        Assert.Empty(warnings);
        await PlayAsync(a, M(0.1));
        await PlayAsync(a, M(1));
        Assert.Equal([M(5)], warnings);
        await a.ExtendTimeAsync(id, "1", new TimeGrant(15), Ct); // 4 + 15 = 19
        await PlayAsync(a, M(14));
        Assert.Equal([M(5), M(5)], warnings);
        _a.Score = 5;
        await PlayAsync(a, M(5));
        Assert.Equal((FamilyClientState.SelectingProfile, SessionEndReason.TimeExpired, 5), (a.State, a.LastEndReason, _a.Saves[id]));
        Assert.Equal(SelectOutcome.TimeExhausted, (await a.SelectAsync(id, Ct)).Outcome);
    }

    [Fact]
    public async Task Starting_with_little_time_warns_immediately()
    {
        var id = await _device.AddAsync("Kid", weekdayMinutes: 3);
        await _device.AddAsync("Mom");
        var a = await _device.LaunchAsync(_a);
        TimeSpan? warned = null;
        a.TimeWarning += (_, e) => warned = e.Remaining;
        await a.SelectAsync(id, Ct);
        Assert.Equal(M(3), warned);
    }

    [Fact]
    public async Task Playing_across_four_in_the_morning_starts_a_new_allowance()
    {
        _device.Time.SetUtcNow(DateTimeOffset.Parse("2026-12-22T03:50:00Z", System.Globalization.CultureInfo.InvariantCulture));
        await _device.AddAsync("Kid", weekdayMinutes: 30);
        var a = await _device.LaunchAsync(_a);
        await PlayAsync(a, M(15));
        Assert.Equal(M(25), a.CurrentProfile!.Remaining);
    }

    [Fact]
    public async Task Automatic_checkpoints_end_play_close_to_the_limit()
    {
        await _device.AddAsync("Kid", weekdayMinutes: 1);
        var a = await _device.LaunchAsync(_a, automatic: true);
        var ended = new TaskCompletionSource();
        a.StateChanged += (_, _) =>
        {
            if (a.State == FamilyClientState.SelectingProfile)
            {
                ended.TrySetResult();
            }
        };
        var played = TimeSpan.Zero;
        while (!ended.Task.IsCompleted && played < M(3))
        {
            _device.Time.Advance(TimeSpan.FromSeconds(1));
            played += TimeSpan.FromSeconds(1);
            await Task.Delay(15, Ct);
        }

        Assert.InRange(played, M(1), M(1) + TimeSpan.FromSeconds(6));
        Assert.Equal(SessionEndReason.TimeExpired, a.LastEndReason);
    }

    // ---- Store failures are not an empty family ----

    [Theory]
    [InlineData(FamilyStoreError.Transient)]
    [InlineData(FamilyStoreError.AccessDenied)]
    [InlineData(FamilyStoreError.Damaged)]
    public async Task Failing_store_at_startup_is_an_error_not_a_bypass(FamilyStoreError error)
    {
        await _device.AddAsync("Kid", blockedGame: "game-a");
        _device.Failure = error;
        var a = await _device.LaunchAsync(_a);
        Assert.Equal((FamilyClientState.StoreUnavailable, error, StoreMode.Shared), (a.State, a.StoreFailure!.Error, a.Mode));
        Assert.Equal(SelectOutcome.StoreUnavailable, (await a.SelectAsync(Guid.NewGuid(), Ct)).Outcome);
        _device.Failure = null;
        await a.RetryAsync(Ct);
        Assert.Equal(FamilyClientState.SelectingProfile, a.State);
    }

    [Fact]
    public async Task Short_store_outage_keeps_play_and_loses_no_usage()
    {
        await _device.AddAsync("Kid", weekdayMinutes: 60);
        var a = await _device.LaunchAsync(_a);
        _device.Failure = FamilyStoreError.Transient;
        await PlayAsync(a, TimeSpan.FromSeconds(5));
        await PlayAsync(a, TimeSpan.FromSeconds(5));
        Assert.Equal(FamilyClientState.Playing, a.State);
        _device.Failure = null;
        await PlayAsync(a, TimeSpan.FromSeconds(10));
        await PlayAsync(a, TimeSpan.Zero);
        Assert.Equal(M(60) - TimeSpan.FromSeconds(20), a.CurrentProfile!.Remaining);
    }

    [Fact]
    public async Task Long_store_outage_saves_and_stops()
    {
        var id = await _device.AddAsync("Kid");
        var a = await _device.LaunchAsync(_a);
        _a.Score = 8;
        _device.Failure = FamilyStoreError.Transient;
        await PlayAsync(a, TimeSpan.FromSeconds(1));
        await PlayAsync(a, TimeSpan.FromSeconds(16));
        Assert.Equal((FamilyClientState.StoreUnavailable, 8), (a.State, _a.Saves[id]));
    }

    // ---- Existing saves and Android standalone mode ----

    [Fact]
    public async Task Saves_from_before_profiles_go_to_the_default_player()
    {
        _a.PreProfileSave = 77;
        var a = await _device.LaunchAsync(_a);
        Assert.Equal((FamilyClientState.Playing, 77), (a.State, _a.Score));
    }

    [Fact]
    public async Task Standalone_then_install_then_uninstall_keeps_one_save()
    {
        _device.FamilyInstalled = false;
        var a = await _device.LaunchAsync(_a);
        Assert.Equal((StoreMode.Standalone, FamilyClientState.Playing), (a.Mode, a.State));
        _a.Score = 21;
        await a.SwitchPlayerAsync(Ct);
        Assert.Equal(_a.Saves.Keys.Single(), (await _device.LaunchAsync(_a)).CurrentProfile!.Id); // stable local identity
        await a.DisposeAsync();
        Assert.Equal(21, _a.Score);
        await _a.SaveAndCloseAsync(_a.Open!.Value, SessionEndReason.SwitchPlayer, Ct);

        _device.FamilyInstalled = true;
        a = await _device.LaunchAsync(_a);
        var shared = a.CurrentProfile!.Id;
        Assert.Equal((StoreMode.Shared, 21), (a.Mode, _a.Score));
        _a.Score = 22;
        await a.SwitchPlayerAsync(Ct);

        _device.FamilyInstalled = false;
        a = await _device.LaunchAsync(_a);
        Assert.Equal((StoreMode.Standalone, shared, 22), (a.Mode, a.CurrentProfile!.Id, _a.Score));
        _a.Score = 23;
        await a.SwitchPlayerAsync(Ct);

        _device.FamilyInstalled = true; // same data restored: nothing to migrate
        _a.Log.Clear();
        a = await _device.LaunchAsync(_a);
        Assert.Equal((shared, 23), (a.CurrentProfile!.Id, _a.Score));
        Assert.DoesNotContain("migrate", _a.Log);
        await a.SwitchPlayerAsync(Ct);

        _device.ReinstallFamilyWithoutBackup();
        a = await _device.LaunchAsync(_a);
        Assert.NotEqual(shared, a.CurrentProfile!.Id);
        Assert.Equal(23, _a.Score);
    }

    /// <summary>A new iPhone restores the game's own files, but never the shared family.</summary>
    [Fact]
    public async Task New_phone_without_the_family_store_keeps_a_solo_players_save()
    {
        var old = await _device.LaunchAsync(_a);
        var before = old.CurrentProfile!.Id;
        _a.Score = 42;
        await old.SwitchPlayerAsync(Ct);
        _device.ReinstallFamilyWithoutBackup();
        var a = await _device.LaunchAsync(_a);
        Assert.Equal(FamilyClientState.Playing, a.State);
        Assert.NotEqual(before, a.CurrentProfile!.Id);
        Assert.Equal(42, _a.Score);
    }

    [Fact]
    public async Task Game_first_played_with_family_keeps_its_save_after_uninstall()
    {
        var a = await _device.LaunchAsync(_a);
        var player = a.CurrentProfile!.Id;
        _a.Score = 7;
        await a.SwitchPlayerAsync(Ct);

        _device.FamilyInstalled = false;
        a = await _device.LaunchAsync(_a);
        Assert.Equal((StoreMode.Standalone, player, 7), (a.Mode, a.CurrentProfile!.Id, _a.Score));
    }

    [Fact]
    public async Task Uninstalling_family_during_play_saves_first()
    {
        await _device.AddAsync("Kid");
        var a = await _device.LaunchAsync(_a);
        var id = a.CurrentProfile!.Id;
        _a.Score = 4;
        _device.FamilyInstalled = false;
        await PlayAsync(a, TimeSpan.FromSeconds(1));
        await PlayAsync(a, TimeSpan.FromSeconds(16));
        Assert.Equal((4, StoreMode.Standalone, FamilyClientState.SelectingProfile), (_a.Saves[id], a.Mode, a.State));
        Assert.Single((await a.GetPickerAsync(Ct))!.Cards);
    }

    [Theory]
    [InlineData(MigrationResolution.KeepTarget, 100)]
    [InlineData(MigrationResolution.UseSource, 50)]
    public async Task Migration_conflict_stops_and_waits_for_a_choice(MigrationResolution choice, int expected)
    {
        _device.FamilyInstalled = false;
        var a = await _device.LaunchAsync(_a);
        _a.Score = 50;
        await a.SwitchPlayerAsync(Ct);
        _device.FamilyInstalled = true;
        var player = (await _device.Admin.EnsureDefaultProfileAsync("game-b", Ct)).DefaultProfileId!.Value;
        _a.Saves[player] = 100;

        a = await _device.LaunchAsync(_a);
        Assert.Equal(FamilyClientState.MigrationConflict, a.State);
        Assert.Equal(new HashSet<int> { 50, 100 }, _a.Saves.Values.ToHashSet());
        await a.ResolveMigrationAsync(choice, Ct);
        Assert.Equal((FamilyClientState.Playing, expected), (a.State, _a.Score));
    }

    [Fact]
    public async Task Deleted_local_player_does_not_leak_into_another_profile()
    {
        _device.FamilyInstalled = false;
        var a = await _device.LaunchAsync(_a);
        _a.Score = 50;
        await a.SwitchPlayerAsync(Ct);
        _device.FamilyInstalled = true;
        a = await _device.LaunchAsync(_a);
        await _device.Admin.DeleteProfileAsync(a.CurrentProfile!.Id, Ct);
        await a.CheckpointAsync(Ct);
        var sister = await _device.AddAsync("Sister");
        a = await _device.LaunchAsync(_a);
        await a.SelectAsync(sister, Ct);
        Assert.Equal((sister, 0), (a.CurrentProfile!.Id, _a.Score));
    }
}
