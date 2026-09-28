using System.Text.Json;

namespace FmMarketUpdater.Api.Contracts;

public sealed record DatabaseMapRequest(string? Source, long? ReviewId = null, long? DatabaseId = null);

public sealed record ExportXmlChange(long FmPlayerId, long FromClubId, long ToClubId);

public sealed record ExportXmlRequest(List<ExportXmlChange> Changes);

public sealed class ExportFromTransfersRequest
{
    public string? Source { get; init; }
    public JsonElement TeamId { get; init; }
    public JsonElement PlayerId { get; init; }
}

public sealed class SyncTransfersRequest
{
    public string? Source { get; init; }
    public JsonElement TeamId { get; init; }
    public JsonElement PlayerId { get; init; }
    public bool Force { get; init; }
}

public sealed record ExportConfirmedRequest(string? Source, string? ScopeKind, string? ScopeId);

public sealed record MatchKeyRequest(string MatchKey);

public sealed record BindMatchRequest(string MatchKey, long FmPlayerShortId, string? DisplayName);

public sealed record AssignClubsRequest(string MatchKey, long? FromClubId, long? ToClubId);

public sealed record CatalogPlayerRequest(
    long ShortId,
    string Name,
    DateOnly? BirthDate,
    string? Nationality,
    long? ClubShortId,
    string? Position);

public sealed record CatalogPlayersRequest(List<CatalogPlayerRequest>? Players);

public sealed record UpsertIdentityRequest(
    string? Source,
    string? ExternalPlayerId,
    int? ApiFootballPlayerId,
    long FmPlayerShortId,
    string? DisplayName);

public sealed record WebImportBody(string? Q, string? Query);
