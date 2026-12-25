using Good.Family.Core;
using Microsoft.Data.Sqlite;

namespace Good.Family.Storage;

/// <summary>
/// The shared store. Every operation opens its own connection and runs one immediate transaction, so separately
/// installed apps never hold a lock while idle. That matters on iOS, which terminates a suspended app that still
/// holds a lock on a file in an App Group container; for the same reason the rollback journal is used, not WAL.
/// </summary>
public sealed partial class SqliteFamilyStore : IFamilyAdminStore
{
    public const string FileName = "family.db";
    private readonly string _connectionString;
    private readonly string _path;
    private readonly TimeProvider _time;
    private readonly Func<IDisposable?>? _operationScope;

    /// <param name="path">Full path of the database file.</param>
    /// <param name="time">Clock; the gameplay day comes from its local time zone.</param>
    /// <param name="operationScope">Optional platform guard held for each operation (an iOS background task).</param>
    /// <param name="busyTimeoutSeconds">Bounded wait for another process.</param>
    public SqliteFamilyStore(string path, TimeProvider? time = null, Func<IDisposable?>? operationScope = null, int busyTimeoutSeconds = 5)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _time = time ?? TimeProvider.System;
        _operationScope = operationScope;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            DefaultTimeout = busyTimeoutSeconds,
            ForeignKeys = true,
        }.ToString();
    }

    /// <summary>Raised after a committed administrative change, extension or default creation made through this instance.</summary>
    public event EventHandler? Changed;

    public Task<FamilySnapshot> GetSnapshotAsync(string gameId, CancellationToken cancellationToken = default)
    {
        GameIds.Require(gameId);
        return RunAsync(db => Snapshot(db, gameId), false, cancellationToken);
    }

    public Task<FamilySnapshot> EnsureDefaultProfileAsync(string gameId, CancellationToken cancellationToken = default)
    {
        GameIds.Require(gameId);
        return RunAsync(
            db =>
            {
                if (db.Long("SELECT count(*) FROM profiles WHERE archived = 0") == 0)
                {
                    var id = Guid.NewGuid();
                    Insert(db, id, ProfileEdit.CreateNew(ProfileRules.DefaultName), archived: false, photo: null);
                    db.Run("UPDATE family SET default_profile_id = $id WHERE id = 1", ("id", id));
                }
                else
                {
                    RepairDefault(db);
                }

                return Snapshot(db, gameId);
            },
            true,
            cancellationToken);
    }

    public Task<ProfileStatus> GetProfileStatusAsync(Guid profileId, CancellationToken cancellationToken = default) => RunAsync(
        db =>
        {
            var row = db.Query("SELECT archived FROM profiles WHERE id = $id", r => r.GetInt64(0), ("id", profileId));
            return row.Count > 0 ? (row[0] == 0 ? ProfileStatus.Active : ProfileStatus.Archived)
                : db.Long("SELECT count(*) FROM deleted_profiles WHERE id = $id", ("id", profileId)) > 0 ? ProfileStatus.Deleted
                : ProfileStatus.Unknown;
        },
        false,
        cancellationToken);

    public Task<byte[]?> GetPhotoAsync(Guid profileId, CancellationToken cancellationToken = default) =>
        RunAsync(db => db.Blob("SELECT photo FROM profiles WHERE id = $id", ("id", profileId)), false, cancellationToken);

    public Task<bool> VerifyProfilePinAsync(Guid profileId, string pin, CancellationToken cancellationToken = default) => RunAsync(
        db => db.Text("SELECT pin FROM profiles WHERE id = $id AND archived = 0", ("id", profileId)) is { } stored
            && string.Equals(stored, pin, StringComparison.Ordinal),
        false,
        cancellationToken);

    public Task<bool> VerifyFamilyPinAsync(string pin, CancellationToken cancellationToken = default) => RunAsync(
        db => db.Text("SELECT family_pin FROM family WHERE id = 1") is { } stored && string.Equals(stored, pin, StringComparison.Ordinal),
        false,
        cancellationToken);

    public Task<ProfileSummary?> RecordUsageAsync(UsageCheckpoint checkpoint, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        GameIds.Require(checkpoint.GameId);
        if (checkpoint.SessionId == Guid.Empty || checkpoint.Slices.Any(s => s.Duration < TimeSpan.Zero || s.Duration > TimeSpan.FromHours(25)))
        {
            throw new ArgumentException("The usage report is not valid.", nameof(checkpoint));
        }

        return RunAsync(
            db =>
            {
                var today = GameplayDay.Today(_time);
                if (db.Long("SELECT count(*) FROM profiles WHERE id = $id", ("id", checkpoint.ProfileId)) == 0)
                {
                    return null;
                }

                var isNew = db.Run(
                    """
                    INSERT INTO session_receipts VALUES ($session, $sequence, $day)
                    ON CONFLICT (session_id) DO UPDATE SET sequence = excluded.sequence, day = excluded.day
                    WHERE excluded.sequence > session_receipts.sequence
                    """,
                    ("session", checkpoint.SessionId),
                    ("sequence", checkpoint.Sequence),
                    ("day", today)) > 0;
                if (isNew)
                {
                    // Earlier days are over: their time no longer limits anything, and no history is kept.
                    foreach (var slice in checkpoint.Slices.Where(s => s.Day >= today && s.Duration > TimeSpan.Zero))
                    {
                        db.Run(
                            """
                            INSERT INTO usage_today VALUES ($profile, $day, $game, $ms)
                            ON CONFLICT DO UPDATE SET used_ms = used_ms + excluded.used_ms
                            """,
                            ("profile", checkpoint.ProfileId),
                            ("day", slice.Day),
                            ("game", checkpoint.GameId),
                            ("ms", slice.Duration));
                    }
                }

                Prune(db, today);
                return Summary(db, checkpoint.ProfileId, checkpoint.GameId, today);
            },
            false,
            cancellationToken);
    }

    public Task<GrantResult> GrantWithFamilyPinAsync(Guid profileId, string gameId, string familyPin, TimeGrant grant, CancellationToken cancellationToken = default)
    {
        GameIds.Require(gameId);
        RequireGrant(grant);
        return RunAsync(
            db =>
            {
                var today = GameplayDay.Today(_time);
                var stored = db.Text("SELECT family_pin FROM family WHERE id = 1");
                if (stored is null)
                {
                    return new GrantResult(GrantOutcome.NoFamilyPin, null);
                }

                if (!string.Equals(stored, familyPin, StringComparison.Ordinal))
                {
                    return new GrantResult(GrantOutcome.WrongPin, null);
                }

                var summary = Summary(db, profileId, gameId, today);
                if (summary is null || summary.Access is ProfileAccess.Archived)
                {
                    return new GrantResult(GrantOutcome.ProfileUnavailable, summary);
                }

                if (summary.Access is ProfileAccess.Blocked)
                {
                    return new GrantResult(GrantOutcome.GameBlocked, summary);
                }

                var plan = PolicyEvaluator.Grant(Inputs(db, profileId, gameId, today), grant);
                SaveExtra(db, profileId, string.Empty, today, plan.Combined);
                SaveExtra(db, profileId, gameId, today, plan.Game);
                db.Bump();
                return new GrantResult(GrantOutcome.Granted, Summary(db, profileId, gameId, today));
            },
            true,
            cancellationToken);
    }

    // ---- Shared implementation ----

    private static FamilySnapshot SnapshotCore(Db db, string gameId, DateOnly today)
    {
        var settings = db.Query(
            "SELECT revision, startup, family_pin IS NOT NULL, default_profile_id FROM family WHERE id = 1",
            r => (Revision: r.GetInt64(0), Startup: Db.Enumeration(r.GetInt64(1), StartupBehavior.RememberLastPlayer), HasPin: r.GetBoolean(2), Default: Db.Str(r, 3)))[0];
        var ids = db.Query("SELECT id FROM profiles WHERE archived = 0 ORDER BY position, id", r => Guid.Parse(r.GetString(0)));
        return new FamilySnapshot(
            settings.Revision,
            today,
            settings.Startup,
            settings.HasPin,
            settings.Default is null ? null : Guid.Parse(settings.Default),
            [.. ids.Select(id => Summary(db, id, gameId, today)!)]);
    }

    private FamilySnapshot Snapshot(Db db, string gameId) => SnapshotCore(db, gameId, GameplayDay.Today(_time));

    private static ProfileSummary? Summary(Db db, Guid id, string gameId, DateOnly today)
    {
        var rows = db.Query(
            "SELECT name, avatar_kind, avatar_asset, photo_revision, pin IS NOT NULL, auto_lock, revision, prevent_deletes FROM profiles WHERE id = $id",
            r => new
            {
                Name = r.GetString(0),
                Avatar = new AvatarRef(Db.Enumeration(r.GetInt64(1), AvatarKind.Illustration), r.GetString(2), r.GetInt64(3)),
                HasPin = r.GetBoolean(4),
                AutoLock = Db.Enumeration(r.GetInt64(5), AutoLockDelay.FiveMinutes),
                Revision = r.GetInt64(6),
                PreventDeletes = r.GetBoolean(7),
            },
            ("id", id));
        if (rows.Count == 0)
        {
            return null;
        }

        var p = rows[0];
        var access = PolicyEvaluator.Evaluate(Inputs(db, id, gameId, today));
        return new ProfileSummary(id, p.Name, p.Avatar, p.HasPin, p.AutoLock, access.Access, access.CombinedRemaining, access.GameRemaining, p.Revision)
        {
            PreventInGameDeletes = p.PreventDeletes,
        };
    }

    private static PolicyInputs Inputs(Db db, Guid id, string gameId, DateOnly day)
    {
        var profile = db.Query(
            "SELECT archived, weekday_ms, weekend_ms FROM profiles WHERE id = $id",
            r => (Archived: r.GetBoolean(0), Limits: new WeeklyAllowance(Db.Span(r, 1), Db.Span(r, 2))),
            ("id", id))[0];
        var game = Policy(db, id, gameId);
        return new PolicyInputs(
            profile.Archived,
            game.Blocked,
            profile.Limits.For(day),
            game.Allowance.For(day),
            Used(db, id, null, day),
            Used(db, id, gameId, day),
            Extra(db, id, string.Empty, day),
            Extra(db, id, gameId, day));
    }

    private static GamePolicy Policy(Db db, Guid id, string gameId) => db.Query(
        "SELECT blocked, weekday_ms, weekend_ms FROM game_policies WHERE profile_id = $id AND game_id = $game",
        r => new GamePolicy(r.GetBoolean(0), new WeeklyAllowance(Db.Span(r, 1), Db.Span(r, 2))),
        ("id", id),
        ("game", gameId)).FirstOrDefault() ?? GamePolicy.Default;

    private static TimeSpan Used(Db db, Guid id, string? gameId, DateOnly day) => TimeSpan.FromMilliseconds(db.Long(
        "SELECT sum(used_ms) FROM usage_today WHERE profile_id = $id AND day = $day AND ($game IS NULL OR game_id = $game)",
        ("id", id),
        ("day", day),
        ("game", gameId)));

    private static DailyExtra Extra(Db db, Guid id, string scope, DateOnly day) => db.Query(
        "SELECT extra_ms, unlimited FROM extra_today WHERE profile_id = $id AND day = $day AND game_id = $scope",
        r => new DailyExtra(TimeSpan.FromMilliseconds(r.GetInt64(0)), r.GetBoolean(1)),
        ("id", id),
        ("day", day),
        ("scope", scope)).FirstOrDefault() ?? DailyExtra.None;

    private static void SaveExtra(Db db, Guid id, string scope, DateOnly day, DailyExtra extra)
    {
        if (extra == DailyExtra.None)
        {
            db.Run("DELETE FROM extra_today WHERE profile_id = $id AND day = $day AND game_id = $scope", ("id", id), ("day", day), ("scope", scope));
            return;
        }

        db.Run(
            "INSERT OR REPLACE INTO extra_today VALUES ($id, $day, $scope, $extra, $unlimited)",
            ("id", id),
            ("day", day),
            ("scope", scope),
            ("extra", extra.Extra),
            ("unlimited", extra.Unlimited));
    }

    private static void Prune(Db db, DateOnly today)
    {
        db.Run("DELETE FROM usage_today WHERE day < $day", ("day", today));
        db.Run("DELETE FROM extra_today WHERE day < $day", ("day", today));

        // Receipts stay one more day so that a checkpoint retried across the cutoff is still recognized.
        db.Run("DELETE FROM session_receipts WHERE day < $day", ("day", today.AddDays(-1)));
    }

    /// <summary>Keeps the default pointer on an active profile: the current one, otherwise the first active profile.</summary>
    private static void RepairDefault(Db db) => db.Run(
        """
        UPDATE family SET default_profile_id = (SELECT id FROM profiles WHERE archived = 0 ORDER BY position, id LIMIT 1)
        WHERE id = 1 AND NOT EXISTS (
            SELECT 1 FROM profiles p WHERE p.id = family.default_profile_id AND p.archived = 0)
        """);

    private static void RequireGrant(TimeGrant grant)
    {
        if (grant is not { IsValid: true })
        {
            throw new ArgumentException("Extra time must be 5, 15, 30 or 60 minutes, or unlimited for today.", nameof(grant));
        }
    }

    private Task<T> RunAsync<T>(Func<Db, T> work, bool notify, CancellationToken cancellationToken) => Task.Run(
        () =>
        {
            var result = Execute(work, cancellationToken);
            if (notify)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }

            return result;
        },
        cancellationToken);

    private T Execute<T>(Func<Db, T> work, CancellationToken cancellationToken)
    {
        using var scope = _operationScope?.Invoke();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            using (var pragma = connection.CreateCommand())
            {
                pragma.CommandText = "PRAGMA journal_mode = DELETE; PRAGMA synchronous = FULL;";
                pragma.ExecuteNonQuery();
            }

            Schema.Ensure(connection);
            cancellationToken.ThrowIfCancellationRequested();
            using var transaction = connection.BeginTransaction(deferred: false);
            var result = work(new Db(connection, transaction));
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return result;
        }
        catch (SqliteException ex)
        {
            throw Db.Translate(ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new FamilyStoreException(FamilyStoreError.AccessDenied, "This app cannot open the shared family data.", ex);
        }
        catch (IOException ex)
        {
            throw new FamilyStoreException(FamilyStoreError.StorageFailure, "The family data could not be opened.", ex);
        }
    }
}
