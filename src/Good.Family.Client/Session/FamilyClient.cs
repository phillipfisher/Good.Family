using Good.Family.Core;
using Good.Family.Storage;

namespace Good.Family.Client;

/// <summary>
/// Everything a game needs from Good Family: who is playing, whether they may play, and for how long.
/// One instance per app. Public methods may be called from any thread and are serialized; events can arrive on any thread.
/// </summary>
public sealed class FamilyClient : IAsyncDisposable
{
    private const string FamilyPinKey = "family";
    private readonly FamilyClientOptions _options;
    private readonly IFamilyStoreLocator _locator;
    private readonly IGameProfileHost _host;
    private readonly IFamilyDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly LocalStateFile _localFile;
    private readonly PinThrottle _throttle;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private LocalState _local = new();
    private IFamilyClientStore? _store;
    private UsageMeter? _meter;
    private MigrationRequest? _conflict;
    private (Guid Profile, SessionEndReason Reason)? _pendingSave;
    private (long Mono, DateTimeOffset Wall)? _backgroundedAt;
    private long? _storeFailingSince;
    private DateOnly? _warnedDay;
    private int _suspensions;
    private Task? _loop;
    private CancellationTokenSource? _loopStop;
    private bool _foreground = true;
    private int _disposed;

    public FamilyClient(FamilyClientOptions options, IFamilyStoreLocator locator, IGameProfileHost host, IFamilyDispatcher dispatcher, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(locator);
        GameIds.Require(options.GameId);
        _options = options;
        _locator = locator;
        _host = host;
        _dispatcher = dispatcher;
        _time = time ?? TimeProvider.System;
        _localFile = new LocalStateFile(options.LocalStatePath);
        _throttle = new PinThrottle(_time);
        _locator.Changed += OnStoreChanged;
    }

    /// <summary>State, active profile or remaining time changed.</summary>
    public event EventHandler? StateChanged;

    /// <summary>Five minutes or less remain. Raised once per allowance and day, and again after a real extension.</summary>
    public event EventHandler<TimeWarningEventArgs>? TimeWarning;

    public FamilyClientState State { get; private set; }

    public StoreMode Mode { get; private set; }

    /// <summary>The player of the running session, or the locked profile that needs its PIN.</summary>
    public ProfileSummary? CurrentProfile { get; private set; }

    /// <summary>Changes with every started session, so a shell can tell two sessions of the same player apart.</summary>
    public int SessionNumber { get; private set; }

    /// <summary>Why the last session ended without the player asking for it.</summary>
    public SessionEndReason? LastEndReason { get; private set; }

    /// <summary>Explanation for <see cref="FamilyClientState.StoreUnavailable"/>. Contains no personal data.</summary>
    public FamilyStoreException? StoreFailure { get; private set; }

    public bool HasFamilyPin { get; private set; }

    public string GameId => _options.GameId;

    // ---- Startup ----

    /// <summary>Opens the shared family and resumes the remembered player when that is allowed.</summary>
    public Task InitializeAsync(CancellationToken cancellationToken = default) => LockedAsync(
        async ct =>
        {
            if (State == FamilyClientState.NotInitialized)
            {
                await OpenAsync(resume: true, ct).ConfigureAwait(false);
            }

            return true;
        },
        cancellationToken);

    /// <summary>Retries whatever failed: a pending save first, then the shared store.</summary>
    public Task RetryAsync(CancellationToken cancellationToken = default) => LockedAsync(
        async ct =>
        {
            if (State == FamilyClientState.SaveFailed && _pendingSave is { } pending)
            {
                if (!await EndAsync(pending.Profile, pending.Reason, ct).ConfigureAwait(false))
                {
                    return false;
                }

                if (pending.Reason == SessionEndReason.StoreUnavailable)
                {
                    await OpenAsync(resume: false, ct).ConfigureAwait(false);
                }
            }
            else if (State == FamilyClientState.StoreUnavailable)
            {
                await OpenAsync(resume: true, ct).ConfigureAwait(false);
            }

            return true;
        },
        cancellationToken);

    /// <summary>Continues after both the local and the shared player turned out to have progress.</summary>
    public Task ResolveMigrationAsync(MigrationResolution resolution, CancellationToken cancellationToken = default) => LockedAsync(
        async ct =>
        {
            if (State != FamilyClientState.MigrationConflict || _conflict is not { } request || resolution == MigrationResolution.None)
            {
                return false;
            }

            if (await MigrateAsync(request with { Resolution = resolution }, ct).ConfigureAwait(false))
            {
                await OpenAsync(resume: true, ct).ConfigureAwait(false);
            }

            return true;
        },
        cancellationToken);

    // ---- Picker, selection and PINs ----

    /// <summary>Every active profile, including protected, blocked and exhausted ones. Null when the store is unavailable.</summary>
    public Task<PickerModel?> GetPickerAsync(CancellationToken cancellationToken = default) => LockedAsync(
        async ct =>
        {
            if (await SnapshotAsync(ct).ConfigureAwait(false) is not { } snapshot)
            {
                return null;
            }

            if (snapshot.Profiles.Count == 0)
            {
                snapshot = await _store!.EnsureDefaultProfileAsync(GameId, ct).ConfigureAwait(false);
            }

            var cards = new List<ProfileCard>();
            foreach (var profile in snapshot.Profiles)
            {
                var info = new GameProfileInfo();
                try
                {
                    await _dispatcher.InvokeAsync(async () => info = await _host.GetInfoAsync(profile.Id, ct).ConfigureAwait(false)).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Progress text is decoration. It must not keep anyone out of the picker.
                }

                cards.Add(new ProfileCard(profile, info));
            }

            return new PickerModel(cards, snapshot.HasFamilyPin, Mode);
        },
        cancellationToken);

    /// <summary>Starts an unprotected profile, or reports what is needed. Any running session is saved first.</summary>
    public Task<SelectResult> SelectAsync(Guid profileId, CancellationToken cancellationToken = default) =>
        LockedAsync(ct => SelectCoreAsync(profileId, null, ct), cancellationToken);

    /// <summary>Starts a protected profile with its own PIN. The Family PIN is never accepted here.</summary>
    public Task<SelectResult> SelectWithPinAsync(Guid profileId, string pin, CancellationToken cancellationToken = default) =>
        LockedAsync(ct => SelectCoreAsync(profileId, pin ?? string.Empty, ct), cancellationToken);

    /// <summary>Saves and returns to the picker. Offer this from the main menu, not during play.</summary>
    public Task<bool> SwitchPlayerAsync(CancellationToken cancellationToken = default) => LockedAsync(
        async ct =>
        {
            if (State == FamilyClientState.Playing)
            {
                return await EndAsync(CurrentProfile!.Id, SessionEndReason.SwitchPlayer, ct).ConfigureAwait(false);
            }

            if (State == FamilyClientState.Locked)
            {
                CurrentProfile = null;
                LastEndReason = null;
                SetState(FamilyClientState.SelectingProfile);
            }

            return State == FamilyClientState.SelectingProfile;
        },
        cancellationToken);

    /// <summary>Remaining delay before another PIN may be tried. Pass null for the Family PIN.</summary>
    public TimeSpan PinRetryDelay(Guid? profileId) => _throttle.Remaining(profileId is { } id ? id.ToString("N") : FamilyPinKey);

    /// <summary>Uses the Family PIN for one extension. This neither unlocks the profile nor changes permanent rules.</summary>
    public Task<ExtendResult> ExtendTimeAsync(Guid profileId, string familyPin, TimeGrant grant, CancellationToken cancellationToken = default) => LockedAsync(
        async ct =>
        {
            if (_throttle.Remaining(FamilyPinKey) is { Ticks: > 0 } wait)
            {
                return new ExtendResult(ExtendOutcome.RetryLater, wait);
            }

            if (_store is null)
            {
                return new ExtendResult(ExtendOutcome.StoreUnavailable);
            }

            try
            {
                var result = await _store.GrantWithFamilyPinAsync(profileId, GameId, familyPin ?? string.Empty, grant, ct).ConfigureAwait(false);
                switch (result.Outcome)
                {
                    case GrantOutcome.Granted:
                        _throttle.Succeed(FamilyPinKey);
                        if (State == FamilyClientState.Playing && CurrentProfile?.Id == profileId)
                        {
                            CurrentProfile = result.Profile;
                            CheckWarning();
                        }

                        Raise();
                        return new ExtendResult(ExtendOutcome.Granted, Remaining: result.Profile?.Remaining);
                    case GrantOutcome.WrongPin:
                        _throttle.Fail(FamilyPinKey);
                        return new ExtendResult(ExtendOutcome.WrongPin, PinThrottle.Delay);
                    case GrantOutcome.NoFamilyPin:
                        HasFamilyPin = false;
                        return new ExtendResult(ExtendOutcome.NoFamilyPin);
                    case GrantOutcome.GameBlocked:
                        return new ExtendResult(ExtendOutcome.Blocked);
                    default:
                        return new ExtendResult(ExtendOutcome.Unavailable);
                }
            }
            catch (FamilyStoreException)
            {
                return new ExtendResult(ExtendOutcome.StoreUnavailable);
            }
        },
        cancellationToken);

    /// <summary>
    /// Call before the game deletes, resets or replaces the current player's progress. Without a restriction this is
    /// <see cref="DeleteOutcome.Allowed"/> at once. MAUI games use <see cref="Views.FamilyDeleteGuard"/>, which also shows the PIN prompt.
    /// </summary>
    public Task<DeleteResult> RequestDeleteAsync(CancellationToken cancellationToken = default) =>
        LockedAsync(ct => RequestDeleteCoreAsync(null, ct), cancellationToken);

    /// <summary>Uses the Family PIN for one delete or reset. Nothing stays unlocked and no setting changes.</summary>
    public Task<DeleteResult> RequestDeleteWithPinAsync(string familyPin, CancellationToken cancellationToken = default) =>
        LockedAsync(ct => RequestDeleteCoreAsync(familyPin ?? string.Empty, ct), cancellationToken);

    /// <summary>Stops counting while a parent's PIN dialog covers the game. Dispose to continue.</summary>
    public async Task<IAsyncDisposable> SuspendCountingAsync(CancellationToken cancellationToken = default)
    {
        await LockedAsync(
            _ =>
            {
                _suspensions++;
                _meter?.Stop();
                return Task.FromResult(true);
            },
            cancellationToken).ConfigureAwait(false);
        return new Suspension(this);
    }

    public async Task<byte[]?> GetPhotoAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        try
        {
            return _store is { } store ? await store.GetPhotoAsync(profileId, cancellationToken).ConfigureAwait(false) : null;
        }
        catch (FamilyStoreException)
        {
            return null; // The view shows the default illustration instead.
        }
    }

    // ---- Lifecycle ----

    /// <summary>Call when the app leaves the foreground. Counting stops, usage is stored and the game saves.</summary>
    public Task OnBackgroundAsync(CancellationToken cancellationToken = default) => LockedAsync(
        async ct =>
        {
            if (!_foreground)
            {
                return true;
            }

            _foreground = false;
            _backgroundedAt = (_time.GetTimestamp(), _time.GetUtcNow());
            StopLoop();
            _meter?.Stop();
            if (State != FamilyClientState.Playing)
            {
                return true;
            }

            var profile = CurrentProfile!;
            if (profile is { HasPin: true, AutoLock: AutoLockDelay.Immediately })
            {
                await SendUsageAsync(ct).ConfigureAwait(false);
                await LockAsync(profile, ct).ConfigureAwait(false);
                return true;
            }

            try
            {
                await _dispatcher.InvokeAsync(() => _host.SaveAsync(profile.Id, ct)).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The session is still open in memory; ending it later saves again and reports failure then.
            }

            // After the save: the system may stop the app at any moment, and progress matters more than two seconds of usage.
            await SendUsageAsync(ct).ConfigureAwait(false);
            return true;
        },
        cancellationToken);

    /// <summary>Call when the app returns. Applies auto-lock and re-checks every rule before play continues.</summary>
    public Task OnForegroundAsync(CancellationToken cancellationToken = default) => LockedAsync(
        async ct =>
        {
            if (_foreground)
            {
                return true;
            }

            _foreground = true;
            var away = TimeAway();
            _backgroundedAt = null;
            if (State != FamilyClientState.Playing)
            {
                if (State is FamilyClientState.SelectingProfile or FamilyClientState.Locked)
                {
                    await SnapshotAsync(ct).ConfigureAwait(false);
                    Raise();
                }

                return true;
            }

            var profile = CurrentProfile!;
            if (await SnapshotAsync(ct).ConfigureAwait(false) is not { } snapshot)
            {
                return true;
            }

            var current = snapshot.Profiles.FirstOrDefault(p => p.Id == profile.Id);
            if (!await ContinueAsync(current, ct).ConfigureAwait(false))
            {
                return true;
            }

            if (current is { HasPin: true } && current.AutoLock != AutoLockDelay.Never && away >= TimeSpan.FromSeconds((int)current.AutoLock))
            {
                await LockAsync(current, ct).ConfigureAwait(false);
                return true;
            }

            Resume();
            Raise();
            return true;
        },
        cancellationToken);

    /// <summary>Stores usage and applies changed rules now. The client does this on its own every few seconds.</summary>
    public Task CheckpointAsync(CancellationToken cancellationToken = default) => LockedAsync(
        async ct =>
        {
            if (State == FamilyClientState.Playing && _foreground)
            {
                await SendUsageAsync(ct).ConfigureAwait(false);
            }

            return true;
        },
        cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _locator.Changed -= OnStoreChanged;
        await _lifetime.CancelAsync().ConfigureAwait(false);
        StopLoop();
        if (_loop is { } loop)
        {
            await loop.ConfigureAwait(false);
        }

        _gate.Dispose();
        _lifetime.Dispose();
    }

    // ---- Implementation. Everything below runs inside the gate. ----

    private async Task OpenAsync(bool resume, CancellationToken ct)
    {
        try
        {
            _local = _localFile.Load();
            _store = await _locator.LocateAsync(ct).ConfigureAwait(false);
            Mode = _store is null ? StoreMode.Standalone : StoreMode.Shared;
            if (_store is null)
            {
                if (_local.StandaloneId is null)
                {
                    SaveLocal(_local with { StandaloneId = Guid.NewGuid() });
                }

                _store = new StandaloneFamilyStore(_local.StandaloneId!.Value, _time);
            }

            var snapshot = await _store.EnsureDefaultProfileAsync(GameId, ct).ConfigureAwait(false);
            HasFamilyPin = snapshot.HasFamilyPin;
            StoreFailure = null;
            if (await AdoptLocalDataAsync(snapshot, ct).ConfigureAwait(false))
            {
                await ChooseStartAsync(snapshot, resume, ct).ConfigureAwait(false);
            }
        }
        catch (FamilyStoreException ex)
        {
            Fail(ex);
        }
    }

    /// <summary>Connects saves that predate the shared family to the default player. False when a person has to choose.</summary>
    private async Task<bool> AdoptLocalDataAsync(FamilySnapshot snapshot, CancellationToken ct)
    {
        if (snapshot.DefaultProfileId is not { } target)
        {
            return true;
        }

        var hasOldData = false;
        await HostAsync(async () => hasOldData = await _host.HasPreProfileDataAsync(ct).ConfigureAwait(false)).ConfigureAwait(false);
        if (hasOldData && !await MigrateAsync(new MigrationRequest(null, target), ct).ConfigureAwait(false))
        {
            return false;
        }

        // Only an ID this family has never heard of is a local Player. A deleted one must not leak into someone else's save.
        if (Mode == StoreMode.Shared && _local.StandaloneId is { } local && local != target
            && await _store!.GetProfileStatusAsync(local, ct).ConfigureAwait(false) == ProfileStatus.Unknown)
        {
            return await MigrateAsync(new MigrationRequest(local, target), ct).ConfigureAwait(false);
        }

        if (Mode == StoreMode.Shared && _local.StandaloneId is null)
        {
            // A game first played with Good Family must also find its save again if Good Family is removed.
            SaveLocal(_local with { StandaloneId = target });
        }

        return true;
    }

    private async Task<bool> MigrateAsync(MigrationRequest request, CancellationToken ct)
    {
        var result = MigrationResult.Conflict;
        await HostAsync(async () => result = await _host.MigrateAsync(request, ct).ConfigureAwait(false)).ConfigureAwait(false);
        if (result == MigrationResult.Conflict)
        {
            _conflict = request with { Resolution = MigrationResolution.None };
            SetState(FamilyClientState.MigrationConflict);
            return false;
        }

        _conflict = null;
        if (request.FromProfileId is { } from)
        {
            // From now on the local Player is the shared one, so removing Good Family later opens the same save.
            SaveLocal(_local with
            {
                StandaloneId = request.ToProfileId,
                LastProfileId = _local.LastProfileId == from ? request.ToProfileId : _local.LastProfileId,
            });
        }

        return true;
    }

    private async Task ChooseStartAsync(FamilySnapshot snapshot, bool resume, CancellationToken ct)
    {
        CurrentProfile = null;
        var candidate = snapshot.Profiles.FirstOrDefault(p => p.Id == _local.LastProfileId)
            ?? (_local.LastProfileId is null && snapshot.Profiles.Count == 1 ? snapshot.Profiles[0] : null);
        if (resume && snapshot.Startup == StartupBehavior.RememberLastPlayer && candidate is { Access: ProfileAccess.Allowed })
        {
            if (candidate.HasPin)
            {
                CurrentProfile = candidate;
                SetState(FamilyClientState.Locked);
                return;
            }

            if ((await StartAsync(candidate, ct).ConfigureAwait(false)).Outcome == SelectOutcome.Started)
            {
                return;
            }
        }

        SetState(FamilyClientState.SelectingProfile);
    }

    private async Task<SelectResult> SelectCoreAsync(Guid profileId, string? pin, CancellationToken ct)
    {
        if (State is FamilyClientState.NotInitialized or FamilyClientState.MigrationConflict or FamilyClientState.StoreUnavailable)
        {
            return new SelectResult(SelectOutcome.StoreUnavailable);
        }

        if (State == FamilyClientState.SaveFailed
            || (State == FamilyClientState.Playing && !await EndAsync(CurrentProfile!.Id, SessionEndReason.SwitchPlayer, ct).ConfigureAwait(false)))
        {
            return new SelectResult(SelectOutcome.SaveFailed);
        }

        if (await SnapshotAsync(ct).ConfigureAwait(false) is not { } snapshot)
        {
            return new SelectResult(SelectOutcome.StoreUnavailable);
        }

        var profile = snapshot.Profiles.FirstOrDefault(p => p.Id == profileId);
        if (Refusal(profile) is { } refused)
        {
            return new SelectResult(refused);
        }

        if (profile!.HasPin)
        {
            var key = profileId.ToString("N");
            if (pin is null)
            {
                return new SelectResult(SelectOutcome.NeedsPin);
            }

            if (_throttle.Remaining(key) is { Ticks: > 0 } wait)
            {
                return new SelectResult(SelectOutcome.RetryLater, wait);
            }

            try
            {
                if (!await _store!.VerifyProfilePinAsync(profileId, pin, ct).ConfigureAwait(false))
                {
                    _throttle.Fail(key);
                    return new SelectResult(SelectOutcome.WrongPin, PinThrottle.Delay);
                }
            }
            catch (FamilyStoreException ex)
            {
                Fail(ex);
                return new SelectResult(SelectOutcome.StoreUnavailable);
            }

            _throttle.Succeed(key);
        }

        return await StartAsync(profile, ct).ConfigureAwait(false);
    }

    private async Task<DeleteResult> RequestDeleteCoreAsync(string? pin, CancellationToken ct)
    {
        if (State != FamilyClientState.Playing || CurrentProfile is not { } player)
        {
            return new DeleteResult(DeleteOutcome.Unavailable);
        }

        try
        {
            // Read again: a parent may have changed the setting a moment ago.
            var snapshot = await _store!.GetSnapshotAsync(GameId, ct).ConfigureAwait(false);
            HasFamilyPin = snapshot.HasFamilyPin;
            if (snapshot.Profiles.FirstOrDefault(p => p.Id == player.Id) is not { } latest)
            {
                return new DeleteResult(DeleteOutcome.Unavailable);
            }

            if (!latest.PreventInGameDeletes)
            {
                return new DeleteResult(DeleteOutcome.Allowed);
            }

            if (!snapshot.HasFamilyPin)
            {
                return new DeleteResult(DeleteOutcome.NoFamilyPin);
            }

            if (pin is null)
            {
                return new DeleteResult(DeleteOutcome.NeedsFamilyPin);
            }

            if (_throttle.Remaining(FamilyPinKey) is { Ticks: > 0 } wait)
            {
                return new DeleteResult(DeleteOutcome.RetryLater, wait);
            }

            if (!await _store.VerifyFamilyPinAsync(pin, ct).ConfigureAwait(false))
            {
                _throttle.Fail(FamilyPinKey);
                return new DeleteResult(DeleteOutcome.WrongPin, PinThrottle.Delay);
            }

            _throttle.Succeed(FamilyPinKey);
            return new DeleteResult(DeleteOutcome.Allowed);
        }
        catch (FamilyStoreException)
        {
            // The last known setting decides, so a passing problem neither opens nor blocks more than before.
            return new DeleteResult(player.PreventInGameDeletes ? DeleteOutcome.StoreUnavailable : DeleteOutcome.Allowed);
        }
    }

    private static SelectOutcome? Refusal(ProfileSummary? profile) => profile?.Access switch
    {
        ProfileAccess.Allowed => null,
        ProfileAccess.Blocked => SelectOutcome.Blocked,
        ProfileAccess.TimeExhausted => SelectOutcome.TimeExhausted,
        _ => SelectOutcome.Unavailable,
    };

    private async Task<SelectResult> StartAsync(ProfileSummary profile, CancellationToken ct)
    {
        try
        {
            await _dispatcher.InvokeAsync(() => _host.LoadAsync(profile, ct)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new SelectResult(SelectOutcome.LoadFailed);
        }

        if (_local.LastProfileId != profile.Id)
        {
            try
            {
                SaveLocal(_local with { LastProfileId = profile.Id });
            }
            catch (FamilyStoreException)
            {
                // Not remembering the player is an inconvenience, not a reason to refuse play.
            }
        }

        _meter = new UsageMeter(_time, profile.Id, GameId);
        _storeFailingSince = null;
        SessionNumber++;
        CurrentProfile = profile;
        LastEndReason = null;
        SetState(FamilyClientState.Playing);
        Resume();
        CheckWarning();
        return new SelectResult(SelectOutcome.Started);
    }

    private void Resume()
    {
        if (!_foreground || State != FamilyClientState.Playing)
        {
            return;
        }

        if (_suspensions == 0)
        {
            _meter!.Start();
        }

        StartLoop();
    }

    /// <summary>Stops play, stores usage and lets the game save. False leaves the client in SaveFailed.</summary>
    private async Task<bool> EndAsync(Guid profileId, SessionEndReason reason, CancellationToken ct)
    {
        StopLoop();
        if (_meter is { } meter)
        {
            meter.Stop();
            try
            {
                // At most two sends: one that was already in flight and one with the rest.
                while (meter.HasUnsent && _store is not null)
                {
                    await _store.RecordUsageAsync(meter.Next(), ct).ConfigureAwait(false);
                    meter.Confirm();
                }
            }
            catch (FamilyStoreException)
            {
                // Saving the game matters more than the last seconds of usage.
            }

            _meter = null;
        }

        try
        {
            await _dispatcher.InvokeAsync(() => _host.SaveAndCloseAsync(profileId, reason, ct)).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !_lifetime.IsCancellationRequested)
        {
            _pendingSave = (profileId, reason);
            LastEndReason = reason;
            SetState(FamilyClientState.SaveFailed);
            return false;
        }

        _pendingSave = null;
        LastEndReason = reason == SessionEndReason.SwitchPlayer ? null : reason;
        if (reason != SessionEndReason.Locked)
        {
            CurrentProfile = null;
        }

        SetState(reason == SessionEndReason.Locked ? FamilyClientState.Locked : FamilyClientState.SelectingProfile);
        return true;
    }

    private Task<bool> LockAsync(ProfileSummary profile, CancellationToken ct)
    {
        CurrentProfile = profile;
        return EndAsync(profile.Id, SessionEndReason.Locked, ct);
    }

    /// <summary>Applies the newest rules to the running session. False when the session was ended.</summary>
    private async Task<bool> ContinueAsync(ProfileSummary? latest, CancellationToken ct)
    {
        SessionEndReason? end = latest?.Access switch
        {
            ProfileAccess.Allowed => null,
            ProfileAccess.Blocked => SessionEndReason.Blocked,
            ProfileAccess.TimeExhausted => SessionEndReason.TimeExpired,
            _ => SessionEndReason.ProfileRemoved,
        };
        if (end is { } reason)
        {
            await EndAsync(CurrentProfile!.Id, reason, ct).ConfigureAwait(false);
            return false;
        }

        var changed = latest != CurrentProfile;
        CurrentProfile = latest;
        CheckWarning();
        if (changed)
        {
            Raise();
        }

        return true;
    }

    private async Task SendUsageAsync(CancellationToken ct)
    {
        try
        {
            var latest = await _store!.RecordUsageAsync(_meter!.Next(), ct).ConfigureAwait(false);
            _meter.Confirm();
            _storeFailingSince = null;
            await ContinueAsync(latest, ct).ConfigureAwait(false);
        }
        catch (FamilyStoreException ex)
        {
            _storeFailingSince ??= _time.GetTimestamp();
            if (ex.Error == FamilyStoreError.Transient && _time.GetElapsedTime(_storeFailingSince.Value) < _options.StoreFailureTolerance)
            {
                return;
            }

            if (await EndAsync(CurrentProfile!.Id, SessionEndReason.StoreUnavailable, ct).ConfigureAwait(false))
            {
                // Distinguishes "Good Family was removed" (standalone) from a store that is failing.
                await OpenAsync(resume: false, ct).ConfigureAwait(false);
            }
        }
    }

    private void CheckWarning()
    {
        var remaining = CurrentProfile?.Remaining;
        if (remaining is null || remaining > _options.WarningThreshold)
        {
            _warnedDay = null;
            return;
        }

        var today = GameplayDay.Today(_time);
        if (_warnedDay != today && remaining > TimeSpan.Zero)
        {
            _warnedDay = today;
            TimeWarning?.Invoke(this, new TimeWarningEventArgs(remaining.Value));
        }
    }

    private async Task<FamilySnapshot?> SnapshotAsync(CancellationToken ct)
    {
        if (_store is null)
        {
            return null;
        }

        try
        {
            // Good Family can be installed or removed while this game is running.
            var located = Mode == StoreMode.Standalone || State != FamilyClientState.Playing ? await _locator.LocateAsync(ct).ConfigureAwait(false) : _store;
            if (located is null != (Mode == StoreMode.Standalone))
            {
                if (State == FamilyClientState.Playing && !await EndAsync(CurrentProfile!.Id, SessionEndReason.StoreUnavailable, ct).ConfigureAwait(false))
                {
                    return null;
                }

                await OpenAsync(resume: false, ct).ConfigureAwait(false);
                return State == FamilyClientState.SelectingProfile ? await _store.GetSnapshotAsync(GameId, ct).ConfigureAwait(false) : null;
            }

            var snapshot = await _store.GetSnapshotAsync(GameId, ct).ConfigureAwait(false);
            HasFamilyPin = snapshot.HasFamilyPin;
            return snapshot;
        }
        catch (FamilyStoreException ex)
        {
            if (State == FamilyClientState.Playing && !await EndAsync(CurrentProfile!.Id, SessionEndReason.StoreUnavailable, ct).ConfigureAwait(false))
            {
                return null;
            }

            Fail(ex);
            return null;
        }
    }

    private void Fail(FamilyStoreException ex)
    {
        StoreFailure = ex;
        CurrentProfile = null;
        SetState(FamilyClientState.StoreUnavailable);
    }

    private TimeSpan TimeAway()
    {
        if (_backgroundedAt is not { } at)
        {
            return TimeSpan.Zero;
        }

        // Mobile monotonic clocks can pause in deep sleep, so the wall clock is considered as well.
        var mono = _time.GetElapsedTime(at.Mono);
        var wall = _time.GetUtcNow() - at.Wall;
        return mono > wall ? mono : wall;
    }

    private async Task HostAsync(Func<Task> action)
    {
        try
        {
            await _dispatcher.InvokeAsync(action).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or FamilyStoreException))
        {
            throw new FamilyStoreException(FamilyStoreError.StorageFailure, "This game could not prepare its saved progress. Nothing was removed.", ex);
        }
    }

    private void SaveLocal(LocalState state)
    {
        _localFile.Save(state);
        _local = state;
    }

    private void SetState(FamilyClientState state)
    {
        State = state;
        Raise();
    }

    private void Raise() => StateChanged?.Invoke(this, EventArgs.Empty);

    // ---- Checkpoint loop ----

    private void StartLoop()
    {
        if (!_options.AutomaticCheckpoints || _loopStop is not null)
        {
            return;
        }

        _loopStop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = _loopStop.Token;
        _loop = Task.Run(() => LoopAsync(token), CancellationToken.None);
    }

    private void StopLoop()
    {
        _loopStop?.Cancel();
        _loopStop?.Dispose();
        _loopStop = null;
    }

    private async Task LoopAsync(CancellationToken stop)
    {
        try
        {
            while (true)
            {
                // Wake early when time runs out before the next regular checkpoint.
                var delay = _options.CheckpointInterval;
                if (CurrentProfile?.Remaining is { } left && left < delay)
                {
                    delay = left > TimeSpan.FromMilliseconds(50) ? left : TimeSpan.FromMilliseconds(50);
                }

                await Task.Delay(delay, _time, stop).ConfigureAwait(false);

                // Not cancelled by StopLoop: a checkpoint that ends the session must finish its save.
                await CheckpointAsync(_lifetime.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    private void OnStoreChanged(object? sender, EventArgs e) => _ = RefreshAsync();

    private async Task RefreshAsync()
    {
        try
        {
            await LockedAsync(
                async ct =>
                {
                    if (State == FamilyClientState.Playing && _foreground)
                    {
                        await SendUsageAsync(ct).ConfigureAwait(false);
                    }
                    else if (State is FamilyClientState.SelectingProfile or FamilyClientState.Locked)
                    {
                        await RefreshIdleAsync(ct).ConfigureAwait(false);
                    }

                    return true;
                },
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    private async Task RefreshIdleAsync(CancellationToken ct)
    {
        if (await SnapshotAsync(ct).ConfigureAwait(false) is not { } snapshot)
        {
            return;
        }

        if (State == FamilyClientState.Locked)
        {
            var latest = snapshot.Profiles.FirstOrDefault(p => p.Id == CurrentProfile?.Id);
            CurrentProfile = latest;
            if (latest is null || latest.Access != ProfileAccess.Allowed)
            {
                CurrentProfile = null;
                SetState(FamilyClientState.SelectingProfile);
                return;
            }
        }

        Raise();
    }

    private async Task<T> LockedAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
        await _gate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            return await action(linked.Token).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed class Suspension(FamilyClient client) : IAsyncDisposable
    {
        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }

            await client.LockedAsync(
                _ =>
                {
                    client._suspensions--;
                    client.Resume();
                    return Task.FromResult(true);
                },
                CancellationToken.None).ConfigureAwait(false);
        }
    }
}
