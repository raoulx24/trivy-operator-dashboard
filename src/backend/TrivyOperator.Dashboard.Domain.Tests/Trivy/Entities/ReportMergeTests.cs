using System.Globalization;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.Entities.Abstracts;
using TrivyOperator.Dashboard.Domain.Trivy.Entities.Factories;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ClusterCompliance;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.ExposedSecrets;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Domain.Tests.Trivy.Entities;

// the merge of two scans, for every report type
// in the reports of two days every value of the scan is different, and the reports are compared whole: a value that the
// merge forgets, or takes from the wrong side, is found
public sealed class ReportMergeTests
{
    private static readonly ReportImageOccurrence Occurrence = TestReports.Occurrence();

    [Fact]
    public void Newer_scan_of_an_image_wins()
    {
        AssertNewerImageScanWins(Vulnerabilities);
        AssertNewerImageScanWins(x => Vulnerabilities(x).ToSlim());
        AssertNewerImageScanWins(Secrets);
        AssertNewerImageScanWins(Sbom);
    }

    [Fact]
    public void Newer_scan_of_a_resource_wins()
    {
        AssertNewerScanWins(Assessment<ConfigAuditReport>);
        AssertNewerScanWins(Assessment<InfraAssessmentReport>);
        AssertNewerScanWins(Assessment<RbacAssessmentReport>);
        AssertNewerScanWins(x => Assessment<ConfigAuditReport>(x).ToSlim());
        AssertNewerScanWins(x => Assessment<InfraAssessmentReport>(x).ToSlim());
        AssertNewerScanWins(x => Assessment<RbacAssessmentReport>(x).ToSlim());
    }

    [Fact]
    public void Newer_scan_of_a_cluster_resource_wins()
    {
        AssertNewerScanWins(Assessment<ClusterConfigAuditReport>);
        AssertNewerScanWins(Assessment<ClusterInfraAssessmentReport>);
        AssertNewerScanWins(Assessment<ClusterRbacAssessmentReport>);
        AssertNewerScanWins(x => Assessment<ClusterConfigAuditReport>(x).ToSlim());
        AssertNewerScanWins(x => Assessment<ClusterInfraAssessmentReport>(x).ToSlim());
        AssertNewerScanWins(x => Assessment<ClusterRbacAssessmentReport>(x).ToSlim());
        AssertNewerScanWins(ClusterVulnerabilities);
        AssertNewerScanWins(x => ClusterVulnerabilities(x).ToSlim());
        AssertNewerScanWins(ClusterSbom);
        AssertNewerScanWins(Compliance);
    }

    [Fact]
    public void Workloads_of_both_scans_are_kept()
    {
        AssertWorkloadsAreKept(Vulnerabilities(1));
        AssertWorkloadsAreKept(Vulnerabilities(1).ToSlim());
        AssertWorkloadsAreKept(Secrets(1));
        AssertWorkloadsAreKept(Sbom(1));
    }

    [Fact]
    public void Scan_of_another_image_changes_nothing()
    {
        Digest other = new("sha256:other");

        VulnerabilityReport vulnerabilities = Vulnerabilities(1);
        Assert.Same(vulnerabilities, vulnerabilities.MergeFrom(Vulnerabilities(2) with { ImageDigest = other, }));

        VulnerabilityReportSlim slim = vulnerabilities.ToSlim();
        Assert.Same(slim, slim.MergeFrom(Vulnerabilities(2).ToSlim() with { ImageDigest = other, }));

        ExposedSecretReport secrets = Secrets(1);
        Assert.Same(secrets, secrets.MergeFrom(Secrets(2) with { ImageDigest = other, }));

        SbomReport sbom = Sbom(1);
        Assert.Same(sbom, sbom.MergeFrom(Sbom(2) with { ImageDigest = other, }));
    }

    // which one wins is not said here; a mix of both would show counters that do not fit the list
    [Fact]
    public void Two_scans_of_the_same_moment_are_never_mixed()
    {
        VulnerabilityReport one = Vulnerabilities(1);
        VulnerabilityReport two = Vulnerabilities(2) with { LastSeenAt = one.LastSeenAt, };

        VulnerabilityReport merged = one.MergeFrom(two).WithOccurrences(one.Occurrences);

        Assert.True(merged == one || merged == two.WithOccurrences(one.Occurrences));
    }

    // a rollout with a new tag on the same image: Trivy writes the same report again (same uid and creation moment)
    [Fact]
    public void Workload_with_a_new_tag_of_the_same_image_shows_the_new_tag()
    {
        VulnerabilityReport stored = Vulnerabilities(1);
        VulnerabilityReport incoming = Vulnerabilities(2)
            .WithOccurrences([Occurrence with { ImageMeta = TestReports.Image(tag: "2.0.0"), },]);

        Assert.Equal("2.0.0", Assert.Single(stored.MergeFrom(incoming).Occurrences).ImageMeta.Tag.Value);
        Assert.Equal(
            "2.0.0",
            Assert.Single(stored.ToSlim().MergeFrom(incoming.ToSlim()).Occurrences).ImageMeta.Tag.Value
        );
        Assert.Equal("2.0.0", TagAfterRollout(Secrets));
        Assert.Equal("2.0.0", TagAfterRollout(Sbom));
    }

    private static string TagAfterRollout<T>(Func<int, T> create)
        where T : IImageReport<T>
    {
        T incoming = create(2)
            .WithOccurrences([Occurrence with { ImageMeta = TestReports.Image(tag: "2.0.0"), },]);

        return Assert.Single(create(1).MergeFrom(incoming).Occurrences).ImageMeta.Tag.Value;
    }

    private static void AssertNewerScanWins<T>(Func<int, T> create)
        where T : IResourceReport<T>
    {
        T older = create(1);
        T newer = create(2);

        Assert.Equal(newer, older.MergeFrom(newer));
        Assert.Equal(newer, newer.MergeFrom(older));
        Assert.NotEqual(newer, older);
    }

    // the list of workloads is always a new one, so it is compared on its own
    private static void AssertNewerImageScanWins<T>(Func<int, T> create)
        where T : IImageReport<T>
    {
        T older = create(1);
        T newer = create(2);

        Assert.Equal(newer, older.MergeFrom(newer).WithOccurrences(newer.Occurrences));
        Assert.Equal(newer, newer.MergeFrom(older).WithOccurrences(newer.Occurrences));
        Assert.Equal([Occurrence,], older.MergeFrom(newer).Occurrences);
    }

    private static void AssertWorkloadsAreKept<T>(T report)
        where T : IImageReport<T>
    {
        ReportImageOccurrence other = TestReports.Occurrence(namespaceName: "team-b");

        IReadOnlyList<ReportImageOccurrence> merged = report.MergeFrom(report.WithOccurrences([other,])).Occurrences;

        Assert.Equal(2, merged.Count);
        Assert.Contains(Occurrence, merged);
        Assert.Contains(other, merged);
    }

    private static VulnerabilityReport Vulnerabilities(int day) =>
        TestReports.VulnerabilityReport(
            occurrences: [Occurrence,],
            lastSeenAt: TestSnapshots.Day(day),
            vulnerabilities: [.. Enumerable.Range(1, day).Select(x => TestReports.Vulnerability($"CVE-2026-000{x}")),]
        ) with
        {
            Scanner = Scanner(day),
            Os = Os(day),
        };

    private static ExposedSecretReport Secrets(int day) => new(
        [Occurrence,],
        TestReports.ImageDigest,
        TestSnapshots.Day(day),
        Scanner(day),
        new SeverityCounters(day),
        [
            new Secret(
                new Rule(new Category("made-up"), new RuleId(Text(day)), Severities.High, new Title("made-up")),
                new Match("****"),
                new Target("/app/settings")
            ),
        ]
    );

    private static SbomReport Sbom(int day) => new(
        [Occurrence,],
        TestReports.ImageDigest,
        TestSnapshots.Day(day),
        Scanner(day),
        new SbomSummary(day, day),
        SbomMetadata(day),
        new ComponentId(Text(day)),
        [new ImageLayer(new Digest($"sha256:{day}"), new Digest($"sha256:{day}")),],
        Components(day)
    );

    private static ClusterSbomReport ClusterSbom(int day) => new(
        Occurrence,
        TestSnapshots.Day(day),
        Scanner(day),
        new SbomSummary(day, day),
        SbomMetadata(day),
        new ComponentId(Text(day)),
        Components(day)
    );

    private static ClusterVulnerabilityReport ClusterVulnerabilities(int day) => new(
        Occurrence,
        TestSnapshots.Day(day),
        Scanner(day),
        Os(day),
        new SeverityCounters(day),
        [TestReports.Vulnerability($"CVE-2026-000{day}"),]
    );

    private static T Assessment<T>(int day)
        where T : ITrivyReport => TrivyReportFactory.CreateSecurityAssessment<T>(
        Occurrence.Metadata,
        Scanner(day),
        new SeverityCounters(day),
        TestSnapshots.Day(day),
        [
            new Check(
                new Category("made-up"),
                new CheckId(Text(day)),
                new Description("made-up"),
                new Remediation("made-up"),
                Severities.High,
                new Title("made-up")
            ),
        ]
    );

    private static ClusterComplianceReport Compliance(int day) => new(
        Occurrence.Metadata,
        new ComplianceMetadata(
            new ComplianceId(Text(day)),
            new ComplianceTitle("made-up"),
            new ComplianceDescription("made-up"),
            new ComplianceType("made-up"),
            new CompliancePlatform("made-up"),
            new ComplianceVersion("1"),
            [],
            []
        ),
        new ComplianceSummary(day, day),
        new CronSchedule($"0 {day} * * *"),
        TestSnapshots.Day(day),
        // a list of its own for each report
        new List<ControlResult>()
    );

    private static IReadOnlyList<Component> Components(int day) =>
    [
        new(
            new ComponentId(Text(day)),
            new ComponentName("example"),
            new ComponentVersion("1.0.0"),
            new ComponentType("library"),
            null,
            null,
            [],
            [],
            [],
            null
        ),
    ];

    private static SbomMetadata SbomMetadata(int day) =>
        new("CycloneDX", "1.6", new SbomSerialNumber(Text(day)), day, TestSnapshots.Day(day));

    private static Scanner Scanner(int day) =>
        new(new ScannerName("Trivy"), new ScannerVendor("Aqua Security"), new ScannerVersion(Text(day)));

    private static Os Os(int day) => new(new OsFamily("debian"), new OsName(Text(day)), false);

    private static string Text(int day) => day.ToString(CultureInfo.InvariantCulture);
}