using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrivyOperator.Dashboard.Application.CveEnrichment.Queries.Models;
using TrivyOperator.Dashboard.Application.CveEnrichment.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.History.Queries.History.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Home.Services;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Entities;
using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Home;

// one cluster for all the home tests; the totals of the tests are worked out by hand from these tables
//
// image  digest  namespaces (workloads)  OS            first seen
// app1   a       team-a (2), team-b (1)  debian 12.4   day -30
// app2   b       team-a (1)              debian 12.5   day -2
// web    c       team-b (1)              debian 11     day -1
// node   -       none, a cluster report  ubuntu 22.04  -
//
// vulnerability  package  severity  fix  images           first at  fix since  enrichment
// CVE-2026-0001  openssl  critical  yes  app1, app2       -10       -2         KEV day -3, EPSS 0.99
// CVE-2026-0001  libssl   high      no   app1             -10       -          the same
// CVE-2026-0002  zlib     high      yes  app1, web        -1        -1         EPSS 0.5
// CVE-2026-0003  curl     low       no   app2, web        -1        -          none
// CVE-2026-0004  linux    high      yes  node             -20       -20        EUVD day -40, EPSS 0.2
// CVE-2026-0005  zlib     medium    no   web              -1        -          errors
//
// the changes of the fixes are recorded since day -15: when CVE-2026-0004 appeared is not known
internal sealed class TestCluster
{
    public static readonly Digest App1 = new($"sha256:{new string('a', 64)}");
    public static readonly Digest App2 = new($"sha256:{new string('b', 64)}");
    public static readonly Digest Web = new($"sha256:{new string('c', 64)}");

    private readonly Timestamp today;

    // "today" is noon of the current day: the timelines end with the real one
    public TestCluster()
    {
        today = new Timestamp(DateTime.UtcNow.Date.AddHours(12));
        VulnerabilityReports =
        [
            Image(
                App1,
                "team/app:1.0.0",
                "12.4",
                ["team-a", "team-a", "team-b",],
                Vulnerability(1, "openssl", Severities.Critical, "3.0.0", "3.0.1"),
                Vulnerability(1, "libssl", Severities.High, "3.0.0"),
                Vulnerability(2, "zlib", Severities.High, "1.2.0", "1.2.1")
            ),
            Image(
                App2,
                "team/app:2.0.0",
                "12.5",
                ["team-a",],
                Vulnerability(1, "openssl", Severities.Critical, "3.0.0", "3.0.1"),
                Vulnerability(3, "curl", Severities.Low, "8.0.0")
            ),
            Image(
                Web,
                "team/web:1.0.0",
                "11",
                ["team-b",],
                Vulnerability(2, "zlib", Severities.High, "1.1.0", "1.2.1"),
                Vulnerability(3, "curl", Severities.Low, "8.0.0"),
                Vulnerability(5, "zlib", Severities.Medium, "1.1.0")
            ),
        ];
        ClusterVulnerabilityReports =
        [
            TestReports.ClusterVulnerabilityReport(
                vulnerabilities: Vulnerability(4, "linux", Severities.High, "6.1", "6.2")
            ),
        ];
        AddTimeline(1, "openssl", -10, -2);
        AddTimeline(1, "libssl", -10);
        AddTimeline(2, "zlib", -1, -1);
        AddTimeline(3, "curl", -1);
        AddTimeline(4, "linux", -20, -20);
        AddTimeline(5, "zlib", -1);

        CveEnrichment.IsEnabled.Returns(true);
        CveEnrichment.GetAll(CancellationToken.None).ReturnsForAnyArgs(
            [
                Enrichment(1, 0.99, DateOnly.FromDateTime(Day(-3))),
                Enrichment(2, 0.5),
                Enrichment(4, 0.2, exploitedSince: Day(-40)),
                Enrichment(5, null, status: "Error"),
                // in no report
                Enrichment(9, 0.1),
            ]
        );
        History.IsEnabled.Returns(true);
        FixedVersions.GetTrackingStartedAtAsync().ReturnsForAnyArgs(At(-15));
        FixedVersions.GetTimelinesAsync([]).ReturnsForAnyArgs(x => x
            .Arg<IReadOnlyCollection<PackageVulnerabilityKey>>()
            .Where(Timelines.ContainsKey)
            .ToDictionary(key => key, key => Timelines[key])
        );
        DigestLifetimes = NewLifetimes(true);
    }

    public IReadOnlyList<VulnerabilityReport>? VulnerabilityReports { get; set; }

    public IReadOnlyList<ClusterVulnerabilityReport>? ClusterVulnerabilityReports { get; set; }

    public IReadOnlyList<ConfigAuditReport>? ConfigAuditReports { get; set; }

    public IReadOnlyList<RbacAssessmentReport>? RbacAssessmentReports { get; set; }

    public IReadOnlyList<ClusterRbacAssessmentReport>? ClusterRbacAssessmentReports { get; set; }

    public IReadOnlyList<ExposedSecretReport>? ExposedSecretReports { get; set; }

    public IReadOnlyList<ClusterComplianceReport>? ClusterComplianceReports { get; set; }

    public IReadOnlyList<ImagePurls>? ImagePurls { get; set; }

    public IReadOnlyList<PurlDetail> PurlDetails { get; set; } = [];

    public Dictionary<PackageVulnerabilityKey, FixedVersionTimeline> Timelines { get; } = [];

    public ICveEnrichmentService CveEnrichment { get; } = Substitute.For<ICveEnrichmentService>();

    public IVulnerabilityReportsHistoryService History { get; } =
        Substitute.For<IVulnerabilityReportsHistoryService>();

    public IFixedVersionHistoryStore FixedVersions { get; } = Substitute.For<IFixedVersionHistoryStore>();

    public InMemoryDigestLifetimeStore DigestLifetimes { get; set; }

    public HomeReportSources Sources() => new()
    {
        VulnerabilityReports =
            Provider<VulnerabilityReportSlim, Digest>(VulnerabilityReports?.Select(x => x.ToSlim())),
        ClusterVulnerabilityReports =
            Provider<ClusterVulnerabilityReportSlim, Uid>(ClusterVulnerabilityReports?.Select(x => x.ToSlim())),
        VulnerabilityDefinitions = new InMemoryDetailProvider<VulnerabilityDefinition, VulnerabilityId>(
            Vulnerabilities().Select(x => x.ToDefinition())
        ),
        PackageVulnerabilities = new InMemoryDetailProvider<PackageVulnerability, PackageVulnerabilityKey>(
            Vulnerabilities().Select(x => x.ToPackageVulnerability(PackageKey.From(x.ScannedPackage)))
        ),
        ConfigAuditReports = Provider<ConfigAuditReport, Uid>(ConfigAuditReports),
        RbacAssessmentReports = Provider<RbacAssessmentReport, Uid>(RbacAssessmentReports),
        ClusterRbacAssessmentReports = Provider<ClusterRbacAssessmentReport, Uid>(ClusterRbacAssessmentReports),
        ExposedSecretReports = Provider<ExposedSecretReport, Digest>(ExposedSecretReports),
        ClusterComplianceReports = Provider<ClusterComplianceReport, Uid>(ClusterComplianceReports),
        ImagePurls = ImagePurls is null ? null : new InMemoryDetailProvider<ImagePurls, Digest>(ImagePurls),
        PurlDetails = ImagePurls is null ? null : new InMemoryDetailProvider<PurlDetail, Purl>(PurlDetails),
    };

    public ActiveVulnerabilityTableBuilder TableBuilder() => new(
        Sources(),
        FixedVersions,
        DigestLifetimes,
        History,
        CveEnrichment,
        NullLogger<ActiveVulnerabilityTableBuilder>.Instance
    );

    // resource (namespace)      kind of report  failed checks
    // ReplicaSet app (team-a)   config audit    KSV-0014 high, KSV-0001 medium
    // ReplicaSet clean (team-a) config audit    none
    // StatefulSet db (team-b)   config audit    KSV-0014 high
    // Service app (team-a)      config audit    KSV-0100 high
    // Role reader (team-a)      RBAC            none
    // ClusterRole admin         RBAC            KSV-0041 critical
    public void AddAssessments()
    {
        Check capabilities = TestReports.Check("KSV-0014", title: "Made-up root file system");
        ConfigAuditReports =
        [
            ConfigAudit("team-a", "ReplicaSet", "app", capabilities, TestReports.Check("KSV-0001", Severities.Medium)),
            ConfigAudit("team-a", "ReplicaSet", "clean"),
            ConfigAudit("team-b", "StatefulSet", "db", capabilities),
            ConfigAudit("team-a", "Service", "app", TestReports.Check("KSV-0100")),
        ];
        RbacAssessmentReports =
            [TestReports.Assessment<RbacAssessmentReport>("team-a", TestReports.Owner("Role", "reader")),];
        ClusterRbacAssessmentReports =
        [
            TestReports.Assessment<ClusterRbacAssessmentReport>(
                string.Empty,
                TestReports.Owner("ClusterRole", "admin"),
                checks: TestReports.Check("KSV-0041", Severities.Critical)
            ),
        ];
    }

    // app1: openssl 3.0.0, zlib 1.2.0, bash 5.2.0; web: zlib 1.1.0; app2 has no SBOM yet
    public void AddSboms()
    {
        ImagePurls =
        [
            Domain.Trivy.ValueObjects.Sboms.ImagePurls.Create(
                App1,
                [Purl("openssl", "3.0.0"), Purl("zlib", "1.2.0"), Purl("bash", "5.2.0"),]
            ),
            Domain.Trivy.ValueObjects.Sboms.ImagePurls.Create(Web, [Purl("zlib", "1.1.0"),]),
        ];
        PurlDetails =
        [
            Licensed("openssl", "3.0.0", "Apache-2.0"),
            Licensed("zlib", "1.2.0", "Zlib"),
            Licensed("zlib", "1.1.0", "Zlib"),
            Licensed("bash", "5.2.0", "GPL-3.0-only"),
        ];
    }

    // days before (negative) today, at noon
    public DateTime Day(int days) => today.Value.AddDays(days);

    public Timestamp At(int days) => new(Day(days));

    public InMemoryDigestLifetimeStore NewLifetimes(bool isEnabled)
    {
        InMemoryDigestLifetimeStore store = new() { IsEnabled = isEnabled, };
        // the image of the last line does not run any more
        store.MergeAsync(
            [
                Lifetime(App1, -30),
                Lifetime(App2, -2),
                Lifetime(Web, -1),
                Lifetime(new Digest($"sha256:{new string('d', 64)}"), -50),
            ],
            CancellationToken.None
        ).GetAwaiter().GetResult();

        return store;
    }

    public static Vulnerability Vulnerability(
        int number,
        string package,
        Severity severity,
        string installedVersion,
        string? fixedVersion = null
    ) => TestReports.Vulnerability($"CVE-2026-{number:0000}", severity, package, installedVersion, fixedVersion);

    public static PackageVulnerabilityKey Key(int number, string package) =>
        new(new VulnerabilityId($"CVE-2026-{number:0000}"), new PackageKey($"pkg:deb/debian/{package}"));

    private static ConfigAuditReport ConfigAudit(
        string namespaceName,
        string kind,
        string name,
        params Check[] checks
    ) => TestReports.Assessment<ConfigAuditReport>(namespaceName, TestReports.Owner(kind, name), checks: checks);

    private static Purl Purl(string package, string version) => new($"pkg:deb/debian/{package}@{version}");

    private static PurlDetail Licensed(string package, string version, string license) =>
        PurlDetail.Create(Purl(package, version), [License.FromIdOrName(license, null, null)!,]);

    private static VulnerabilityReport Image(
        Digest digest,
        string name,
        string osVersion,
        string[] namespaces,
        params Vulnerability[] vulnerabilities
    )
    {
        string[] parts = name.Split(':');

        return TestReports.VulnerabilityReport(
            digest,
            [.. namespaces.Select(x => TestReports.Occurrence(TestReports.Image(parts[0], parts[1]), x)),],
            vulnerabilities: vulnerabilities
        ) with { Os = new Os(new OsFamily("Debian"), new OsName(osVersion), false), };
    }

    private void AddTimeline(int number, string package, int firstAt, int? fixSince = null)
    {
        PackageVulnerabilityKey key = Key(number, package);
        Timestamp? fix = fixSince is { } days ? At(days) : null;
        Timelines[key] = new FixedVersionTimeline(key, new FixedVersionEntry(null, At(firstAt)), At(firstAt), fix);
    }

    private DigestLifetime Lifetime(Digest digest, int firstSeen) => new(
        digest,
        At(firstSeen),
        At(0),
        new Dictionary<ImageTagKey, TagSighting>(),
        DigestLifetime.NoManifests
    );

    private static CveInfoDto Enrichment(
        int number,
        double? epss,
        DateOnly? kev = null,
        DateTime? exploitedSince = null,
        string status = "Ok"
    ) => new(
        $"CVE-2026-{number:0000}",
        TestReports.Moment.Value,
        KevResultDto.NotProcessed with
        {
            Status = status, DateAdded = kev, KnownRansomwareCampaignUse = kev is null ? null : true,
        },
        EpssResultDto.NotProcessed with { Status = status, Percentile = epss, },
        EuvdResultDto.NotProcessed with { Status = status, ExploitedSince = exploitedSince, }
    );

    private IEnumerable<Vulnerability> Vulnerabilities() =>
        (VulnerabilityReports ?? []).SelectMany(x => x.Vulnerabilities)
        .Concat((ClusterVulnerabilityReports ?? []).SelectMany(x => x.Vulnerabilities));

    private static InMemoryResourceProvider<TResource, TKey>? Provider<TResource, TKey>(
        IEnumerable<TResource>? resources
    )
        where TResource : IEntity<TKey>
        where TKey : notnull =>
        resources is null ? null : new InMemoryResourceProvider<TResource, TKey>([.. resources,]);
}