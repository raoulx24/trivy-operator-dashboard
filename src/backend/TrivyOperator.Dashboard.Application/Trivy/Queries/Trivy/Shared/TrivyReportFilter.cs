using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using DomainSeverities = TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared.Severities;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;

// What a report page asked for (the toolbar of the page): the reports are shown "as if" Trivy only knew these namespaces
// and severities. A report is kept when it is in one of the namespaces and has one of the severities; then, while
// mapping, the details of the other severities are dropped and their counters are sent as -1 (shown as "--"), and the
// occurrences of an image in the other namespaces are dropped (the image is not there).
// null = no filter on that dimension.
public sealed record TrivyReportFilter
{
    public static readonly TrivyReportFilter None = new(null, null);

    private TrivyReportFilter(IReadOnlySet<string>? namespaceNames, IReadOnlySet<int>? includedSeverityIds)
    {
        NamespaceNames = namespaceNames;
        IncludedSeverityIds = includedSeverityIds;
    }

    public IReadOnlySet<string>? NamespaceNames { get; }

    public IReadOnlySet<int>? IncludedSeverityIds { get; }

    public bool HasNamespaceFilter => NamespaceNames is not null;

    public bool HasSeverityFilter => IncludedSeverityIds is not null;

    // excludedSeverities: comma separated severity ids (the existing contract); an unknown id or all of them excluded
    // is an error. No namespaces (null or empty) = all of them.
    public static QueryResponse<TrivyReportFilter> Create(
        IReadOnlyCollection<string>? namespaceNames,
        string? excludedSeverities
    )
    {
        IReadOnlySet<string>? namespaces = namespaceNames is { Count: > 0, } ? namespaceNames
            .Where(static x => !string.IsNullOrWhiteSpace(x))
            .ToHashSet(StringComparer.OrdinalIgnoreCase) : null;

        if (namespaces is { Count: 0, })
        {
            namespaces = null;
        }

        if (string.IsNullOrWhiteSpace(excludedSeverities))
        {
            return new QueryResponse<TrivyReportFilter>(new TrivyReportFilter(namespaces, null), null);
        }

        HashSet<int> known = [.. Severity.RankedSeverities.Select(static x => x.Rank),];
        HashSet<int> included = [.. known,];

        foreach (string value in excludedSeverities.Split(
                     ',',
                     StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
                 ))
        {
            if (!int.TryParse(value, out int severityId) || !known.Contains(severityId))
            {
                return new QueryResponse<TrivyReportFilter>(None, $"Unknown severity: {value}");
            }

            included.Remove(severityId);
        }

        // None (no severity) is not one that can be picked: left alone with it, nothing was asked for
        if (!included.Any(static id => id != DomainSeverities.None.Rank))
        {
            return new QueryResponse<TrivyReportFilter>(None, "At least one Severity must be selected");
        }

        return new QueryResponse<TrivyReportFilter>(
            new TrivyReportFilter(namespaces, included.Count == known.Count ? null : included),
            null
        );
    }

    public bool IncludesSeverity(int severityId) =>
        IncludedSeverityIds is null || IncludedSeverityIds.Contains(severityId);

    public bool IncludesNamespace(string namespaceName) =>
        NamespaceNames is null || NamespaceNames.Contains(namespaceName);

    // the counter of a severity as sent: -1 ("--") when the severity is filtered out
    public int Count(int severityId, int count) => IncludesSeverity(severityId) ? count : -1;
}
