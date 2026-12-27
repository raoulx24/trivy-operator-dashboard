using System.Security.Cryptography;
using System.Text;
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

namespace TrivyOperator.Dashboard.Testing;

// valid domain objects with made-up values: a test passes only the values it is about
public static class TestReports
{
    // a fixed moment: tests must not depend on the current time
    public static readonly Timestamp Moment = new(new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc));

    public static readonly Digest ImageDigest = new($"sha256:{new string('a', 64)}");

    private static readonly Scanner Scanner = new(
        new ScannerName("Trivy"),
        new ScannerVendor("Aqua Security"),
        new ScannerVersion("0.0.0")
    );

    public static ImageMeta Image(
        string repository = "team/app",
        string tag = "1.0.0",
        string registry = "registry.example.com"
    ) => new(new ImageRegistry(registry), new ImageRepository(repository), new ImageTag(tag));

    public static ReportImageOccurrence Occurrence(
        ImageMeta? image = null,
        string namespaceName = "team-a",
        Uid? uid = null,
        OwnerReference? owner = null,
        Timestamp? createdAt = null
    ) => new(
        new ReportMetadata(
            new ResourceName("replicaset-app"),
            new NamespaceName(namespaceName),
            createdAt ?? Moment,
            uid ?? Uid.CreateUid(),
            owner is { } reference ? [reference,] : []
        ),
        new ContainerName("app"),
        image ?? Image()
    );

    public static Vulnerability Vulnerability(
        string id = "CVE-2026-0001",
        Severity? severity = null,
        string package = "openssl",
        string installedVersion = "3.0.0",
        string? fixedVersion = null,
        decimal score = 0
    ) => new(
        new VulnerabilityId(id),
        new Package(
            new PackageName(package),
            new PackageVersion(installedVersion),
            new Purl($"pkg:deb/debian/{package}@{installedVersion}"),
            new Target("debian")
        ),
        severity ?? Severities.High,
        new VulnerabilityScore(score),
        new Title($"{package}: made-up vulnerability"),
        new ResourceUrl($"https://example.com/{id}"),
        [],
        Moment,
        Moment,
        fixedVersion is null ? null : new PackageVersion(fixedVersion)
    );

    // the severity counters are the ones of the given vulnerabilities
    public static VulnerabilityReport VulnerabilityReport(
        Digest? digest = null,
        IReadOnlyList<ReportImageOccurrence>? occurrences = null,
        Timestamp? lastSeenAt = null,
        params IReadOnlyList<Vulnerability> vulnerabilities
    ) => new(
        occurrences ?? [Occurrence(),],
        digest ?? ImageDigest,
        lastSeenAt ?? Moment,
        Scanner,
        new Os(new OsFamily("debian"), new OsName("12"), false),
        new SeverityCounters(vulnerabilities.Select(x => x.Severity)),
        vulnerabilities
    );

    // a report of a node: it is no image, and it is in no namespace
    public static ClusterVulnerabilityReport ClusterVulnerabilityReport(
        ReportImageOccurrence? occurrence = null,
        Timestamp? lastSeenAt = null,
        params IReadOnlyList<Vulnerability> vulnerabilities
    ) => new(
        occurrence ?? Occurrence(namespaceName: string.Empty),
        lastSeenAt ?? Moment,
        Scanner,
        new Os(new OsFamily("ubuntu"), new OsName("22.04"), false),
        new SeverityCounters(vulnerabilities.Select(x => x.Severity)),
        vulnerabilities
    );

    public static Check Check(string id, Severity? severity = null, string? title = null) => new(
        new Category("made-up"),
        new CheckId(id),
        new Description($"{id}: made-up description"),
        new Remediation($"{id}: made-up remediation"),
        severity ?? Severities.High,
        new Title(title ?? id)
    );

    // the checks are the failed ones; an empty namespace is for the cluster reports
    public static TReport Assessment<TReport>(
        string namespaceName,
        OwnerReference? owner = null,
        Timestamp? lastSeenAt = null,
        params IReadOnlyList<Check> checks
    )
        where TReport : ITrivyReport => TrivyReportFactory.CreateSecurityAssessment<TReport>(
        Occurrence(namespaceName: namespaceName, owner: owner).Metadata,
        Scanner,
        new SeverityCounters(checks.Select(x => x.Severity)),
        lastSeenAt ?? Moment,
        checks
    );

    public static ClusterComplianceReport ClusterComplianceReport(
        string title,
        int passed,
        int failed,
        params IReadOnlyList<(string Id, Severity Severity, int Failed)> controls
    ) => new(
        Occurrence(namespaceName: string.Empty).Metadata with { Name = new ResourceName(title), },
        new ComplianceMetadata(
            new ComplianceId(title),
            new ComplianceTitle(title),
            new ComplianceDescription("made-up"),
            new ComplianceType("made-up"),
            new CompliancePlatform("made-up"),
            new ComplianceVersion("1.0"),
            [],
            []
        ),
        new ComplianceSummary(failed, passed),
        new CronSchedule("0 1 * * *"),
        Moment,
        [
            .. controls.Select(x => new ControlResult(
                    new Control(
                        new ControlId(x.Id),
                        new ControlName(x.Id),
                        new ControlDescription("made-up"),
                        x.Severity,
                        [],
                        []
                    ),
                    new CheckResultTotalFail(x.Failed)
                )
            ),
        ]
    );

    public static OwnerReference Owner(string kind = "ReplicaSet", string name = "app") =>
        new(Uid.CreateUid(), new Kind(kind), new ResourceName(name));

    public static Secret Secret(
        string rule = "made-up-token",
        Severity? severity = null,
        string target = "/app/settings"
    ) => new(
        new Rule(new Category("made-up"), new RuleId(rule), severity ?? Severities.High, new Title(rule)),
        new Match("****"),
        new Target(target)
    );

    public static ExposedSecretReport ExposedSecretReport(
        Digest? digest = null,
        IReadOnlyList<ReportImageOccurrence>? occurrences = null,
        Timestamp? lastSeenAt = null,
        params IReadOnlyList<Secret> secrets
    ) => new(
        occurrences ?? [Occurrence(),],
        digest ?? ImageDigest,
        lastSeenAt ?? Moment,
        Scanner,
        new SeverityCounters(secrets.Select(x => x.Rule.Severity)),
        secrets
    );

    // the id is made from the name, as an UUID: the app gives such an id to every component
    public static Component Component(
        string name,
        string? purl = null,
        IReadOnlyList<License>? licenses = null,
        params IEnumerable<string> dependsOn
    ) => new(
        ComponentId(name),
        new ComponentName(name),
        new ComponentVersion("1.0.0"),
        new ComponentType("library"),
        purl is null ? null : new Purl(purl),
        null,
        licenses ?? [],
        [],
        [.. dependsOn.Select(ComponentId),],
        null
    );

    // the first component is the root: the image
    public static SbomReport SbomReport(
        Digest? digest = null,
        IReadOnlyList<ReportImageOccurrence>? occurrences = null,
        Timestamp? lastSeenAt = null,
        params IReadOnlyList<Component> components
    ) => new(
        occurrences ?? [Occurrence(),],
        digest ?? ImageDigest,
        lastSeenAt ?? Moment,
        Scanner,
        new SbomSummary(components.Count, components.Sum(x => x.DependsOnIds.Length)),
        new SbomMetadata("CycloneDX", "1.6", new SbomSerialNumber("urn:uuid:made-up"), 1, Moment),
        components.Count == 0 ? new ComponentId() : components[0].Id,
        [],
        components
    );

    private static ComponentId ComponentId(string name) =>
        new(new Guid(MD5.HashData(Encoding.UTF8.GetBytes(name))).ToString());
}