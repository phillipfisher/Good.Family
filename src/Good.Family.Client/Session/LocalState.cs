using System.Text.Json;
using System.Text.Json.Serialization;
using Good.Family.Core;

namespace Good.Family.Client;

/// <summary>Game-private memory: last player and the local Player identity. Never shared with other games.</summary>
internal sealed record LocalState(Guid? LastProfileId = null, Guid? StandaloneId = null);

[JsonSerializable(typeof(LocalState))]
internal sealed partial class LocalStateJson : JsonSerializerContext;

internal sealed class LocalStateFile(string path)
{
    public LocalState Load()
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize(File.ReadAllBytes(path), LocalStateJson.Default.LocalState) ?? new LocalState()
                : new LocalState();
        }
        catch (JsonException ex)
        {
            // Guessing a new local Player ID here could detach an Android standalone save, so this is an error.
            throw new FamilyStoreException(FamilyStoreError.Damaged, "This game's player settings are damaged.", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new FamilyStoreException(FamilyStoreError.StorageFailure, "This game's player settings could not be read.", ex);
        }
    }

    public void Save(LocalState state)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            var temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, state, LocalStateJson.Default.LocalState);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new FamilyStoreException(FamilyStoreError.StorageFailure, "This game's player settings could not be saved.", ex);
        }
    }
}

/// <summary>Fixed five-second delay after a wrong PIN. It belongs to the client, so leaving the screen does not reset it.</summary>
internal sealed class PinThrottle(TimeProvider time)
{
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(5);
    private readonly Dictionary<string, long> _failures = [];

    public TimeSpan Remaining(string key)
    {
        if (!_failures.TryGetValue(key, out var stamp))
        {
            return TimeSpan.Zero;
        }

        var left = Delay - time.GetElapsedTime(stamp);
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    public void Fail(string key) => _failures[key] = time.GetTimestamp();

    public void Succeed(string key) => _failures.Remove(key);
}

/// <summary>Measures foreground time and turns it into idempotent checkpoints.</summary>
internal sealed class UsageMeter(TimeProvider time, Guid profileId, string gameId)
{
    private readonly Guid _session = Guid.NewGuid();
    private readonly List<UsageSlice> _unsent = [];
    private UsageCheckpoint? _inFlight;
    private long _sequence;
    private long? _runningSince;

    public Guid ProfileId => profileId;

    public bool Running => _runningSince is not null;

    public void Start() => _runningSince ??= time.GetTimestamp();

    public void Stop()
    {
        Collect();
        _runningSince = null;
    }

    /// <summary>A checkpoint that is resent unchanged until <see cref="Confirm"/>, so nothing is lost or counted twice.</summary>
    public UsageCheckpoint Next()
    {
        Collect();
        if (_inFlight is null)
        {
            _inFlight = new UsageCheckpoint(_session, ++_sequence, profileId, gameId, [.. _unsent]);
            _unsent.Clear();
        }

        return _inFlight;
    }

    public void Confirm() => _inFlight = null;

    public bool HasUnsent => _inFlight is not null || _unsent.Count > 0;

    private void Collect()
    {
        if (_runningSince is not { } since)
        {
            return;
        }

        // Monotonic duration; the wall clock only decides which gameplay day it belongs to.
        var now = time.GetTimestamp();
        foreach (var slice in GameplayDay.Split(time.GetUtcNow(), time.GetElapsedTime(since, now), time.LocalTimeZone))
        {
            var i = _unsent.FindIndex(s => s.Day == slice.Day);
            if (i >= 0)
            {
                _unsent[i] = slice with { Duration = slice.Duration + _unsent[i].Duration };
            }
            else
            {
                _unsent.Add(slice);
            }
        }

        _runningSince = now;
    }
}
