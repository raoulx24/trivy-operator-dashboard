using System.Diagnostics.Metrics;
using TrivyOperator.Dashboard.Application.Metrics;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.History.FixedVersionHistory.Metrics;

// the metrics of the fixed version history, per (vulnerability id, package) as the home page counts them; the history
// is global (not per image), so there is no namespace
// - new pairs: a pair first seen after the history started recording (the home page's new vulnerabilities)
// - new fixes: a pair whose fix appeared, from no fix to a fix (the home page's new fixes)
// resource_kind: the kind of the report that brought the pair; severity: of the pair in that report
public sealed class FixedVersionHistoryMetrics
{
    private readonly Counter<long> newPairsCounter;
    private readonly Counter<long> newFixesCounter;

    public FixedVersionHistoryMetrics(MetricsMeter metricsMeter)
    {
        newPairsCounter = metricsMeter.Meter.CreateCounter<long>(
            $"{metricsMeter.Prefix}.history.new_pairs.count",
            "pairs",
            "Counts the (vulnerability id, package) pairs first seen, by severity."
        );

        newFixesCounter = metricsMeter.Meter.CreateCounter<long>(
            $"{metricsMeter.Prefix}.history.new_fixes.count",
            "pairs",
            "Counts the (vulnerability id, package) pairs whose fix appeared, by severity."
        );
    }

    public void RecordNewPairs(IEnumerable<Severity> severities, string resourceKind) =>
        Record(newPairsCounter, severities, resourceKind);

    public void RecordNewFixes(IEnumerable<Severity> severities, string resourceKind) =>
        Record(newFixesCounter, severities, resourceKind);

    private static void Record(Counter<long> counter, IEnumerable<Severity> severities, string resourceKind)
    {
        foreach (IGrouping<Severity, Severity> group in severities.GroupBy(static x => x))
        {
            counter.Add(
                group.Count(),
                new KeyValuePair<string, object?>("resource_kind", resourceKind),
                new KeyValuePair<string, object?>("severity", group.Key.Value.ToLowerInvariant())
            );
        }
    }
}
