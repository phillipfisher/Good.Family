using Microsoft.Data.Sqlite;

namespace Good.Family.Storage;

/// <summary>
/// Schema versioning. PRAGMA user_version holds the schema version. family.min_client_schema holds the oldest
/// library schema that may still use the file, so additive upgrades keep older games working.
/// Migrations are append-only: never edit a released entry.
/// </summary>
internal static class Schema
{
    public const int ApplicationId = 0x47464D4C; // "GFML"

    public static readonly IReadOnlyList<string> Migrations =
    [
        """
        CREATE TABLE family (
            id INTEGER PRIMARY KEY CHECK (id = 1),
            min_client_schema INTEGER NOT NULL,
            revision INTEGER NOT NULL,
            family_pin TEXT NULL,
            startup INTEGER NOT NULL,
            default_profile_id TEXT NULL
        ) STRICT;
        INSERT INTO family VALUES (1, 1, 1, NULL, 0, NULL);

        CREATE TABLE profiles (
            id TEXT PRIMARY KEY,
            position INTEGER NOT NULL,
            name TEXT NOT NULL,
            avatar_kind INTEGER NOT NULL,
            avatar_asset TEXT NOT NULL,
            photo BLOB NULL,
            photo_revision INTEGER NOT NULL,
            pin TEXT NULL,
            auto_lock INTEGER NOT NULL,
            archived INTEGER NOT NULL,
            weekday_ms INTEGER NULL,
            weekend_ms INTEGER NULL,
            revision INTEGER NOT NULL
        ) STRICT, WITHOUT ROWID;

        CREATE TABLE game_policies (
            profile_id TEXT NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
            game_id TEXT NOT NULL,
            blocked INTEGER NOT NULL,
            weekday_ms INTEGER NULL,
            weekend_ms INTEGER NULL,
            PRIMARY KEY (profile_id, game_id)
        ) STRICT, WITHOUT ROWID;

        CREATE TABLE deleted_profiles (id TEXT PRIMARY KEY, revision INTEGER NOT NULL) STRICT, WITHOUT ROWID;

        CREATE TABLE usage_today (
            profile_id TEXT NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
            day INTEGER NOT NULL,
            game_id TEXT NOT NULL,
            used_ms INTEGER NOT NULL,
            PRIMARY KEY (profile_id, day, game_id)
        ) STRICT, WITHOUT ROWID;

        -- game_id is '' for the combined allowance.
        CREATE TABLE extra_today (
            profile_id TEXT NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
            day INTEGER NOT NULL,
            game_id TEXT NOT NULL,
            extra_ms INTEGER NOT NULL,
            unlimited INTEGER NOT NULL,
            PRIMARY KEY (profile_id, day, game_id)
        ) STRICT, WITHOUT ROWID;

        CREATE TABLE session_receipts (
            session_id TEXT PRIMARY KEY,
            sequence INTEGER NOT NULL,
            day INTEGER NOT NULL
        ) STRICT, WITHOUT ROWID;

        CREATE TABLE catalog_cache (
            id INTEGER PRIMARY KEY CHECK (id = 1),
            json TEXT NULL,
            etag TEXT NULL,
            last_attempt INTEGER NULL,
            last_success INTEGER NULL,
            last_error TEXT NULL
        ) STRICT;
        INSERT INTO catalog_cache (id) VALUES (1);
        """,

        // Additive, so min_client_schema stays 1: games that only know version 1 keep working and ignore the setting.
        "ALTER TABLE profiles ADD COLUMN prevent_deletes INTEGER NOT NULL DEFAULT 0;",
    ];

    public static int Current => Migrations.Count;

    /// <summary>Creates or upgrades under an exclusive write lock, or explains why the file cannot be used.</summary>
    public static void Ensure(SqliteConnection connection)
    {
        if (IsReady(connection))
        {
            return;
        }

        using var tx = connection.BeginTransaction(deferred: false);
        var version = Scalar(connection, tx, "PRAGMA user_version");
        if (version < Current)
        {
            if (version == 0 && Scalar(connection, tx, "SELECT count(*) FROM sqlite_master") > 0)
            {
                throw new Core.FamilyStoreException(Core.FamilyStoreError.Damaged, "The shared file is not a Good Family store.");
            }

            for (var v = version; v < Current; v++)
            {
                Execute(connection, tx, Migrations[(int)v]);
            }

            Execute(connection, tx, $"PRAGMA application_id = {ApplicationId}; PRAGMA user_version = {Current};");
        }

        tx.Commit();
    }

    private static bool IsReady(SqliteConnection connection)
    {
        var version = Scalar(connection, null, "PRAGMA user_version");
        if (version == 0)
        {
            return false;
        }

        if (Scalar(connection, null, "PRAGMA application_id") != ApplicationId)
        {
            throw new Core.FamilyStoreException(Core.FamilyStoreError.Damaged, "The shared file is not a Good Family store.");
        }

        if (version > Current && Scalar(connection, null, "SELECT min_client_schema FROM family WHERE id = 1") > Current)
        {
            throw new Core.FamilyStoreException(Core.FamilyStoreError.TooNew, "The family data was updated by a newer app. Update this app to continue.");
        }

        return version >= Current;
    }

    private static long Scalar(SqliteConnection connection, SqliteTransaction? tx, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void Execute(SqliteConnection connection, SqliteTransaction tx, string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
