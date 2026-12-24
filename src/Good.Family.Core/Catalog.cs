using System.Net;
using System.Text.Json;

namespace Good.Family.Core;

public enum GameStatus
{
    Released,
    Planned,
    Retired,
}

public sealed record CatalogGame(string Id, string Name, string Description, GameStatus Status, IReadOnlyDictionary<string, Uri> Links);

public sealed record GameCatalog(int Revision, IReadOnlyList<CatalogGame> Games);

public sealed class CatalogFormatException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Strict validation of the official catalog, matching catalog/games.schema.json plus semantic rules.</summary>
public static class CatalogParser
{
    public const int SupportedVersion = 1;
    public const int MaxBytes = 512 * 1024;
    private const int MaxGames = 500;
    private static readonly string[] RootProperties = ["schemaVersion", "revision", "games"];
    private static readonly string[] GameProperties = ["id", "name", "description", "status", "links"];
    private static readonly string[] Platforms = ["ios", "android", "windows"];

    public static GameCatalog Bundled()
    {
        using var stream = typeof(CatalogParser).Assembly.GetManifestResourceStream("bundled-games.json")
            ?? throw new InvalidOperationException("The bundled catalog is missing.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return Parse(memory.ToArray());
    }

    public static GameCatalog Parse(ReadOnlyMemory<byte> utf8)
    {
        if (utf8.Length > MaxBytes)
        {
            throw new CatalogFormatException("The catalog is too large.");
        }

        if (utf8.Span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
        {
            utf8 = utf8[3..];
        }

        try
        {
            using var doc = JsonDocument.Parse(utf8, new JsonDocumentOptions { MaxDepth = 8 });
            var root = doc.RootElement;
            RequireObject(root, RootProperties, "catalog");
            if (Int(root, "schemaVersion") != SupportedVersion)
            {
                throw new CatalogFormatException("This catalog version is not supported.");
            }

            var revision = Int(root, "revision");
            if (revision < 1)
            {
                throw new CatalogFormatException("The catalog revision must be positive.");
            }

            if (!root.TryGetProperty("games", out var games) || games.ValueKind != JsonValueKind.Array
                || games.GetArrayLength() is 0 or > MaxGames)
            {
                throw new CatalogFormatException("The catalog must list between 1 and 500 games.");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<CatalogGame>();
            foreach (var game in games.EnumerateArray())
            {
                RequireObject(game, GameProperties, "game");
                var id = Text(game, "id", GameIds.MaxLength);
                if (!GameIds.IsValid(id) || !seen.Add(id))
                {
                    throw new CatalogFormatException($"Invalid or duplicate game ID '{id}'.");
                }

                var status = Text(game, "status", 20) switch
                {
                    "released" => GameStatus.Released,
                    "planned" => GameStatus.Planned,
                    "retired" => GameStatus.Retired,
                    _ => throw new CatalogFormatException($"Unknown status for '{id}'."),
                };
                result.Add(new CatalogGame(id, Text(game, "name", 100), Text(game, "description", 300), status, Links(game)));
            }

            return new GameCatalog(revision, result);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            throw new CatalogFormatException("The catalog is not valid JSON of the expected shape.", ex);
        }
    }

    private static Dictionary<string, Uri> Links(JsonElement game)
    {
        var links = new Dictionary<string, Uri>(StringComparer.Ordinal);
        if (!game.TryGetProperty("links", out var element))
        {
            return links;
        }

        RequireObject(element, Platforms, "links");
        foreach (var link in element.EnumerateObject())
        {
            if (!Uri.TryCreate(link.Value.GetString(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                throw new CatalogFormatException("Catalog links must use https.");
            }

            links[link.Name] = uri;
        }

        return links;
    }

    private static void RequireObject(JsonElement e, string[] allowed, string what)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw new CatalogFormatException($"Expected a {what} object.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in e.EnumerateObject())
        {
            if (!allowed.Contains(p.Name) || !seen.Add(p.Name))
            {
                throw new CatalogFormatException($"Unexpected or repeated property '{p.Name}' in {what}.");
            }
        }
    }

    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i)
            ? i
            : throw new CatalogFormatException($"'{name}' must be an integer.");

    private static string Text(JsonElement e, string name, int max) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { } s
        && !string.IsNullOrWhiteSpace(s) && s.Length <= max
            ? s
            : throw new CatalogFormatException($"'{name}' must be text of 1 to {max} characters.");
}

/// <summary>Optional daily refresh of the public catalog. Failure always keeps the last validated data.</summary>
public sealed class CatalogService(IFamilyAdminStore store, HttpClient http, TimeProvider time) : IDisposable
{
    public static readonly Uri Source = new("https://raw.githubusercontent.com/phillipfisher/Good.Frame/main/catalog/games.json");
    public static readonly TimeSpan Cadence = TimeSpan.FromDays(1);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>The newer of the cached and the bundled catalog. A damaged cache falls back to the bundle.</summary>
    public async Task<GameCatalog> GetAsync(CancellationToken cancellationToken = default)
    {
        var state = await store.GetCatalogStateAsync(cancellationToken).ConfigureAwait(false);
        return Current(state);
    }

    public Task<CatalogState> GetStateAsync(CancellationToken cancellationToken = default) => store.GetCatalogStateAsync(cancellationToken);

    /// <summary>Attempts a refresh at most once a day unless forced. Returns true when an attempt was made.</summary>
    public async Task<bool> RefreshAsync(bool force, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = await store.GetCatalogStateAsync(cancellationToken).ConfigureAwait(false);
            var now = time.GetUtcNow();
            if (!force && state.LastAttempt is { } last && now >= last && now - last < Cadence)
            {
                return false;
            }

            CatalogState next;
            try
            {
                next = await DownloadAsync(state, now, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or CatalogFormatException or IOException
                || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                next = state with
                {
                    LastAttempt = now,
                    LastError = ex is CatalogFormatException ? ex.Message
                        : ex is OperationCanceledException ? "The catalog download timed out."
                        : "The catalog could not be downloaded.",
                };
            }

            await store.SaveCatalogStateAsync(next, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private static GameCatalog Current(CatalogState state)
    {
        var bundled = CatalogParser.Bundled();
        if (state.Json is null)
        {
            return bundled;
        }

        try
        {
            var cached = CatalogParser.Parse(System.Text.Encoding.UTF8.GetBytes(state.Json));
            return cached.Revision >= bundled.Revision ? cached : bundled;
        }
        catch (CatalogFormatException)
        {
            return bundled;
        }
    }

    private async Task<CatalogState> DownloadAsync(CatalogState state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, Source);
        if (state is { Json: not null, ETag: not null })
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", state.ETag);
        }

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        var succeeded = state with { LastAttempt = now, LastSuccess = now, LastError = null };
        if (response.StatusCode == HttpStatusCode.NotModified)
        {
            return succeeded;
        }

        response.EnsureSuccessStatusCode();
        var bytes = await ReadBoundedAsync(response, timeout.Token).ConfigureAwait(false);
        var catalog = CatalogParser.Parse(bytes);
        if (catalog.Revision < Current(state).Revision)
        {
            throw new CatalogFormatException("The downloaded catalog is older than the current one.");
        }

        return succeeded with { Json = System.Text.Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'), ETag = response.Headers.ETag?.ToString() };
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength > CatalogParser.MaxBytes)
        {
            throw new CatalogFormatException("The catalog is too large.");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var memory = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (memory.Length + read > CatalogParser.MaxBytes)
            {
                throw new CatalogFormatException("The catalog is too large.");
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }
}

public sealed record GameRow(string Id, string Name, string Description, GameStatus? Status);

public static class CatalogRows
{
    /// <summary>Every catalog title, plus games that only exist as a stored policy, so no rule is ever hidden.</summary>
    public static IReadOnlyList<GameRow> Build(GameCatalog catalog, IEnumerable<string> policyIds) =>
    [
        .. catalog.Games.Select(g => new GameRow(g.Id, g.Name, g.Description, g.Status)),
        .. policyIds.Distinct(StringComparer.Ordinal)
            .Where(id => catalog.Games.All(g => g.Id != id))
            .Order(StringComparer.Ordinal)
            .Select(id => new GameRow(id, id, "Not in the current catalog", null)),
    ];
}
