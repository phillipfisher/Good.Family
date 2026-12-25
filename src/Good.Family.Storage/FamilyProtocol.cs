using System.Text.Json;
using System.Text.Json.Serialization;
using Good.Family.Core;

namespace Good.Family.Storage;

/// <summary>
/// Versioned request/response protocol between games and the Android provider in the Good Family app.
/// Only the client operations are reachable; there is no administrative method in the protocol.
/// </summary>
public static class FamilyProtocol
{
    public const int Version = 1;
    public const string Snapshot = "snapshot";
    public const string EnsureDefault = "ensure-default";
    public const string Status = "status";
    public const string Photo = "photo";
    public const string VerifyPin = "verify-pin";
    public const string Usage = "usage";

    /// <summary>Unknown to a Good Family from before Prevent In-Game Deletes, which also never reports the setting.</summary>
    public const string VerifyFamilyPin = "verify-family-pin";
    public const string Grant = "grant";
}

public sealed record FamilyRequest(
    int Version,
    string? GameId = null,
    Guid ProfileId = default,
    string? Pin = null,
    TimeGrant? Grant = null,
    UsageCheckpoint? Usage = null);

public sealed record FamilyResponse
{
    public FamilyStoreError? Error { get; init; }

    public string? Message { get; init; }

    public FamilySnapshot? Snapshot { get; init; }

    public ProfileStatus Status { get; init; }

    public byte[]? Photo { get; init; }

    public bool Verified { get; init; }

    public ProfileSummary? Profile { get; init; }

    public GrantResult? Grant { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(FamilyRequest))]
[JsonSerializable(typeof(FamilyResponse))]
internal sealed partial class ProtocolJson : JsonSerializerContext;

/// <summary>Provider side: runs one request against the authoritative store and never throws across the process boundary.</summary>
public sealed class FamilyProtocolServer(IFamilyClientStore store)
{
    public async Task<string> HandleAsync(string method, string? json)
    {
        FamilyResponse response;
        try
        {
            var request = JsonSerializer.Deserialize(json ?? string.Empty, ProtocolJson.Default.FamilyRequest)
                ?? throw new JsonException();
            response = request.Version > FamilyProtocol.Version
                ? new FamilyResponse { Error = FamilyStoreError.TooNew, Message = "Update Good Family to use it with this game." }
                : await RunAsync(method, request).ConfigureAwait(false);
        }
        catch (FamilyStoreException ex)
        {
            response = new FamilyResponse { Error = ex.Error, Message = ex.Message };
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException)
        {
            response = new FamilyResponse { Error = FamilyStoreError.InvalidRequest, Message = "The request was not valid." };
        }

        return JsonSerializer.Serialize(response, ProtocolJson.Default.FamilyResponse);
    }

    private async Task<FamilyResponse> RunAsync(string method, FamilyRequest r)
    {
        switch (method)
        {
            case FamilyProtocol.Snapshot:
                return new FamilyResponse { Snapshot = await store.GetSnapshotAsync(r.GameId!).ConfigureAwait(false) };
            case FamilyProtocol.EnsureDefault:
                return new FamilyResponse { Snapshot = await store.EnsureDefaultProfileAsync(r.GameId!).ConfigureAwait(false) };
            case FamilyProtocol.Status:
                return new FamilyResponse { Status = await store.GetProfileStatusAsync(r.ProfileId).ConfigureAwait(false) };
            case FamilyProtocol.Photo:
                return new FamilyResponse { Photo = await store.GetPhotoAsync(r.ProfileId).ConfigureAwait(false) };
            case FamilyProtocol.VerifyPin:
                return new FamilyResponse { Verified = await store.VerifyProfilePinAsync(r.ProfileId, r.Pin ?? string.Empty).ConfigureAwait(false) };
            case FamilyProtocol.VerifyFamilyPin:
                return new FamilyResponse { Verified = await store.VerifyFamilyPinAsync(r.Pin ?? string.Empty).ConfigureAwait(false) };
            case FamilyProtocol.Usage when r.Usage is not null:
                return new FamilyResponse { Profile = await store.RecordUsageAsync(r.Usage).ConfigureAwait(false) };
            case FamilyProtocol.Grant when r.Grant is not null:
                return new FamilyResponse { Grant = await store.GrantWithFamilyPinAsync(r.ProfileId, r.GameId!, r.Pin ?? string.Empty, r.Grant).ConfigureAwait(false) };
            default:
                throw new NotSupportedException();
        }
    }
}

/// <summary>Game side of the protocol. The transport throws <see cref="FamilyStoreException"/> for its own failures.</summary>
public sealed class FamilyProtocolClient(Func<string, string, CancellationToken, Task<string?>> transport) : IFamilyClientStore
{
    public async Task<FamilySnapshot> GetSnapshotAsync(string gameId, CancellationToken cancellationToken = default) =>
        Require((await SendAsync(FamilyProtocol.Snapshot, new(FamilyProtocol.Version, gameId), cancellationToken).ConfigureAwait(false)).Snapshot);

    public async Task<FamilySnapshot> EnsureDefaultProfileAsync(string gameId, CancellationToken cancellationToken = default) =>
        Require((await SendAsync(FamilyProtocol.EnsureDefault, new(FamilyProtocol.Version, gameId), cancellationToken).ConfigureAwait(false)).Snapshot);

    public async Task<ProfileStatus> GetProfileStatusAsync(Guid profileId, CancellationToken cancellationToken = default) =>
        (await SendAsync(FamilyProtocol.Status, new(FamilyProtocol.Version, ProfileId: profileId), cancellationToken).ConfigureAwait(false)).Status;

    public async Task<byte[]?> GetPhotoAsync(Guid profileId, CancellationToken cancellationToken = default) =>
        (await SendAsync(FamilyProtocol.Photo, new(FamilyProtocol.Version, ProfileId: profileId), cancellationToken).ConfigureAwait(false)).Photo;

    public async Task<bool> VerifyProfilePinAsync(Guid profileId, string pin, CancellationToken cancellationToken = default) =>
        (await SendAsync(FamilyProtocol.VerifyPin, new(FamilyProtocol.Version, ProfileId: profileId, Pin: pin), cancellationToken).ConfigureAwait(false)).Verified;

    public async Task<bool> VerifyFamilyPinAsync(string pin, CancellationToken cancellationToken = default) =>
        (await SendAsync(FamilyProtocol.VerifyFamilyPin, new(FamilyProtocol.Version, Pin: pin), cancellationToken).ConfigureAwait(false)).Verified;

    public async Task<ProfileSummary?> RecordUsageAsync(UsageCheckpoint checkpoint, CancellationToken cancellationToken = default) =>
        (await SendAsync(FamilyProtocol.Usage, new(FamilyProtocol.Version, Usage: checkpoint), cancellationToken).ConfigureAwait(false)).Profile;

    public async Task<GrantResult> GrantWithFamilyPinAsync(Guid profileId, string gameId, string familyPin, TimeGrant grant, CancellationToken cancellationToken = default) =>
        Require((await SendAsync(FamilyProtocol.Grant, new(FamilyProtocol.Version, gameId, profileId, familyPin, grant), cancellationToken).ConfigureAwait(false)).Grant);

    private static T Require<T>(T? value)
        where T : class => value ?? throw new FamilyStoreException(FamilyStoreError.Transient, "Good Family returned an incomplete answer.");

    private async Task<FamilyResponse> SendAsync(string method, FamilyRequest request, CancellationToken cancellationToken)
    {
        var json = await transport(method, JsonSerializer.Serialize(request, ProtocolJson.Default.FamilyRequest), cancellationToken).ConfigureAwait(false);
        FamilyResponse? response;
        try
        {
            response = JsonSerializer.Deserialize(json ?? "null", ProtocolJson.Default.FamilyResponse);
        }
        catch (JsonException ex)
        {
            throw new FamilyStoreException(FamilyStoreError.Transient, "Good Family returned an unreadable answer.", ex);
        }

        return response switch
        {
            null => throw new FamilyStoreException(FamilyStoreError.Transient, "Good Family did not answer."),
            { Error: { } error } => throw new FamilyStoreException(error, response.Message ?? "Good Family could not complete the request."),
            _ => response,
        };
    }
}
