using System.Globalization;
using Good.Family.Core;
using Microsoft.Data.Sqlite;

namespace Good.Family.Storage;

/// <summary>One short-lived connection and transaction.</summary>
internal sealed class Db(SqliteConnection connection, SqliteTransaction transaction)
{
    public int Run(string sql, params (string Name, object? Value)[] args)
    {
        using var command = Command(sql, args);
        return command.ExecuteNonQuery();
    }

    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] args)
    {
        using var command = Command(sql, args);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    public long Long(string sql, params (string Name, object? Value)[] args)
    {
        using var command = Command(sql, args);
        var value = command.ExecuteScalar();
        return value is null or DBNull ? 0 : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    public string? Text(string sql, params (string Name, object? Value)[] args)
    {
        using var command = Command(sql, args);
        return command.ExecuteScalar() as string;
    }

    public byte[]? Blob(string sql, params (string Name, object? Value)[] args)
    {
        using var command = Command(sql, args);
        return command.ExecuteScalar() as byte[];
    }

    /// <summary>Advances the family revision that clients use to notice changes.</summary>
    public long Bump() => Long("UPDATE family SET revision = revision + 1 WHERE id = 1 RETURNING revision");

    private SqliteCommand Command(string sql, (string Name, object? Value)[] args)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in args)
        {
            command.Parameters.AddWithValue("$" + name, value switch
            {
                null => DBNull.Value,
                Guid g => Key(g),
                TimeSpan t => (long)t.TotalMilliseconds,
                DateOnly d => (long)d.DayNumber,
                bool b => b ? 1L : 0L,
                Enum e => Convert.ToInt64(e, CultureInfo.InvariantCulture),
                _ => value,
            });
        }

        return command;
    }

    public static string Key(Guid id) => id.ToString("D");

    public static TimeSpan? Span(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : TimeSpan.FromMilliseconds(r.GetInt64(i));

    public static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    /// <summary>Undefined values written by a newer version fall back to a safe default instead of failing.</summary>
    public static T Enumeration<T>(long value, T fallback)
        where T : struct, Enum
    {
        var candidate = (T)Enum.ToObject(typeof(T), value);
        return Enum.IsDefined(candidate) ? candidate : fallback;
    }

    public static FamilyStoreException Translate(SqliteException ex) => ex.SqliteErrorCode switch
    {
        5 or 6 => new(FamilyStoreError.Transient, "The family data is busy. Try again.", ex),
        11 or 26 => new(FamilyStoreError.Damaged, "The family data is damaged. Nothing was changed.", ex),
        3 or 8 or 14 or 23 => new(FamilyStoreError.AccessDenied, "This app cannot open the shared family data.", ex),
        10 or 13 => new(FamilyStoreError.StorageFailure, "The family data could not be saved. Check free storage space.", ex),
        1 => new(FamilyStoreError.Damaged, "The family data has an unexpected structure. Nothing was changed.", ex),
        _ => new(FamilyStoreError.StorageFailure, "The family data could not be used.", ex),
    };
}
