using System.Text.Json;
using TrivyOperator.Dashboard.Domain.AdvisoryDetails.Entities;
using TrivyOperator.Dashboard.Domain.CveDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.Osv.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Osv.Mappers;

public static class OsvMapper
{
    private const string SeverityMember = "severity";
    private const string CweIdsMember = "cwe_ids";

    // null when the response is not the record of the requested id
    public static AdvisoryDetailsInfo? ToDomain(this OsvVulnerabilityResponse response, VulnerabilityId id)
    {
        if (new VulnerabilityId(response.Id ?? string.Empty) != id)
        {
            return null;
        }

        return new AdvisoryDetailsInfo(
            id,
            response.Summary?.Trim() ?? string.Empty,
            response.Details?.Trim() ?? string.Empty,
            response.Published is { } published ? new Timestamp(published) : null,
            response.Modified is { } modified ? new Timestamp(modified) : null,
            response.Withdrawn is { } withdrawn ? new Timestamp(withdrawn) : null,
            response.Aliases.ToIds(),
            response.Upstream.ToIds(),
            response.DatabaseSpecific.ToSeverity(),
            [
                .. (response.Severity ?? []).Where(static x => !string.IsNullOrWhiteSpace(x.Score))
                .Select(static x => new AdvisoryDetailsSeverity(x.Type?.Trim() ?? string.Empty, x.Score!.Trim())),
            ],
            response.DatabaseSpecific.ToWeaknesses(),
            response.References.ToReferences()
        );
    }

    private static IReadOnlyList<string> ToIds(this string[]? ids) =>
    [
        .. (ids ?? []).Select(static x => x.Trim())
        .Where(static x => x.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    // the severity the source states for the advisory (GHSA: LOW, MODERATE, HIGH, CRITICAL); anything else is not known
    // here, so none - not Unknown, which would read as a statement of the source
    private static Severity? ToSeverity(this JsonElement? databaseSpecific) =>
        databaseSpecific.GetString(SeverityMember)?.Trim().ToUpperInvariant() switch
        {
            "CRITICAL" => Severities.Critical,
            "HIGH" => Severities.High,
            "MODERATE" or "MEDIUM" => Severities.Medium,
            "LOW" => Severities.Low,
            _ => null,
        };

    // distinct CWE ids (GHSA: cwe_ids)
    private static IReadOnlyList<string> ToWeaknesses(this JsonElement? databaseSpecific)
    {
        if (databaseSpecific is not { ValueKind: JsonValueKind.Object, } element ||
            !element.TryGetProperty(CweIdsMember, out JsonElement cweIds) ||
            cweIds.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return
        [
            .. cweIds.EnumerateArray()
                .Where(static x => x.ValueKind == JsonValueKind.String)
                .Select(static x => x.GetString()?.Trim())
                .OfType<string>()
                .Where(static x => x.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    // the same url may be listed more than once (with other types) - one entry, with all the types as tags
    private static IReadOnlyList<CveDetailsReference> ToReferences(this OsvReference[]? references) =>
    [
        .. (references ?? []).Where(static x => !string.IsNullOrWhiteSpace(x.Url))
        .GroupBy(static x => x.Url!.Trim(), StringComparer.OrdinalIgnoreCase)
        .Select(static g => new CveDetailsReference(
                new ResourceUrl(g.Key),
                [
                    .. g.Select(static x => x.Type?.Trim())
                        .OfType<string>()
                        .Where(static x => x.Length > 0)
                        .Distinct(StringComparer.OrdinalIgnoreCase),
                ]
            )
        ),
    ];

    private static string? GetString(this JsonElement? element, string member) =>
        element is { ValueKind: JsonValueKind.Object, } value &&
        value.TryGetProperty(member, out JsonElement property) &&
        property.ValueKind == JsonValueKind.String
            ? property.GetString() : null;
}
