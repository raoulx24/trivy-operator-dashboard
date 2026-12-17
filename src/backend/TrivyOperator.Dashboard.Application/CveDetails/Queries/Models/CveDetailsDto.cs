using TrivyOperator.Dashboard.Domain.CveDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Application.CveDetails.Queries.Models;

// Status - Ok or Error (ErrorMessage says why, and when to retry if rate limited)
// (unknown to the provider is not a dto - see CveDetailsLookupOutcomes.NotListed)
// FetchedAt - when the provider was asked (a cached Ok keeps its original time)
// the data fields are null unless Status is Ok
public sealed record CveDetailsDto(
    string CveId,
    string Status,
    string? ErrorMessage,
    DateTime FetchedAt,
    string? Description,
    DateTime? Published,
    DateTime? LastModified,
    IReadOnlyList<CveDetailsCvssDto>? Cvss,
    IReadOnlyList<string>? Weaknesses,
    IReadOnlyList<CveDetailsReferenceDto>? References
);

// Source - who scored it: nvd@nist.gov, a CNA or an ADP
public sealed record CveDetailsCvssDto(
    string Version,
    string Source,
    decimal BaseScore,
    int SeverityId,
    string VectorString
);

public sealed record CveDetailsReferenceDto(string Url, IReadOnlyList<string> Tags);

public static class CveDetailsDtoExtensions
{
    public static CveDetailsDto ToCveDetailsDto(this VulnerabilitySourceResult<CveDetailsInfo> result, CveId id)
    {
        CveDetailsInfo? info = result.Data;

        return new CveDetailsDto(
            id.Value,
            result.Status.Value,
            result.ErrorMessage,
            result.FetchedAt.Value,
            info?.Description,
            info?.Published?.Value,
            info?.LastModified?.Value,
            info is null ? null : [.. info.Cvss.Select(static x => x.ToCveDetailsCvssDto()),],
            info?.Weaknesses,
            info is null ? null : [.. info.References.Select(static x => x.ToCveDetailsReferenceDto()),]
        );
    }

    private static CveDetailsCvssDto ToCveDetailsCvssDto(this CveDetailsCvss cvss) =>
        new(cvss.Version, cvss.Source, cvss.BaseScore, cvss.Severity.Rank, cvss.VectorString);

    private static CveDetailsReferenceDto ToCveDetailsReferenceDto(this CveDetailsReference reference) =>
        new(reference.Url.InitialValue, reference.Tags);
}
