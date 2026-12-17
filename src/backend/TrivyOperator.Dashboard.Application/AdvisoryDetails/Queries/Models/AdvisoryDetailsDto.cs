using TrivyOperator.Dashboard.Application.CveDetails.Queries.Models;
using TrivyOperator.Dashboard.Domain.AdvisoryDetails.Entities;
using TrivyOperator.Dashboard.Domain.CveDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Models;

// Status - Ok or Error (ErrorMessage says why, and when to retry if rate limited)
// (unknown to the provider is not a dto - see AdvisoryDetailsLookupOutcomes.NotListed)
// FetchedAt - when the provider was asked (a cached Ok keeps its original time)
// Aliases - the same vulnerability under other ids
// Upstream - the ids the advisory is based on (e.g. the CVEs of a USN)
// SeverityId - only when the source states a severity for the advisory
// the data fields are null unless Status is Ok
public sealed record AdvisoryDetailsDto(
    string Id,
    string Status,
    string? ErrorMessage,
    DateTime FetchedAt,
    string? Summary,
    string? Description,
    DateTime? Published,
    DateTime? LastModified,
    DateTime? Withdrawn,
    IReadOnlyList<string>? Aliases,
    IReadOnlyList<string>? Upstream,
    int? SeverityId,
    IReadOnlyList<AdvisoryDetailsSeverityDto>? Severities,
    IReadOnlyList<string>? Weaknesses,
    IReadOnlyList<CveDetailsReferenceDto>? References
);

// Type - CVSS_V2, CVSS_V3, CVSS_V4, Ubuntu...; Vector - the vector string (no score), or the value for the other types
public sealed record AdvisoryDetailsSeverityDto(string Type, string Vector);

public static class AdvisoryDetailsDtoExtensions
{
    public static AdvisoryDetailsDto ToAdvisoryDetailsDto(
        this VulnerabilitySourceResult<AdvisoryDetailsInfo> result,
        VulnerabilityId id
    )
    {
        AdvisoryDetailsInfo? info = result.Data;

        return new AdvisoryDetailsDto(
            id.Value,
            result.Status.Value,
            result.ErrorMessage,
            result.FetchedAt.Value,
            info?.Summary,
            info?.Description,
            info?.Published?.Value,
            info?.LastModified?.Value,
            info?.Withdrawn?.Value,
            info?.Aliases,
            info?.Upstream,
            info?.Severity?.Rank,
            info is null ? null
                : [.. info.Severities.Select(static x => new AdvisoryDetailsSeverityDto(x.Type, x.Vector)),],
            info?.Weaknesses,
            info is null ? null : [.. info.References.Select(static x => x.ToReferenceDto()),]
        );
    }

    private static CveDetailsReferenceDto ToReferenceDto(this CveDetailsReference reference) =>
        new(reference.Url.InitialValue, reference.Tags);
}
