using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Entities;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Hashes;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.ValueObjects;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Testing;

// history snapshots of one image (TestReports.ImageDigest)
public static class TestSnapshots
{
    // days relative to TestReports.Moment; negative: before it
    public static Timestamp Day(double days) => new(TestReports.Moment.Value.AddDays(days));

    public static Snapshot Snapshot(Timestamp moment, params IReadOnlyList<Vulnerability> vulnerabilities) => new(
        new SnapshotKey(TestReports.ImageDigest, vulnerabilities.ToCveHash()),
        vulnerabilities,
        Metadata(vulnerabilities),
        moment
    );

    // a stored snapshot told apart by its hash only, for the rules that look just at the moments
    public static SnapshotIndexEntry Entry(string cvesHash, Timestamp lastSeenAt) => new(
        new SnapshotKey(TestReports.ImageDigest, new CvesHash(cvesHash)),
        Metadata([]),
        lastSeenAt,
        lastSeenAt
    );

    private static HistoryMetadata Metadata(IReadOnlyList<Vulnerability> vulnerabilities) => new(
        [new NamespaceName("team-a"),],
        TestReports.Image(),
        new SeverityCounters(vulnerabilities.Select(x => x.Severity)),
        vulnerabilities.ToVulnerabilitiesHash()
    );
}