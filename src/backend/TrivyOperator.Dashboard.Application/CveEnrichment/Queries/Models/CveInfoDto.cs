using TrivyOperator.Dashboard.Domain.CveEnrichment.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Application.CveEnrichment.Queries.Models;

// LastSeen - newest scan timestamp of the reports containing the CVE
// a source part is never null: when the source did not process the CVE yet (or is disabled) it has the NotProcessed status,
// no data and no FetchedAt
public sealed record CveInfoDto(
    string CveId,
    DateTime LastSeen,
    KevResultDto Kev,
    EpssResultDto Epss,
    EuvdResultDto Euvd
);

public sealed record KevResultDto(
    string Status,
    string? ErrorMessage,
    DateTime? FetchedAt,
    DateOnly? DateAdded,
    DateOnly? DueDate,
    bool? KnownRansomwareCampaignUse,
    string? RequiredAction
)
{
    public static readonly KevResultDto NotProcessed = new(
        CveInfoDtoStatuses.NotProcessed,
        null,
        null,
        null,
        null,
        null,
        null
    );
}

public sealed record EpssResultDto(
    string Status,
    string? ErrorMessage,
    DateTime? FetchedAt,
    double? Score,
    double? Percentile,
    DateOnly? Date
)
{
    public static readonly EpssResultDto NotProcessed = new(
        CveInfoDtoStatuses.NotProcessed,
        null,
        null,
        null,
        null,
        null
    );
}

public sealed record EuvdResultDto(
    string Status,
    string? ErrorMessage,
    DateTime? FetchedAt,
    string? EuvdId,
    DateTime? ExploitedSince,
    double? Epss
)
{
    public static readonly EuvdResultDto NotProcessed = new(
        CveInfoDtoStatuses.NotProcessed,
        null,
        null,
        null,
        null,
        null
    );
}

// the statuses of the domain (Ok, NotListed, Error) plus the one only the DTO knows
public static class CveInfoDtoStatuses
{
    public const string NotProcessed = "NotProcessed";
}

public static class CveInfoDtoExtensions
{
    public static CveInfoDto ToCveInfoDto(this CveInfo? info, CveId id, Timestamp lastSeen) =>
        new(
            id.Value,
            lastSeen.Value,
            info?.Kev?.ToKevResultDto() ?? KevResultDto.NotProcessed,
            info?.Epss?.ToEpssResultDto() ?? EpssResultDto.NotProcessed,
            info?.Euvd?.ToEuvdResultDto() ?? EuvdResultDto.NotProcessed
        );

    public static KevResultDto ToKevResultDto(this VulnerabilitySourceResult<KevEntry> result) =>
        new(
            result.Status.Value,
            result.ErrorMessage,
            result.FetchedAt.Value,
            result.Data?.DateAdded,
            result.Data?.DueDate,
            result.Data?.KnownRansomwareCampaignUse,
            result.Data?.RequiredAction
        );

    public static EpssResultDto ToEpssResultDto(this VulnerabilitySourceResult<EpssScore> result) =>
        new(
            result.Status.Value,
            result.ErrorMessage,
            result.FetchedAt.Value,
            result.Data?.Score,
            result.Data?.Percentile,
            result.Data?.Date
        );

    public static EuvdResultDto ToEuvdResultDto(this VulnerabilitySourceResult<EuvdEntry> result) =>
        new(
            result.Status.Value,
            result.ErrorMessage,
            result.FetchedAt.Value,
            result.Data?.EuvdId.Value,
            result.Data?.ExploitedSince?.Value,
            result.Data?.Epss
        );
}
