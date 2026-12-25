using Good.Family.Client;
using Good.Family.Core;
using Good.Family.Storage;
using Microsoft.Extensions.Time.Testing;

namespace Good.Family.Client.Tests;

/// <summary>Real SQLite store, fake clock, fake game. One instance is one device; Launch starts an app process.</summary>
internal sealed class Device : IAsyncDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("goodfamilyclient").FullName;
    private readonly List<FamilyClient> _clients = [];

    public Device() => Admin = new SqliteFamilyStore(Path.Combine(_dir, "family.db"), Time);

    public FakeTimeProvider Time { get; } = new(DateTimeOffset.Parse("2026-12-21T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture));

    public SqliteFamilyStore Admin { get; private set; }

    /// <summary>Simulates Android without the Good Family app.</summary>
    public bool FamilyInstalled { get; set; } = true;

    public FamilyStoreError? Failure { get; set; }

    public void ReinstallFamilyWithoutBackup() => Admin = new SqliteFamilyStore(Path.Combine(_dir, Guid.NewGuid().ToString("N"), "family.db"), Time);

    public async Task<FamilyClient> LaunchAsync(FakeGame game, bool automatic = false)
    {
        var client = new FamilyClient(
            new FamilyClientOptions(game.Id, Path.Combine(_dir, game.Id + ".json")) { AutomaticCheckpoints = automatic },
            new Locator(this),
            game,
            new DirectDispatcher(),
            Time);
        _clients.Add(client);
        await client.InitializeAsync(TestContext.Current.CancellationToken);
        return client;
    }

    public async Task<Guid> AddAsync(string name, string? pin = null, int? weekdayMinutes = null, string? blockedGame = null, AutoLockDelay autoLock = AutoLockDelay.FiveMinutes) =>
        await Admin.CreateProfileAsync(ProfileEdit.CreateNew(name) with
        {
            Pin = pin,
            AutoLock = autoLock,
            Combined = new WeeklyAllowance(weekdayMinutes is { } m ? TimeSpan.FromMinutes(m) : null, null),
            Games = blockedGame is null ? new Dictionary<string, GamePolicy>() : new Dictionary<string, GamePolicy> { [blockedGame] = new(true, WeeklyAllowance.Unlimited) },
        });

    public async Task EditAsync(Guid id, Func<ProfileEdit, ProfileEdit> change)
    {
        var p = (await Admin.GetOverviewAsync()).Profiles.Single(x => x.Id == id);
        await Admin.UpdateProfileAsync(id, change(new ProfileEdit(p.Name, p.Avatar.Kind, p.Avatar.AssetId, p.Pin, p.AutoLock, p.Combined, p.Games) { PreventInGameDeletes = p.PreventInGameDeletes }), p.Revision);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
        {
            await client.DisposeAsync();
        }

        Directory.Delete(_dir, true);
    }

    private sealed class Locator(Device device) : IFamilyStoreLocator
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public Task<IFamilyClientStore?> LocateAsync(CancellationToken cancellationToken) => Task.FromResult<IFamilyClientStore?>(
            !device.FamilyInstalled ? null
            : new FamilyProtocolClient(async (method, json, _) =>
                device.Failure is { } f ? throw new FamilyStoreException(f, "simulated")
                : !device.FamilyInstalled ? throw new FamilyStoreException(FamilyStoreError.Transient, "gone")
                : await new FamilyProtocolServer(device.Admin).HandleAsync(method, json)));
    }
}

/// <summary>A game with one number as its save, keyed by profile ID.</summary>
internal sealed class FakeGame(string id) : IGameProfileHost
{
    public string Id => id;

    public Dictionary<Guid, int> Saves { get; } = [];

    public int? PreProfileSave { get; set; }

    public List<string> Log { get; } = [];

    public bool FailSaves { get; set; }

    public bool FailLoads { get; set; }

    public Guid? Open { get; private set; }

    /// <summary>Unsaved progress held in memory.</summary>
    public int Score { get; set; }

    public Task<GameProfileInfo> GetInfoAsync(Guid profileId, CancellationToken cancellationToken) =>
        Task.FromResult(new GameProfileInfo(Saves.TryGetValue(profileId, out var s) ? $"Level {s}" : null));

    public Task LoadAsync(ProfileSummary profile, CancellationToken cancellationToken)
    {
        if (FailLoads)
        {
            throw new IOException("load");
        }

        Assert.Null(Open);
        Open = profile.Id;
        Score = Saves.GetValueOrDefault(profile.Id);
        Log.Add("load " + profile.Name);
        return Task.CompletedTask;
    }

    public Task SaveAsync(Guid profileId, CancellationToken cancellationToken)
    {
        Log.Add("save");
        return StoreAsync(profileId);
    }

    public async Task SaveAndCloseAsync(Guid profileId, SessionEndReason reason, CancellationToken cancellationToken)
    {
        await StoreAsync(profileId);
        Log.Add("close " + reason);
        Open = null;
    }

    public Task<bool> HasPreProfileDataAsync(CancellationToken cancellationToken) => Task.FromResult(PreProfileSave is not null);

    public Task<MigrationResult> MigrateAsync(MigrationRequest request, CancellationToken cancellationToken)
    {
        var source = request.FromProfileId is { } from ? (Saves.TryGetValue(from, out var s) ? s : (int?)null) : PreProfileSave;
        if (source is { } value)
        {
            if (Saves.ContainsKey(request.ToProfileId) && request.Resolution == MigrationResolution.None)
            {
                return Task.FromResult(MigrationResult.Conflict);
            }

            if (request.Resolution != MigrationResolution.KeepTarget)
            {
                Saves[request.ToProfileId] = value;
            }

            PreProfileSave = request.FromProfileId is null ? null : PreProfileSave;
        }

        Log.Add("migrate");
        return Task.FromResult(MigrationResult.Completed);
    }

    private Task StoreAsync(Guid profileId)
    {
        if (FailSaves)
        {
            throw new IOException("save");
        }

        Assert.Equal(Open, profileId);
        Saves[profileId] = Score;
        return Task.CompletedTask;
    }
}
