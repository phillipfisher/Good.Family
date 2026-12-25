using Good.Family.Client;
using Good.Family.Core;

namespace Good.Family.Client.Tests;

/// <summary>Prevent In-Game Deletes, through the Android protocol and the real store.</summary>
public sealed class DeleteProtectionTests : IAsyncDisposable
{
    private readonly Device _device = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _device.DisposeAsync();

    private async Task<(FamilyClient Client, Guid Kid)> PlayAsync(bool protect, string? familyPin)
    {
        var kid = await _device.AddAsync("Kid");
        await _device.EditAsync(kid, e => e with { PreventInGameDeletes = protect });
        await _device.Admin.SetFamilyPinAsync(familyPin, Ct);
        var client = await _device.LaunchAsync(new FakeGame("game-a"));
        Assert.Equal((FamilyClientState.Playing, protect), (client.State, client.CurrentProfile!.PreventInGameDeletes));
        return (client, kid);
    }

    [Fact]
    public async Task Deletes_are_free_unless_a_parent_protects_the_player()
    {
        var (client, kid) = await PlayAsync(protect: false, familyPin: "0042");
        Assert.Equal(DeleteOutcome.Allowed, (await client.RequestDeleteAsync(Ct)).Outcome);

        // Switched on in Good Family while the game is running: it applies to the very next press.
        await _device.EditAsync(kid, e => e with { PreventInGameDeletes = true });
        Assert.Equal(DeleteOutcome.NeedsFamilyPin, (await client.RequestDeleteAsync(Ct)).Outcome);
    }

    [Fact]
    public async Task The_family_pin_allows_exactly_one_delete()
    {
        var (client, kid) = await PlayAsync(protect: true, familyPin: "0042");
        Assert.Equal(DeleteOutcome.WrongPin, (await client.RequestDeleteWithPinAsync("42", Ct)).Outcome);
        Assert.Equal(DeleteOutcome.RetryLater, (await client.RequestDeleteWithPinAsync("0042", Ct)).Outcome);
        Assert.True(client.PinRetryDelay(null) > TimeSpan.Zero);
        _device.Time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(DeleteOutcome.Allowed, (await client.RequestDeleteWithPinAsync("0042", Ct)).Outcome);

        Assert.Equal(DeleteOutcome.NeedsFamilyPin, (await client.RequestDeleteAsync(Ct)).Outcome);
        Assert.True((await _device.Admin.GetOverviewAsync(Ct)).Profiles.Single(p => p.Id == kid).PreventInGameDeletes);
    }

    [Fact]
    public async Task Without_a_family_pin_nothing_opens_the_protection()
    {
        var (client, _) = await PlayAsync(protect: true, familyPin: null);
        Assert.Equal(DeleteOutcome.NoFamilyPin, (await client.RequestDeleteAsync(Ct)).Outcome);
        Assert.Equal(DeleteOutcome.NoFamilyPin, (await client.RequestDeleteWithPinAsync("", Ct)).Outcome);
    }

    [Theory]
    [InlineData(true, DeleteOutcome.StoreUnavailable)]
    [InlineData(false, DeleteOutcome.Allowed)]
    public async Task A_failing_store_keeps_the_last_known_setting(bool protect, DeleteOutcome expected)
    {
        var (client, _) = await PlayAsync(protect, familyPin: "1");
        _device.Failure = FamilyStoreError.Transient;
        Assert.Equal(expected, (await client.RequestDeleteAsync(Ct)).Outcome);
        Assert.Equal(expected, (await client.RequestDeleteWithPinAsync("1", Ct)).Outcome);
    }

    [Fact]
    public async Task Nobody_playing_means_nothing_to_delete()
    {
        var (client, kid) = await PlayAsync(protect: true, familyPin: "1");
        await client.SwitchPlayerAsync(Ct);
        Assert.Equal(DeleteOutcome.Unavailable, (await client.RequestDeleteWithPinAsync("1", Ct)).Outcome);
        await client.SelectAsync(kid, Ct);
        await _device.Admin.DeleteProfileAsync(kid, Ct);
        Assert.Equal(DeleteOutcome.Unavailable, (await client.RequestDeleteWithPinAsync("1", Ct)).Outcome);
    }

    [Fact]
    public async Task A_game_without_good_family_is_never_restricted()
    {
        _device.FamilyInstalled = false;
        var client = await _device.LaunchAsync(new FakeGame("game-a"));
        Assert.Equal((StoreMode.Standalone, DeleteOutcome.Allowed), (client.Mode, (await client.RequestDeleteAsync(Ct)).Outcome));
    }
}
