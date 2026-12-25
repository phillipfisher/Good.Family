using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Good.Family.Core;

public sealed record BackupProfile(
    Guid Id,
    string Name,
    AvatarKind AvatarKind,
    string AvatarAssetId,
    string? Pin,
    AutoLockDelay AutoLock,
    bool Archived,
    WeeklyAllowance Combined,
    IReadOnlyDictionary<string, GamePolicy> Games)
{
    [JsonIgnore]
    public byte[]? Photo { get; init; }

    public bool HasPhoto { get; init; }

    /// <summary>Added after version 1 shipped. Older backups lack it and mean off; older apps ignore it.</summary>
    public bool PreventInGameDeletes { get; init; }
}

/// <summary>Identity and policy only. There is no usage, extension, session or game data in a backup.</summary>
public sealed record FamilyBackup(string? FamilyPin, StartupBehavior Startup, Guid? DefaultProfileId, IReadOnlyList<BackupProfile> Profiles);

public sealed record BackupEntry(string Path, long Length, string Sha256);

public sealed record BackupManifest(string Format, int Version, DateTimeOffset CreatedUtc, IReadOnlyList<BackupEntry> Entries);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    WriteIndented = true,
    AllowDuplicateProperties = false,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = false)]
[JsonSerializable(typeof(BackupManifest))]
[JsonSerializable(typeof(FamilyBackup))]
internal sealed partial class BackupJson : JsonSerializerContext;

public sealed class BackupFormatException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// .goodfamilybackup files: ZIP with manifest.json, family.json and photos/{guid}.
/// Checksums detect damage only. The content is intentionally readable and is not protected.
/// </summary>
public static class BackupFile
{
    public const string Extension = ".goodfamilybackup";
    public const string FormatName = "good-family-backup";
    public const int Version = 1;
    public const long MaxFileBytes = 256L * 1024 * 1024;
    public const int MaxProfiles = 1000;
    private const int MaxManifestBytes = 1024 * 1024;
    private const int MaxFamilyBytes = 16 * 1024 * 1024;
    private const string ManifestName = "manifest.json";
    private const string FamilyName = "family.json";

    public static async Task WriteAsync(FamilyBackup backup, Stream destination, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var profiles = backup.Profiles.Select(p => p with { HasPhoto = p.Photo is not null }).ToList();
        var files = new List<(string Path, byte[] Bytes)>
        {
            (FamilyName, JsonSerializer.SerializeToUtf8Bytes(backup with { Profiles = profiles }, BackupJson.Default.FamilyBackup)),
        };
        files.AddRange(profiles.Where(p => p.Photo is not null).Select(p => (PhotoPath(p.Id), p.Photo!)));

        var manifest = new BackupManifest(FormatName, Version, now.ToUniversalTime(),
            [.. files.Select(f => new BackupEntry(f.Path, f.Bytes.Length, Convert.ToHexStringLower(SHA256.HashData(f.Bytes))))]);

        using var zip = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        await AddAsync(zip, ManifestName, JsonSerializer.SerializeToUtf8Bytes(manifest, BackupJson.Default.BackupManifest), cancellationToken).ConfigureAwait(false);
        foreach (var (path, bytes) in files)
        {
            await AddAsync(zip, path, bytes, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Reads and fully validates a backup without touching any stored data.</summary>
    public static async Task<FamilyBackup> ReadAsync(Stream source, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!source.CanSeek)
            {
                throw new ArgumentException("A seekable stream is required.", nameof(source));
            }

            if (source.Length > MaxFileBytes)
            {
                throw new BackupFormatException("This backup is too large.");
            }

            using var zip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > MaxProfiles + 2)
            {
                throw new BackupFormatException("This backup contains too many files.");
            }

            var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            foreach (var entry in zip.Entries)
            {
                if (!IsSafePath(entry.FullName) || !entries.TryAdd(entry.FullName, entry))
                {
                    throw new BackupFormatException("This backup contains an unexpected or repeated file.");
                }
            }

            var manifestBytes = await ReadEntryAsync(entries, ManifestName, MaxManifestBytes, cancellationToken).ConfigureAwait(false);
            CheckVersion(manifestBytes);
            var manifest = JsonSerializer.Deserialize(manifestBytes, BackupJson.Default.BackupManifest)
                ?? throw new BackupFormatException("The backup manifest is empty.");

            var listed = manifest.Entries.Select(e => e.Path).ToHashSet(StringComparer.Ordinal);
            if (listed.Count != manifest.Entries.Count || !listed.SetEquals(entries.Keys.Where(k => k != ManifestName)))
            {
                throw new BackupFormatException("The backup contents do not match its manifest.");
            }

            var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var item in manifest.Entries)
            {
                var limit = item.Path == FamilyName ? MaxFamilyBytes : PhotoRules.MaxBytes;
                var bytes = await ReadEntryAsync(entries, item.Path, limit, cancellationToken).ConfigureAwait(false);
                if (bytes.Length != item.Length || !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), item.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new BackupFormatException("The backup is damaged.");
                }

                contents[item.Path] = bytes;
            }

            if (!contents.TryGetValue(FamilyName, out var family))
            {
                throw new BackupFormatException("The backup has no family data.");
            }

            var backup = JsonSerializer.Deserialize(family, BackupJson.Default.FamilyBackup)
                ?? throw new BackupFormatException("The backup has no family data.");
            return Validate(backup, contents);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or NotSupportedException or EndOfStreamException)
        {
            throw new BackupFormatException("This file is not a valid Good Family backup.", ex);
        }
    }

    private static void CheckVersion(byte[] manifest)
    {
        // Read format and version first so that a future layout produces an actionable message.
        using var doc = JsonDocument.Parse(manifest);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String || format.GetString() != FormatName
            || !root.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version) || version < 1)
        {
            throw new BackupFormatException("This file is not a Good Family backup.");
        }

        if (version > Version)
        {
            throw new BackupFormatException("This backup was made by a newer version. Update Good Family, then try again.");
        }
    }

    private static FamilyBackup Validate(FamilyBackup backup, Dictionary<string, byte[]> contents)
    {
        if (backup.Profiles is null || backup.Profiles.Count > MaxProfiles || !Enum.IsDefined(backup.Startup) || !PinRules.IsValid(backup.FamilyPin))
        {
            throw new BackupFormatException("The family settings in this backup are not valid.");
        }

        var ids = new HashSet<Guid>();
        var usedPhotos = new HashSet<string>(StringComparer.Ordinal) { FamilyName };
        var profiles = new List<BackupProfile>();
        foreach (var p in backup.Profiles)
        {
            if (p is null || p.Id == Guid.Empty || !ids.Add(p.Id))
            {
                throw new BackupFormatException("The backup contains a missing or repeated profile ID.");
            }

            byte[]? photo = null;
            if (p.HasPhoto)
            {
                if (!contents.TryGetValue(PhotoPath(p.Id), out photo) || !PhotoRules.IsAcceptable(photo))
                {
                    throw new BackupFormatException("A profile photo in this backup is missing or not valid.");
                }

                usedPhotos.Add(PhotoPath(p.Id));
            }

            profiles.Add(ValidateProfile(p) with { Photo = photo });
        }

        if (!usedPhotos.SetEquals(contents.Keys))
        {
            throw new BackupFormatException("The backup contains a photo that belongs to no profile.");
        }

        if (backup.DefaultProfileId is { } d && !ids.Contains(d))
        {
            throw new BackupFormatException("The backup refers to a profile that it does not contain.");
        }

        return backup with { FamilyPin = PinRules.Normalize(backup.FamilyPin), Profiles = profiles };
    }

    private static BackupProfile ValidateProfile(BackupProfile p)
    {
        try
        {
            if (!Enum.IsDefined(p.AvatarKind) || !Enum.IsDefined(p.AutoLock) || !AvatarCatalog.IsWellFormed(p.AvatarAssetId)
                || p.Combined is null || p.Games is null || p.Games.Any(g => !GameIds.IsValid(g.Key) || g.Value?.Allowance is null))
            {
                throw new BackupFormatException("A profile in this backup is not valid.");
            }

            ProfileRules.RequireAllowance(p.Combined.Weekday);
            ProfileRules.RequireAllowance(p.Combined.Weekend);
            foreach (var game in p.Games.Values)
            {
                ProfileRules.RequireAllowance(game.Allowance.Weekday);
                ProfileRules.RequireAllowance(game.Allowance.Weekend);
            }

            return p with { Name = ProfileRules.NormalizeName(p.Name), Pin = PinRules.Normalize(p.Pin) };
        }
        catch (ArgumentException ex)
        {
            throw new BackupFormatException("A profile in this backup is not valid.", ex);
        }
    }

    private static string PhotoPath(Guid id) => $"photos/{id:D}";

    private static bool IsSafePath(string path) =>
        path is ManifestName or FamilyName
        || (path.StartsWith("photos/", StringComparison.Ordinal)
            && Guid.TryParseExact(path["photos/".Length..], "D", out var id)
            && path == PhotoPath(id));

    private static async Task AddAsync(ZipArchive zip, string path, byte[] bytes, CancellationToken cancellationToken)
    {
        await using var stream = await zip.CreateEntry(path, CompressionLevel.Optimal).OpenAsync(cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReadEntryAsync(Dictionary<string, ZipArchiveEntry> entries, string path, int limit, CancellationToken cancellationToken)
    {
        if (!entries.TryGetValue(path, out var entry))
        {
            throw new BackupFormatException("The backup is incomplete.");
        }

        // The declared length is untrusted, so the bound is enforced on the bytes actually produced.
        await using var stream = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
        using var memory = new MemoryStream();
        var buffer = new byte[32 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (memory.Length + read > limit)
            {
                throw new BackupFormatException("The backup contains a file that is too large.");
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }
}
