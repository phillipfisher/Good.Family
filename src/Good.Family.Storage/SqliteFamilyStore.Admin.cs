using Good.Family.Core;

namespace Good.Family.Storage;

public sealed partial class SqliteFamilyStore
{
    public Task<FamilyOverview> GetOverviewAsync(CancellationToken cancellationToken = default) => RunAsync(
        db => new FamilyOverview(db.Long("SELECT revision FROM family WHERE id = 1"), Settings(db), Details(db)),
        false,
        cancellationToken);

    public Task<Guid> CreateProfileAsync(ProfileEdit edit, CancellationToken cancellationToken = default)
    {
        edit = Validate(edit);
        return RunAsync(
            db =>
            {
                var id = Guid.NewGuid();
                Insert(db, id, edit, archived: false, edit.NewPhoto);
                RepairDefault(db);
                return id;
            },
            true,
            cancellationToken);
    }

    public Task UpdateProfileAsync(Guid profileId, ProfileEdit edit, long expectedRevision, CancellationToken cancellationToken = default)
    {
        edit = Validate(edit);
        return RunAsync(
            db =>
            {
                var current = db.Query("SELECT revision FROM profiles WHERE id = $id", r => r.GetInt64(0), ("id", profileId));
                if (current.Count == 0 || current[0] != expectedRevision)
                {
                    throw new FamilyStoreException(FamilyStoreError.Conflict, "This profile was changed somewhere else. Reopen it and try again.");
                }

                var revision = db.Bump();
                db.Run(
                    """
                    UPDATE profiles SET name = $name, avatar_kind = $kind, avatar_asset = $asset, pin = $pin, auto_lock = $lock,
                        weekday_ms = $weekday, weekend_ms = $weekend, prevent_deletes = $preventDeletes, revision = $revision
                    WHERE id = $id
                    """,
                    ("id", profileId),
                    ("preventDeletes", edit.PreventInGameDeletes),
                    ("name", edit.Name),
                    ("kind", edit.AvatarKind),
                    ("asset", edit.AvatarAssetId),
                    ("pin", edit.Pin),
                    ("lock", edit.AutoLock),
                    ("weekday", edit.Combined.Weekday),
                    ("weekend", edit.Combined.Weekend),
                    ("revision", revision));
                if (edit.NewPhoto is not null)
                {
                    db.Run("UPDATE profiles SET photo = $photo, photo_revision = $revision WHERE id = $id", ("photo", edit.NewPhoto), ("revision", revision), ("id", profileId));
                }

                WritePolicies(db, profileId, edit.Games);
                return true;
            },
            true,
            cancellationToken);
    }

    public Task SetArchivedAsync(Guid profileId, bool archived, CancellationToken cancellationToken = default) => RunAsync(
        db =>
        {
            Require(db.Run("UPDATE profiles SET archived = $archived, revision = $revision WHERE id = $id", ("archived", archived), ("revision", db.Bump()), ("id", profileId)));
            RepairDefault(db);
            return true;
        },
        true,
        cancellationToken);

    public Task DeleteProfileAsync(Guid profileId, CancellationToken cancellationToken = default) => RunAsync(
        db =>
        {
            Require(db.Run("DELETE FROM profiles WHERE id = $id", ("id", profileId)));
            db.Run("INSERT OR REPLACE INTO deleted_profiles VALUES ($id, $revision)", ("id", profileId), ("revision", db.Bump()));
            RepairDefault(db);
            return true;
        },
        true,
        cancellationToken);

    public Task SetFamilyPinAsync(string? pin, CancellationToken cancellationToken = default)
    {
        pin = PinRules.Normalize(pin);
        return RunAsync(
            db =>
            {
                db.Run("UPDATE family SET family_pin = $pin WHERE id = 1", ("pin", pin));
                return db.Bump();
            },
            true,
            cancellationToken);
    }

    public Task SetStartupBehaviorAsync(StartupBehavior startup, CancellationToken cancellationToken = default) => RunAsync(
        db =>
        {
            db.Run("UPDATE family SET startup = $startup WHERE id = 1", ("startup", startup));
            return db.Bump();
        },
        true,
        cancellationToken);

    public Task<AllowanceToday> GetAllowanceTodayAsync(Guid profileId, string? gameId, CancellationToken cancellationToken = default) =>
        RunAsync(db => Allowance(db, profileId, gameId), false, cancellationToken);

    public Task<AllowanceToday> GrantTodayAsync(Guid profileId, string? gameId, TimeGrant grant, CancellationToken cancellationToken = default)
    {
        RequireGrant(grant);
        return ChangeExtraAsync(profileId, gameId, a => PolicyEvaluator.GrantSingle(a.Limit, a.Used, a.Exception, grant), cancellationToken);
    }

    public Task<AllowanceToday> ClearGrantTodayAsync(Guid profileId, string? gameId, CancellationToken cancellationToken = default) =>
        ChangeExtraAsync(profileId, gameId, _ => DailyExtra.None, cancellationToken);

    public Task<CatalogState> GetCatalogStateAsync(CancellationToken cancellationToken = default) => RunAsync(
        db => db.Query(
            "SELECT json, etag, last_attempt, last_success, last_error FROM catalog_cache WHERE id = 1",
            r => new CatalogState(Db.Str(r, 0), Db.Str(r, 1), Instant(r, 2), Instant(r, 3), Db.Str(r, 4)))[0],
        false,
        cancellationToken);

    public Task SaveCatalogStateAsync(CatalogState state, CancellationToken cancellationToken = default) => RunAsync(
        db => db.Run(
            "UPDATE catalog_cache SET json = $json, etag = $etag, last_attempt = $attempt, last_success = $success, last_error = $error WHERE id = 1",
            ("json", state.Json),
            ("etag", state.ETag),
            ("attempt", state.LastAttempt?.ToUnixTimeMilliseconds()),
            ("success", state.LastSuccess?.ToUnixTimeMilliseconds()),
            ("error", state.LastError)),
        false,
        cancellationToken);

    public Task<FamilyBackup> ExportAsync(CancellationToken cancellationToken = default) => RunAsync(
        db =>
        {
            var settings = Settings(db);
            var profiles = Details(db).Select(p => new BackupProfile(p.Id, p.Name, p.Avatar.Kind, p.Avatar.AssetId, p.Pin, p.AutoLock, p.Archived, p.Combined, p.Games)
            {
                Photo = db.Blob("SELECT photo FROM profiles WHERE id = $id", ("id", p.Id)),
                PreventInGameDeletes = p.PreventInGameDeletes,
            }).ToList();
            return new FamilyBackup(settings.FamilyPin, settings.Startup, settings.DefaultProfileId, profiles);
        },
        false,
        cancellationToken);

    /// <summary>Applies an already validated backup in one transaction. Any failure leaves the family untouched.</summary>
    public Task<RestoreSummary> RestoreAsync(FamilyBackup backup, RestoreMode mode, RestoreConflict conflict, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(backup);
        return RunAsync(
            db =>
            {
                var existing = db.Query("SELECT id FROM profiles", r => Guid.Parse(r.GetString(0))).ToHashSet();
                int added = 0, replaced = 0, kept = 0, removed = 0;
                var revision = db.Bump();
                if (mode == RestoreMode.Replace)
                {
                    foreach (var id in existing.Except(backup.Profiles.Select(p => p.Id)).ToList())
                    {
                        db.Run("DELETE FROM profiles WHERE id = $id", ("id", id));
                        db.Run("INSERT OR REPLACE INTO deleted_profiles VALUES ($id, $revision)", ("id", id), ("revision", revision));
                        removed++;
                    }
                }

                foreach (var p in backup.Profiles)
                {
                    var exists = existing.Contains(p.Id);
                    if (exists && mode == RestoreMode.Merge && conflict == RestoreConflict.KeepExisting)
                    {
                        kept++;
                        continue;
                    }

                    var edit = new ProfileEdit(p.Name, p.AvatarKind, p.AvatarAssetId, p.Pin, p.AutoLock, p.Combined, p.Games) { PreventInGameDeletes = p.PreventInGameDeletes };
                    if (exists)
                    {
                        // Update in place so that time already used today still counts.
                        db.Run(
                            """
                            UPDATE profiles SET name = $name, avatar_kind = $kind, avatar_asset = $asset, photo = $photo,
                                photo_revision = $photoRevision, pin = $pin, auto_lock = $lock, archived = $archived,
                                weekday_ms = $weekday, weekend_ms = $weekend, prevent_deletes = $preventDeletes, revision = $revision
                            WHERE id = $id
                            """,
                            ("preventDeletes", p.PreventInGameDeletes),
                            ("id", p.Id),
                            ("name", p.Name),
                            ("kind", p.AvatarKind),
                            ("asset", p.AvatarAssetId),
                            ("photo", p.Photo),
                            ("photoRevision", p.Photo is null ? 0L : revision),
                            ("pin", p.Pin),
                            ("lock", p.AutoLock),
                            ("archived", p.Archived),
                            ("weekday", p.Combined.Weekday),
                            ("weekend", p.Combined.Weekend),
                            ("revision", revision));
                        WritePolicies(db, p.Id, p.Games);
                        replaced++;
                    }
                    else
                    {
                        Insert(db, p.Id, edit, p.Archived, p.Photo);
                        added++;
                    }

                    db.Run("DELETE FROM deleted_profiles WHERE id = $id", ("id", p.Id));
                }

                // On a store without any profiles there is nothing to keep, so the backup settings apply.
                var useSettings = mode == RestoreMode.Replace || conflict == RestoreConflict.UseBackup || existing.Count == 0;
                if (useSettings)
                {
                    db.Run(
                        "UPDATE family SET family_pin = $pin, startup = $startup, default_profile_id = $default WHERE id = 1",
                        ("pin", backup.FamilyPin),
                        ("startup", backup.Startup),
                        ("default", backup.DefaultProfileId));
                }

                RepairDefault(db);
                return new RestoreSummary(added, replaced, kept, removed, useSettings);
            },
            true,
            cancellationToken);
    }

    private static ProfileEdit Validate(ProfileEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        ProfileRules.RequireAllowance(edit.Combined.Weekday);
        ProfileRules.RequireAllowance(edit.Combined.Weekend);
        foreach (var (id, policy) in edit.Games)
        {
            GameIds.Require(id);
            ProfileRules.RequireAllowance(policy.Allowance.Weekday);
            ProfileRules.RequireAllowance(policy.Allowance.Weekend);
        }

        if (!AvatarCatalog.IsWellFormed(edit.AvatarAssetId))
        {
            throw new ArgumentException("The avatar ID is not valid.", nameof(edit));
        }

        if (edit.NewPhoto is not null && !PhotoRules.IsAcceptable(edit.NewPhoto))
        {
            throw new ArgumentException("The photo is not a normalized image.", nameof(edit));
        }

        return edit with { Name = ProfileRules.NormalizeName(edit.Name), Pin = PinRules.Normalize(edit.Pin) };
    }

    private static void Insert(Db db, Guid id, ProfileEdit edit, bool archived, byte[]? photo)
    {
        var revision = db.Bump();
        db.Run(
            """
            INSERT INTO profiles (id, position, name, avatar_kind, avatar_asset, photo, photo_revision, pin, auto_lock, archived, weekday_ms, weekend_ms, prevent_deletes, revision)
            VALUES ($id, (SELECT coalesce(max(position), 0) + 1 FROM profiles), $name, $kind, $asset, $photo, $photoRevision, $pin, $lock, $archived, $weekday, $weekend, $preventDeletes, $revision)
            """,
            ("id", id),
            ("name", edit.Name),
            ("kind", edit.AvatarKind),
            ("asset", edit.AvatarAssetId),
            ("photo", photo),
            ("photoRevision", photo is null ? 0L : revision),
            ("pin", edit.Pin),
            ("lock", edit.AutoLock),
            ("archived", archived),
            ("preventDeletes", edit.PreventInGameDeletes),
            ("weekday", edit.Combined.Weekday),
            ("weekend", edit.Combined.Weekend),
            ("revision", revision));
        WritePolicies(db, id, edit.Games);
    }

    private static void WritePolicies(Db db, Guid id, IReadOnlyDictionary<string, GamePolicy> games)
    {
        db.Run("DELETE FROM game_policies WHERE profile_id = $id", ("id", id));
        foreach (var (gameId, policy) in games.Where(g => g.Value != GamePolicy.Default))
        {
            db.Run(
                "INSERT INTO game_policies VALUES ($id, $game, $blocked, $weekday, $weekend)",
                ("id", id),
                ("game", gameId),
                ("blocked", policy.Blocked),
                ("weekday", policy.Allowance.Weekday),
                ("weekend", policy.Allowance.Weekend));
        }
    }

    private static FamilySettings Settings(Db db) => db.Query(
        "SELECT family_pin, startup, default_profile_id FROM family WHERE id = 1",
        r => new FamilySettings(
            Db.Str(r, 0),
            Db.Enumeration(r.GetInt64(1), StartupBehavior.RememberLastPlayer),
            Db.Str(r, 2) is { } id ? Guid.Parse(id) : null))[0];

    private static List<ProfileDetails> Details(Db db)
    {
        var policies = db.Query(
            "SELECT profile_id, game_id, blocked, weekday_ms, weekend_ms FROM game_policies",
            r => (Id: Guid.Parse(r.GetString(0)), Game: r.GetString(1), Policy: new GamePolicy(r.GetBoolean(2), new WeeklyAllowance(Db.Span(r, 3), Db.Span(r, 4)))))
            .ToLookup(p => p.Id);
        return db.Query(
            """
            SELECT id, name, avatar_kind, avatar_asset, photo_revision, pin, auto_lock, archived, weekday_ms, weekend_ms, revision, prevent_deletes
            FROM profiles ORDER BY position, id
            """,
            r =>
            {
                var id = Guid.Parse(r.GetString(0));
                return new ProfileDetails(
                    id,
                    r.GetString(1),
                    new AvatarRef(Db.Enumeration(r.GetInt64(2), AvatarKind.Illustration), r.GetString(3), r.GetInt64(4)),
                    Db.Str(r, 5),
                    Db.Enumeration(r.GetInt64(6), AutoLockDelay.FiveMinutes),
                    r.GetBoolean(7),
                    new WeeklyAllowance(Db.Span(r, 8), Db.Span(r, 9)),
                    policies[id].ToDictionary(p => p.Game, p => p.Policy, StringComparer.Ordinal),
                    r.GetInt64(10))
                {
                    PreventInGameDeletes = r.GetBoolean(11),
                };
            });
    }

    private Task<AllowanceToday> ChangeExtraAsync(Guid profileId, string? gameId, Func<AllowanceToday, DailyExtra> change, CancellationToken cancellationToken) => RunAsync(
        db =>
        {
            var next = change(Allowance(db, profileId, gameId));
            SaveExtra(db, profileId, gameId ?? string.Empty, GameplayDay.Today(_time), next);
            db.Bump();
            return Allowance(db, profileId, gameId);
        },
        true,
        cancellationToken);

    private AllowanceToday Allowance(Db db, Guid profileId, string? gameId)
    {
        if (gameId is not null)
        {
            GameIds.Require(gameId);
        }

        Require((int)db.Long("SELECT count(*) FROM profiles WHERE id = $id", ("id", profileId)));
        var p = Inputs(db, profileId, gameId ?? "unused", GameplayDay.Today(_time));
        return gameId is null
            ? new AllowanceToday(p.CombinedLimit, p.CombinedUsed, p.CombinedException)
            : new AllowanceToday(p.GameLimit, p.GameUsed, p.GameException);
    }

    private static void Require(int rows)
    {
        if (rows == 0)
        {
            throw new FamilyStoreException(FamilyStoreError.Conflict, "This profile no longer exists.");
        }
    }

    private static DateTimeOffset? Instant(Microsoft.Data.Sqlite.SqliteDataReader r, int i) =>
        r.IsDBNull(i) ? null : DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(i));
}
