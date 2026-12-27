using NSubstitute;
using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Models;
using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Models;
using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Services;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Application.Tests.Home;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Entities;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.ImageOverview.Queries.Services;

public sealed class ImageOverviewServiceTests
{
    private static readonly OwnerReference App = TestReports.Owner();
    private static readonly OwnerReference Job = TestReports.Owner("Job", "cleanup");

    private readonly TestCluster cluster = new();
    private readonly IEndOfLifeService endOfLife = Substitute.For<IEndOfLifeService>();
    private readonly InMemoryVulnerabilityReportsHistoryStore history = new();
    private IReadOnlyList<ConfigAuditReport> configAudits = [];
    private IReadOnlyList<SbomReport> sboms = [];
    private IReadOnlyList<ExposedSecretReport> secrets = [];

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unknown_image_is_not_found()
    {
        Assert.Null(await Get("sha256:unknown"));
        Assert.False(await Service().ImageOverviewExists("sha256:unknown", Ctx));
    }

    [Fact]
    public async Task Vulnerabilities_are_counted_in_all_with_a_fix_and_exploited()
    {
        ImageVulnerabilityReportDto report = (await Get(TestCluster.App1.Value))!.VulnerabilityReport!;

        Assert.Equal((1, 2, 0), (report.Total.Critical, report.Total.High, report.Total.Low));
        Assert.Equal((1, 1), (report.Fixable.Critical, report.Fixable.High));
        // both packages of the exploited one
        Assert.Equal(2, report.KnownExploited);
    }

    // unknown must not show as zero
    [Fact]
    public async Task Exploited_is_unknown_without_the_enrichment()
    {
        cluster.CveEnrichment.IsEnabled.Returns(false);

        Assert.Null((await Get(TestCluster.App1.Value))!.VulnerabilityReport!.KnownExploited);
    }

    [Fact]
    public async Task Image_with_only_one_report_is_shown()
    {
        cluster.VulnerabilityReports = [];
        secrets = [TestReports.ExposedSecretReport(secrets: TestReports.Secret(severity: Severities.Medium)),];

        ImageOverviewDto dto = (await Get(TestReports.ImageDigest.Value))!;

        Assert.Equal(("team/app", "1.0.0"), (dto.ImageName, dto.ImageTag));
        Assert.Equal(1, dto.ExposedSecretReport?.Medium);
        Assert.Null(dto.VulnerabilityReport);
        Assert.Null(dto.SbomReport);
        Assert.Null(dto.Os);
        Assert.True(await Service().ImageOverviewExists(TestReports.ImageDigest.Value, Ctx));
    }

    [Fact]
    public async Task Sbom_is_summarized()
    {
        sboms =
        [
            TestReports.SbomReport(
                components:
                [
                    TestReports.Component("image", dependsOn: ["curl", "openssl",]),
                    TestReports.Component(
                        "openssl",
                        "pkg:deb/debian/openssl@3.0.0",
                        [License.FromIdOrName("OpenSSL", null, null)!,]
                    ),
                    TestReports.Component("curl", "pkg:deb/debian/curl@8.0.0", null, "openssl", "openssl"),
                    TestReports.Component("lib", "pkg:npm/lib@1.0.0"),
                ]
            ),
        ];

        ImageSbomReportDto sbom = (await Get(TestReports.ImageDigest.Value))!.SbomReport!;

        Assert.Equal((4, 3), (sbom.Components, sbom.WithoutLicense));
        Assert.Equal([("deb", 2), ("none", 1), ("npm", 1),], sbom.Ecosystems.Select(x => (x.Name, x.Components)));
        // a component that names it twice is one user
        Assert.Equal(("openssl", 2), (sbom.MostDependedOn!.Name, sbom.MostDependedOn.UsedBy));
    }

    [Fact]
    public async Task Workloads_are_merged_from_all_the_reports()
    {
        cluster.VulnerabilityReports =
        [
            TestReports.VulnerabilityReport(
                occurrences: [TestReports.Occurrence(owner: Job), TestReports.Occurrence(owner: App),]
            ),
        ];
        secrets = [TestReports.ExposedSecretReport(occurrences: [TestReports.Occurrence(owner: App),]),];
        sboms = [TestReports.SbomReport(occurrences: [TestReports.Occurrence(owner: Job),]),];

        ImageWorkloadDto[] workloads = (await Get(TestReports.ImageDigest.Value))!.Workloads;

        Assert.Equal(
            [("Job", "cleanup", true, false, true), ("ReplicaSet", "app", true, true, false),],
            workloads.Select(x => (x.Kind, x.Name, x.InVulnerabilityReport, x.InExposedSecretReport, x.InSbomReport))
        );
    }

    [Fact]
    public async Task Workload_has_the_config_audit_of_its_owner()
    {
        cluster.VulnerabilityReports =
        [
            TestReports.VulnerabilityReport(
                occurrences: [TestReports.Occurrence(owner: Job), TestReports.Occurrence(owner: App),]
            ),
        ];
        configAudits =
        [
            TestReports.Assessment<ConfigAuditReport>(
                "team-a",
                TestReports.Owner(),
                checks: TestReports.Check("KSV-1")
            ),
            TestReports.Assessment<ConfigAuditReport>(
                "team-a",
                App,
                checks: [TestReports.Check("KSV-1"), TestReports.Check("KSV-2"),]
            ),
        ];

        ImageWorkloadDto[] workloads = (await Get(TestReports.ImageDigest.Value))!.Workloads;

        Assert.Equal([null, 2,], workloads.Select(x => x.ConfigAudit?.Severities.High));
    }

    [Theory]
    [InlineData("team-a", 2)]
    [InlineData("team-b", 1)]
    public async Task Namespace_filter_keeps_its_own_workloads(string namespaceName, int workloads)
    {
        cluster.VulnerabilityReports =
        [
            TestReports.VulnerabilityReport(
                occurrences:
                [
                    TestReports.Occurrence(owner: Job),
                    TestReports.Occurrence(owner: App),
                    TestReports.Occurrence(namespaceName: "team-b", owner: App),
                ]
            ),
        ];

        ImageOverviewDto dto = (await Get(TestReports.ImageDigest.Value, namespaceName))!;

        Assert.Equal(workloads, dto.Workloads.Length);
        Assert.All(dto.Workloads, x => Assert.Equal(namespaceName, x.NamespaceName));
        Assert.Null(await Get(TestReports.ImageDigest.Value, "team-c"));
    }

    // one digest can run under several tags
    [Theory]
    [InlineData(null, "c-newest")]
    [InlineData("team-a", "a-tag")]
    [InlineData("team-b", "b-new")]
    public async Task Newest_workload_in_the_filter_names_the_image(string? namespaceName, string tag)
    {
        cluster.VulnerabilityReports =
        [
            TestReports.VulnerabilityReport(
                occurrences:
                [
                    TestReports.Occurrence(TestReports.Image(tag: "a-tag"), "team-a", createdAt: TestSnapshots.Day(3)),
                    TestReports.Occurrence(TestReports.Image(tag: "b-old"), "team-b", createdAt: TestSnapshots.Day(1)),
                    TestReports.Occurrence(TestReports.Image(tag: "b-new"), "team-b", createdAt: TestSnapshots.Day(2)),
                    TestReports.Occurrence(
                        TestReports.Image(tag: "c-newest"),
                        "team-c",
                        createdAt: TestSnapshots.Day(4)
                    ),
                ]
            ),
        ];

        Assert.Equal(tag, (await Get(TestReports.ImageDigest.Value, namespaceName))!.ImageTag);
    }

    // the recording started a day or less before: the image can be older
    [Theory]
    [InlineData(-30, false)]
    [InlineData(-50, true)]
    public async Task Running_since_is_a_lower_bound_at_the_start_of_the_history(int firstSeen, bool isLowerBound)
    {
        cluster.DigestLifetimes = cluster.NewLifetimes(true);
        DigestLifetime lifetime = cluster.DigestLifetimes[TestCluster.App1];
        await cluster.DigestLifetimes.DeleteAsync([TestCluster.App1,], Ctx);
        await cluster.DigestLifetimes.MergeAsync([lifetime with { ClusterFirstSeenAt = cluster.At(firstSeen), },], Ctx);

        ImageRunningDto running = (await Get(TestCluster.App1.Value))!.Running!;

        Assert.Equal((cluster.Day(firstSeen), isLowerBound), (running.FirstSeenAt, running.IsLowerBound));
    }

    [Fact]
    public async Task Base_image_has_the_end_of_life_of_its_release()
    {
        endOfLife.IsEnabled.Returns(true);
        endOfLife.GetAll(EolSubjectKindModel.Os, Ctx)
            .ReturnsForAnyArgs([TestEndOfLife.Info("debian", "12.4", "12", 2028),]);

        // the family is written "Debian" in the report
        Assert.Equal(new DateOnly(2028, 1, 1), (await Get(TestCluster.App1.Value))!.Os!.Eol?.EolFrom);
        Assert.Null((await Get(TestCluster.App2.Value))!.Os!.Eol);
    }

    [Fact]
    public async Task History_is_listed_oldest_first()
    {
        Snapshot first = TestSnapshots.Snapshot(TestSnapshots.Day(1), TestReports.Vulnerability());
        Snapshot second = TestSnapshots.Snapshot(
            TestSnapshots.Day(2),
            TestReports.Vulnerability(severity: Severities.Critical)
        ).ProcessDeltas(first);
        await history.UpsertSnapshotAsync(second, Ctx);
        await history.UpsertSnapshotAsync(first, Ctx);

        ImageVrHistoryDto dto = (await Get(TestReports.ImageDigest.Value))!.VrHistory!;

        Assert.Equal((1, 0), (dto.Latest.Critical, dto.Latest.High));
        Assert.Equal(
            [TestSnapshots.Day(1).Value, TestSnapshots.Day(2).Value,],
            dto.Details.Select(x => x.Moment)
        );
        Assert.Null((await Get(TestCluster.Web.Value))!.VrHistory);
    }

    private Task<ImageOverviewDto?> Get(string digest, string? namespaceName = null) =>
        Service().GetImageOverview(digest, namespaceName, Ctx);

    private ImageOverviewService Service() => new(
        new InMemoryResourceProvider<VulnerabilityReport, Digest>(cluster.VulnerabilityReports!),
        new InMemoryResourceProvider<ExposedSecretReport, Digest>(secrets),
        new InMemoryResourceProvider<SbomReport, Digest>(sboms),
        new InMemoryResourceProvider<ConfigAuditReport, Uid>(configAudits),
        history,
        cluster.CveEnrichment,
        endOfLife,
        cluster.DigestLifetimes
    );
}