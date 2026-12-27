using NSubstitute;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Models;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Services.Abstractions;
using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Models;
using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Home.Queries.Models;
using TrivyOperator.Dashboard.Application.Home.Queries.Services;
using TrivyOperator.Dashboard.Application.Home.Services;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Kubernetes.Queries.WatcherStates.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.Queries.WatcherStates.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Models;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterComplianceReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterConfigAuditReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterInfraAssessmentReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterRbacAssessmentReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterSbomReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ClusterVulnerabilityReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ConfigAuditReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.ExposedSecretReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.InfraAssessmentReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.RbacAssessmentReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.SbomReports.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Services.VulnerabilityReports.Abstractions;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Home.Queries.Services;

// every total is worked out by hand from the tables of TestCluster
public sealed class HomeServiceTests
{
    private static readonly int[] AllSeverities = [0, 1, 2, 3, 4,];

    private readonly TestCluster cluster = new();
    private readonly IEndOfLifeService endOfLife = Substitute.For<IEndOfLifeService>();
    private readonly IImageUpdatesService imageUpdates = Substitute.For<IImageUpdatesService>();
    private readonly IJobStatusRegistry jobs = Substitute.For<IJobStatusRegistry>();
    private readonly ITagTimelineReader tagTimelines = Substitute.For<ITagTimelineReader>();
    private readonly IWatcherStatusService watchers = Substitute.For<IWatcherStatusService>();

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    // since day -5: only the zlib one of the high and critical ones
    [Fact]
    public async Task New_vulnerabilities_are_the_ones_of_the_window()
    {
        HomeNewVulnerabilitiesDto dto = await Service().GetNewVulnerabilities(Since(-5), Ctx);

        Assert.Equal(new HomeTotalsDto(1, 1, 2, 2, 4), dto.Totals);
        HomeActiveVulnerabilityDto item = Assert.Single(dto.Items);
        Assert.Equal(("CVE-2026-0002", "zlib", 2), (item.VulnerabilityId, item.PackageName, item.Images));
        Assert.Equal(cluster.Day(-15), dto.FixTrackingStartedAt);
    }

    // CVE-2026-0004 is older than the recording: when it appeared is not known, so it is never new
    [Fact]
    public async Task Vulnerability_from_before_the_recording_is_never_new()
    {
        HomeNewVulnerabilitiesDto dto = await Service().GetNewVulnerabilities(Since(-100), Ctx);

        Assert.Equal(new HomeTotalsDto(2, 3, 3, 2, 5), dto.Totals);
        Assert.DoesNotContain(dto.Items, x => x.VulnerabilityId == "CVE-2026-0004");
    }

    [Fact]
    public async Task New_vulnerabilities_are_filtered_by_severity_and_namespace()
    {
        HomeService service = Service();

        Assert.Equal(
            new HomeTotalsDto(3, 3, 3, 2, 5),
            (await service.GetNewVulnerabilities(Since(-5) with { SeverityIds = AllSeverities, }, Ctx)).Totals
        );
        Assert.Equal(
            new HomeTotalsDto(2, 2, 2, 1, 3),
            (await service.GetNewVulnerabilities(
                Since(-5) with { SeverityIds = AllSeverities, Namespaces = ["team-a",], },
                Ctx
            )).Totals
        );
    }

    // the totals are of everything, also when the list is cut
    [Fact]
    public async Task Limit_cuts_only_the_list()
    {
        HomeNewVulnerabilitiesDto dto =
            await Service().GetNewVulnerabilities(Since(-100) with { Limit = 1, }, Ctx);

        Assert.Equal(3, dto.Totals.ActiveVulnerabilities);
        // two of them have two images: the worst one is first
        Assert.Equal("openssl", Assert.Single(dto.Items).PackageName);
    }

    [Fact]
    public async Task New_vulnerability_detail_has_its_packages_and_images()
    {
        HomeNewVulnerabilityDetailItemDto item =
            (await Service().GetNewVulnerabilityDetailed(" cve-2026-0001 ", Since(-100), Ctx)).Item!;

        Assert.Equal(("CVE-2026-0001", 0, true), (item.VulnerabilityId, item.SeverityId, item.IsKnownExploited));
        Assert.Equal((2, 2, 4), (item.Images, item.Namespaces, item.Workloads));
        Assert.Equal(["openssl", "libssl",], item.Packages.Select(x => x.PackageName));
        Assert.Equal([[0, 1,], [0,],], item.Packages.Select(x => x.ImageIndexes));
        Assert.Equal(["team/app:1.0.0", "team/app:2.0.0",], item.ImageNames);
    }

    [Theory]
    [InlineData("CVE-2026-0001", -5)]
    [InlineData("CVE-2026-9999", -100)]
    public async Task Vulnerability_that_is_not_new_has_a_note(string id, int since)
    {
        HomeNewVulnerabilityDetailDto dto = await Service().GetNewVulnerabilityDetailed(id, Since(since), Ctx);

        Assert.True(dto.IsAvailable);
        Assert.NotNull(dto.Note);
        Assert.Null(dto.Item);
    }

    // zlib was found with its fix: that is no news
    [Fact]
    public async Task New_fix_is_one_that_came_after_the_vulnerability()
    {
        HomeNewFixesDto dto = await Service().GetNewFixes(Since(-5), Ctx);

        Assert.Equal(new HomeTotalsDto(1, 1, 2, 2, 4), dto.Totals);
        HomeActiveVulnerabilityDto item = Assert.Single(dto.Items);
        Assert.Equal(("openssl", "3.0.1"), (item.PackageName, item.FixedVersion));
        Assert.Equal(cluster.Day(-2), item.FixAppearedAt);
        Assert.Empty((await Service().GetNewFixes(Since(-1), Ctx)).Items);
    }

    // the package without a fix is not in the detail
    [Fact]
    public async Task New_fix_detail_has_only_the_fixed_packages()
    {
        HomeNewFixDetailDto dto = await Service().GetNewFixDetailed("CVE-2026-0001", Since(-5), Ctx);

        Assert.Equal("openssl", Assert.Single(dto.Item!.Packages).PackageName);
        Assert.Null((await Service().GetNewFixDetailed("CVE-2026-0002", Since(-5), Ctx)).Item);
    }

    // all the severities count: exploited is worse than any score
    [Fact]
    public async Task Known_exploited_are_the_new_ones_first()
    {
        HomeKnownExploitedDto dto = await Service().GetKnownExploited(Since(-5), Ctx);

        Assert.Equal(new HomeTotalsDto(2, 3, 3, 2, 5), dto.Totals);
        Assert.Equal(1, dto.NewSinceCount);
        Assert.Equal(
            [("CVE-2026-0001", true, 2, 1, 2), ("CVE-2026-0004", false, 1, 1, 1),],
            dto.Items.Select(x => (x.VulnerabilityId, x.IsNewSince, x.Packages, x.FixablePackages, x.Images))
        );
    }

    [Fact]
    public async Task Known_exploited_detail_has_the_data_of_the_catalogs()
    {
        HomeKnownExploitedDetailItemDto item =
            (await Service().GetKnownExploitedDetailed("CVE-2026-0004", Since(-5), Ctx)).Item!;

        Assert.Equal((cluster.Day(-40), false), (item.ExploitedSince, item.IsNewSince));
        Assert.Null(item.KevDateAdded);
        Assert.Equal("linux", Assert.Single(item.Packages).PackageName);
        Assert.Null((await Service().GetKnownExploitedDetailed("CVE-2026-0002", Since(-5), Ctx)).Item);
    }

    // the node is in no namespace
    [Fact]
    public async Task Known_exploited_of_a_namespace()
    {
        HomeKnownExploitedDto dto =
            await Service().GetKnownExploited(Since(-5) with { Namespaces = ["team-b",], }, Ctx);

        Assert.Equal(new HomeTotalsDto(1, 2, 1, 1, 1), dto.Totals);
    }

    [Fact]
    public async Task Export_has_a_row_for_each_vulnerability_package_and_image()
    {
        HomeService service = Service();

        IReadOnlyList<HomeVulnerabilityRowDto> rows =
            (await service.GetNewVulnerabilitiesDenormalized(Since(-100), Ctx)).Items;

        Assert.Equal(
            [
                ("openssl", "team/app:1.0.0"),
                ("openssl", "team/app:2.0.0"),
                ("libssl", "team/app:1.0.0"),
                ("zlib", "team/app:1.0.0"),
                ("zlib", "team/web:1.0.0"),
            ],
            rows.Select(x => (x.PackageName, x.ImageName))
        );
        // each image its own version
        Assert.Equal([["1.2.0",], ["1.1.0",],], rows.Skip(3).Select(x => x.InstalledVersions));
        Assert.Equal(["team-a", "team-b",], rows[0].NamespaceNames);
        Assert.Equal(2, (await service.GetNewFixesDenormalized(Since(-5), Ctx)).Items.Count);
        Assert.Equal(4, (await service.GetKnownExploitedDenormalized(Since(-5), Ctx)).Items.Count);
    }

    [Fact]
    public async Task Fix_waiting_is_listed_from_the_oldest_fix()
    {
        HomeFixWaitingDto dto = await Service().GetFixWaiting(Since(-5), Ctx);

        Assert.Equal(new HomeTotalsDto(3, 3, 4, 2, 6), dto.Totals);
        Assert.Equal(["linux", "openssl", "zlib",], dto.Items.Select(x => x.PackageName));
    }

    // since when is not known: after the known ones, not as the oldest
    [Fact]
    public async Task Fix_with_an_unknown_moment_is_last()
    {
        cluster.Timelines.Remove(TestCluster.Key(4, "linux"));

        HomeFixWaitingDto dto = await Service().GetFixWaiting(Since(-5), Ctx);

        Assert.Equal(["openssl", "zlib", "linux",], dto.Items.Select(x => x.PackageName));
    }

    [Fact]
    public async Task Fix_waiting_detail_has_only_the_fixable_packages()
    {
        HomeFixWaitingDetailItemDto item =
            (await Service().GetFixWaitingDetailed("CVE-2026-0002", Since(-5), Ctx)).Item!;

        HomeFixWaitingPackageDto package = Assert.Single(item.Packages);
        Assert.Equal(["1.1.0", "1.2.0",], package.InstalledVersions);
        Assert.Equal("1.2.1", package.FixedVersion);
        Assert.Null((await Service().GetFixWaitingDetailed("CVE-2026-0003", Since(-5), Ctx)).Item);
    }

    // 12.4 and 12.5 are both the release 12
    [Fact]
    public async Task Base_images_are_grouped_by_release_with_the_ended_ones_first()
    {
        UseEndOfLife();

        HomeBaseOsDto dto = await Service().GetBaseOs(Since(-5), Ctx);

        Assert.Equal(
            [
                ("debian", "11", (bool?)true, 1, 1, 1),
                ("debian", "12", false, 2, 2, 4),
                ("ubuntu", "22.04", null, 1, 0, 1),
            ],
            dto.Items.Select(x => (x.Family, x.Version, x.IsEol, x.Images, x.Namespaces, x.Workloads))
        );
        Assert.Equal(["Ok", "Ok", "Pending",], dto.Items.Select(x => x.Status));
    }

    [Fact]
    public async Task Base_image_export_has_a_row_for_each_namespace()
    {
        UseEndOfLife();

        IReadOnlyList<HomeBaseOsImageRowDto> rows = (await Service().GetBaseOsImages(Ctx)).Items;

        Assert.Equal(
            [
                ("team/app", "1.0.0", "team-a"),
                ("team/app", "1.0.0", "team-b"),
                ("team/app", "2.0.0", "team-a"),
                ("team/web", "1.0.0", "team-b"),
                ("team/app", "1.0.0", null),
            ],
            rows.Select(x => (x.ImageName, x.ImageTag, x.NamespaceName))
        );
        Assert.Equal(new DateOnly(2024, 1, 1), rows[3].OsEolFrom);
    }

    // "evaluated" are the resources of the same kind: a Service cannot fail a check of a workload
    [Fact]
    public async Task Failing_checks_are_counted_against_the_resources_of_their_kind()
    {
        cluster.AddAssessments();

        HomeFailingChecksDto dto = await Service().GetFailingChecks(Since(-5), Ctx);

        Assert.Equal(3, dto.TotalChecks);
        Assert.Equal(
            [
                ("RbacAssessment", "KSV-0041", 1, 2, 0, true),
                ("ConfigAudit", "KSV-0014", 2, 3, 2, false),
                ("ConfigAudit", "KSV-0100", 1, 1, 1, false),
            ],
            dto.Items.Select(x =>
                (x.Family, x.CheckId, x.Resources, x.Evaluated, x.Namespaces, x.HasClusterScopedResources)
            )
        );
    }

    [Fact]
    public async Task Failing_checks_of_a_namespace_are_counted_against_its_resources()
    {
        cluster.AddAssessments();

        HomeFailingChecksDto dto = await Service().GetFailingChecks(
            Since(-5) with { Namespaces = ["team-a",], SeverityIds = AllSeverities, },
            Ctx
        );

        Assert.Equal(
            [("KSV-0014", 1, 2), ("KSV-0100", 1, 1), ("KSV-0001", 1, 2),],
            dto.Items.Select(x => (x.CheckId, x.Resources, x.Evaluated))
        );
    }

    [Fact]
    public async Task Failing_check_detail_has_the_resources_and_the_part_of_each_namespace()
    {
        cluster.AddAssessments();

        HomeFailingCheckDetailItemDto item =
            (await Service().GetFailingCheckDetailed("ConfigAudit", "KSV-0014", Since(-5), Ctx)).Item!;

        Assert.Equal((2, 3), (item.Resources, item.Evaluated));
        Assert.Equal(
            [("team-a", 1, 2), ("team-b", 1, 1),],
            item.ByNamespace.Select(x => (x.NamespaceName!, x.Resources, x.Evaluated))
        );
        Assert.Equal(
            [("ReplicaSet", "app"), ("StatefulSet", "db"),],
            item.Rows.Select(x => (x.ResourceKind, x.ResourceName))
        );
        Assert.Null((await Service().GetFailingCheckDetailed("RbacAssessment", "KSV-0014", Since(-5), Ctx)).Item);
    }

    [Fact]
    public async Task Oldest_images_count_each_vulnerability_once()
    {
        HomeOldestImagesDto dto = await Service().GetOldestImages(Since(-5), Ctx);

        Assert.Equal(cluster.Day(-50), dto.HistoryStartedAt);
        Assert.Equal(
            [
                ("team/app", "1.0.0", 2, 2, 1, (int?)0),
                ("team/app", "2.0.0", 1, 1, 1, 0),
                ("team/web", "1.0.0", 1, 1, 0, 1),
            ],
            dto.Items.Select(x => (x.Repository, x.Tag, x.VulnerabilityIds, x.FixableVulnerabilityIds,
                    x.KnownExploitedVulnerabilityIds, x.HighestSeverityId)
            )
        );
        Assert.Equal((3, 2), (dto.Items[0].Workloads, dto.Items[0].Namespaces));
    }

    [Fact]
    public async Task Image_updates_with_the_worst_published_fixes_are_first()
    {
        UseImageUpdates(
            Update(TestCluster.Web, newerMinor: "1.1.0"),
            Update(TestCluster.App1, newerPatch: "1.0.1"),
            Update(TestCluster.App2, tagState: TagDigestState.Moved),
            // checked, but it does not run any more
            Update(new Digest("sha256:gone"), newerPatch: "9.9.9")
        );

        HomeImageUpdatesDto dto = await Service().GetImageUpdates(Since(-5), Ctx);

        Assert.Equal((3, 3, 0), (dto.Total, dto.Checked, dto.Failed));
        Assert.Equal(
            (1, 1, 1, 1),
            (dto.WithNewerPatch, dto.WithNewerPatchAndFix, dto.WithNewerMinor, dto.RebuiltUpstream)
        );
        Assert.Equal(
            [TestCluster.App1.Value, TestCluster.App2.Value, TestCluster.Web.Value,],
            dto.Items.Select(x => x.Digest)
        );
        Assert.Equal(
            [new HomeImageUpdateSeverityCountDto(0, 1), new HomeImageUpdateSeverityCountDto(1, 1),],
            dto.Items[0].FixPublished
        );
    }

    // the new build of the tag runs already, only its scan is missing: nothing to update
    [Fact]
    public async Task Rebuilt_tag_that_waits_for_a_rescan_is_not_counted_as_rebuilt()
    {
        UseImageUpdates(
            Update(TestCluster.App1, tagState: TagDigestState.Moved),
            Update(TestCluster.App2, tagState: TagDigestState.Moved) with { AwaitingRescan = true, }
        );

        Assert.Equal(1, (await Service().GetImageUpdates(Since(-5), Ctx)).RebuiltUpstream);
    }

    [Fact]
    public async Task Image_without_news_is_counted_and_not_listed()
    {
        UseImageUpdates(
            Update(TestCluster.App1, status: ImageUpdateStatus.Pending),
            Update(TestCluster.App2, status: ImageUpdateStatus.Error),
            Update(TestCluster.Web, status: ImageUpdateStatus.Excluded)
        );

        HomeImageUpdatesDto dto = await Service().GetImageUpdates(Since(-5), Ctx);
        HomeImageUpdatesDto teamA =
            await Service().GetImageUpdates(Since(-5) with { Namespaces = ["team-a",], }, Ctx);

        Assert.Empty(dto.Items);
        Assert.Equal((3, 0, 1, 1, 1), (dto.Total, dto.Checked, dto.Pending, dto.Failed, dto.NotChecked));
        Assert.Equal((2, 0), (teamA.Total, teamA.NotChecked));
    }

    // app:1.0.0 was rebuilt upstream yesterday; app:latest runs with two builds; web:1.0.0 has no news
    [Fact]
    public async Task Tag_drift_counts_the_rebuilds_of_the_window()
    {
        UseTagTimelines();

        HomeTagDriftDto dto = await Service().GetTagDrift(Since(-5), Ctx);

        Assert.Equal((2, 3, 2, 2), (dto.Lanes, dto.Drifts, dto.FloatingDrifts, dto.FoundByRegistry));
        Assert.Equal((1, 1, 0), (dto.UpstreamAhead, dto.MixedRunning, dto.AwaitingRescan));
        Assert.Equal(
            [
                new HomeTagDriftDayDto(DateOnly.FromDateTime(cluster.Day(-2)), 1, 1, 0),
                new HomeTagDriftDayDto(DateOnly.FromDateTime(cluster.Day(-1)), 2, 1, 2),
            ],
            dto.Days
        );
        // the tag with two builds running is the most urgent
        Assert.Equal(
            [("latest", 2, 1), ("1.0.0", 1, 3),],
            dto.Items.Select(x => (x.Tag, x.DriftsInRange, x.Workloads))
        );
    }

    [Fact]
    public async Task Tag_drift_asks_only_for_the_images_of_the_namespaces()
    {
        UseTagTimelines();

        await Service().GetTagDrift(Since(-5) with { Namespaces = ["team-b",], }, Ctx);

        await tagTimelines.Received(1).Read(
            Arg.Is<IReadOnlySet<Digest>>(x => x.SetEquals(new[] { TestCluster.App1, TestCluster.Web, })),
            Arg.Any<CancellationToken>()
        );
    }

    [Fact]
    public async Task Exposed_secrets_are_counted_by_image_and_type()
    {
        UseSecrets();

        HomeExposedSecretsDto dto = await Service().GetExposedSecrets(Since(-5), Ctx);

        Assert.Equal((3, 2, 4), (dto.ImagesScanned, dto.TotalImages, dto.TotalSecrets));
        Assert.Equal(TestSnapshots.Day(3).Value, dto.LastScanAt);
        // one critical is before three high ones
        Assert.Equal([(0, 1), (1, 3),], dto.Items.Select(x => (x.SeverityId, x.SecretCount)));
        Assert.Equal(
            [("token", 1, 2), ("password", 1, 1),],
            dto.Items[1].ByType.Select(x => (x.Type, x.SeverityId, x.Count))
        );
    }

    // the image is shared: only the workloads of the namespace are counted
    [Fact]
    public async Task Exposed_secrets_of_a_namespace()
    {
        UseSecrets();

        HomeExposedSecretsDto dto =
            await Service().GetExposedSecrets(Since(-5) with { Namespaces = ["team-b",], }, Ctx);

        Assert.Equal((2, 1), (dto.ImagesScanned, dto.TotalImages));
        HomeExposedSecretImageDto image = Assert.Single(dto.Items);
        Assert.Equal((1, 1), (image.Workloads, image.Namespaces));
        Assert.Equal(["team-b",], image.NamespaceNames);
    }

    [Theory]
    [InlineData(null, "c-newest")]
    [InlineData("team-b", "b-new")]
    public async Task Exposed_secrets_name_the_image_by_its_newest_workload(string? namespaceName, string tag)
    {
        cluster.ExposedSecretReports =
        [
            TestReports.ExposedSecretReport(
                occurrences:
                [
                    TestReports.Occurrence(TestReports.Image(tag: "b-old"), "team-b", createdAt: TestSnapshots.Day(1)),
                    TestReports.Occurrence(TestReports.Image(tag: "b-new"), "team-b", createdAt: TestSnapshots.Day(2)),
                    TestReports.Occurrence(
                        TestReports.Image(tag: "c-newest"),
                        "team-c",
                        createdAt: TestSnapshots.Day(3)
                    ),
                ],
                secrets: TestReports.Secret()
            ),
        ];

        HomeExposedSecretsDto dto = await Service().GetExposedSecrets(
            Since(-5) with { Namespaces = namespaceName is null ? [] : [namespaceName,], },
            Ctx
        );

        Assert.Equal(tag, Assert.Single(dto.Items).Tag);
    }

    [Fact]
    public async Task Compliance_is_the_part_of_the_passed_controls()
    {
        cluster.ClusterComplianceReports =
        [
            TestReports.ClusterComplianceReport("pss", 0, 0),
            TestReports.ClusterComplianceReport("cis", 3, 1),
        ];

        HomeComplianceDto dto = await Service().GetCompliance(Ctx);

        // nothing was checked: that is not 0 percent, and not 100
        Assert.Equal([("cis", 75.0), ("pss", (double?)null),], dto.Items.Select(x => (x.Name, x.PassPercent)));
    }

    [Fact]
    public async Task Worst_controls_have_the_most_failures()
    {
        ClusterComplianceReport report = TestReports.ClusterComplianceReport(
            "cis",
            1,
            3,
            ("1.1", Severities.Low, 5),
            ("1.2", Severities.High, 5),
            ("1.3", Severities.Critical, 0),
            ("1.4", Severities.Medium, 9)
        );
        cluster.ClusterComplianceReports = [report,];

        HomeComplianceWorstControlsDto dto =
            await Service().GetComplianceWorstControls(report.Id.Value, Since(-5) with { Limit = 2, }, Ctx);

        Assert.Equal(3, dto.TotalFailingControls);
        Assert.Equal(["1.4", "1.2",], dto.Items.Select(x => x.ControlId));
        Assert.False((await Service().GetComplianceWorstControls("unknown", Since(-5), Ctx)).IsAvailable);
    }

    [Fact]
    public async Task Package_hotspots_have_the_most_vulnerabilities()
    {
        HomePackageHotspotsDto dto =
            await Service().GetPackageHotspots(Since(-5) with { SeverityIds = AllSeverities, }, Ctx);

        Assert.Equal(
            [("zlib", 2, 1, 2), ("curl", 1, 0, 2), ("openssl", 1, 1, 2), ("libssl", 1, 0, 1), ("linux", 1, 1, 1),],
            dto.Items.Select(x => (x.PackageName, x.VulnerabilityIds, x.FixableVulnerabilityIds, x.Images))
        );
    }

    // without a score there is nothing to place
    [Theory]
    [InlineData(null, "0001 0002 0004")]
    [InlineData(0.5, "0001 0002")]
    [InlineData(1.0, "")]
    public async Task Epss_has_the_vulnerabilities_with_a_score(double? minimum, string expected)
    {
        HomeReachEpssDto dto = await Service().GetReachEpss(
            Since(-5) with { SeverityIds = AllSeverities, },
            minimum,
            Ctx
        );

        Assert.Equal(expected, string.Join(' ', dto.Items.Select(x => x.VulnerabilityId[^4..])));
    }

    [Fact]
    public async Task Namespaces_are_of_the_images_and_of_the_assessments()
    {
        cluster.ConfigAuditReports = [TestReports.Assessment<ConfigAuditReport>("team-z"),];
        cluster.ClusterRbacAssessmentReports =
            [TestReports.Assessment<ClusterRbacAssessmentReport>(string.Empty),];

        Assert.Equal(["team-a", "team-b", "team-z",], await Service().GetNamespaces(Ctx));
    }

    [Fact]
    public async Task Health_shows_the_watchers_that_have_a_problem()
    {
        watchers.GetWatcherStatusDtos().ReturnsForAnyArgs(
            [
                new WatcherStatusDto { KubernetesObjectType = "one", Status = "Green", },
                new WatcherStatusDto { KubernetesObjectType = "two", Status = "Red", NamespaceName = "", },
                new WatcherStatusDto { KubernetesObjectType = "three", Status = "Yellow", NamespaceName = "team-a", },
            ]
        );

        HomeDataHealthDto dto = await Service().GetDataHealth(Ctx);

        Assert.Equal((3, 1), (dto.WatchersTotal, dto.WatchersOk));
        Assert.Equal(
            [("two", null), ("three", "team-a"),],
            dto.WatcherIssues.Select(x => (x.KubernetesObjectType, x.NamespaceName))
        );
        Assert.Equal((cluster.Day(-50), cluster.Day(-15)), (dto.HistoryStartedAt, dto.FixTrackingStartedAt));
    }

    [Fact]
    public async Task Health_shows_the_oldest_and_newest_scan_of_the_enabled_reports()
    {
        cluster.VulnerabilityReports =
        [
            TestReports.VulnerabilityReport(TestCluster.App1, lastSeenAt: TestSnapshots.Day(1)),
            TestReports.VulnerabilityReport(TestCluster.App2, lastSeenAt: TestSnapshots.Day(3)),
        ];
        cluster.ConfigAuditReports = [];

        HomeDataHealthDto dto = await Service().GetDataHealth(Ctx);

        Assert.Equal(
            [
                new HomeReportFreshnessDto(
                    "VulnerabilityReport",
                    2,
                    TestSnapshots.Day(1).Value,
                    TestSnapshots.Day(3).Value
                ),
                new HomeReportFreshnessDto("ConfigAuditReport", 0, null, null),
            ],
            dto.Reports
        );
    }

    [Fact]
    public async Task Health_counts_the_errors_of_the_sources()
    {
        HomeDataHealthDto dto = await Service().GetDataHealth(Ctx);

        Assert.Equal(
            [("KEV", true, 1), ("EPSS", true, 1), ("EUVD", true, 1), ("EOL", false, 0),],
            dto.Sources.Select(x => (x.Source, x.IsEnabled, x.ErrorCount))
        );
    }

    // one line for a group: its worst state, and the oldest success
    [Fact]
    public async Task Health_shows_a_group_of_jobs_as_its_worst_one()
    {
        DateTime moment = TestReports.Moment.Value;
        jobs.GetAll().Returns(
            [
                Job("b1", "b", JobState.Ok, moment, null),
                Job("b2", "b", JobState.Failed, moment.AddHours(-2), "made-up failure"),
                Job("a", "a", JobState.Ok, moment, null),
            ]
        );

        IReadOnlyList<HomeJobStatusDto> result = (await Service().GetDataHealth(Ctx)).Jobs;

        Assert.Equal([("a", "Ok", 1), ("b", "Failed", 2),], result.Select(x => (x.Name, x.State, x.Members)));
        Assert.Equal(("b2: made-up failure", moment.AddHours(-2)), (result[1].LastError, result[1].LastSuccessAt));
        Assert.Equal("made-up summary", result[0].Summary);
    }

    // a widget says why it is empty: zero must not be read as "all is well"
    [Fact]
    public async Task Widgets_say_when_their_data_is_not_available()
    {
        cluster.VulnerabilityReports = null;
        cluster.ClusterVulnerabilityReports = null;
        HomeService service = Service();
        HomeFilter filter = Since(-5);

        (bool IsAvailable, string? Reason)[] widgets =
        [
            Result(await service.GetNewVulnerabilities(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetNewFixes(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetKnownExploited(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetFixWaiting(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetBaseOs(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetFailingChecks(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetOldestImages(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetImageUpdates(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetTagDrift(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetExposedSecrets(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetCompliance(Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetPackageHotspots(filter, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
            Result(await service.GetReachEpss(filter, null, Ctx), x => (x.IsAvailable, x.UnavailableReason)),
        ];

        Assert.All(widgets, x => Assert.Equal((false, true), (x.IsAvailable, x.Reason?.Contains("not") == true ||
                                                                          x.Reason?.StartsWith("No ") == true)
            )
        );
    }

    [Fact]
    public async Task Widgets_say_which_feature_is_disabled()
    {
        cluster.History.IsEnabled.Returns(false);
        cluster.CveEnrichment.IsEnabled.Returns(false);
        cluster.DigestLifetimes = cluster.NewLifetimes(false);
        HomeService service = Service();
        HomeFilter filter = Since(-5);

        Assert.Contains("history", (await service.GetNewVulnerabilities(filter, Ctx)).UnavailableReason);
        Assert.Contains("history", (await service.GetNewFixes(filter, Ctx)).UnavailableReason);
        Assert.Contains("CVE enrichment", (await service.GetKnownExploited(filter, Ctx)).UnavailableReason);
        Assert.Contains("CVE enrichment", (await service.GetReachEpss(filter, null, Ctx)).UnavailableReason);
        Assert.Contains("End of life", (await service.GetBaseOs(filter, Ctx)).UnavailableReason);
        Assert.Contains("Digest lifetimes", (await service.GetOldestImages(filter, Ctx)).UnavailableReason);
        Assert.Contains("Image updates", (await service.GetImageUpdates(filter, Ctx)).UnavailableReason);
        // it needs only the reports
        Assert.Equal(3, (await service.GetFixWaiting(filter, Ctx)).Items.Count);
    }

    [Fact]
    public async Task Empty_cluster_has_zeros_and_no_errors()
    {
        cluster.VulnerabilityReports = [];
        cluster.ClusterVulnerabilityReports = [];
        cluster.ExposedSecretReports = [];
        cluster.ConfigAuditReports = [];
        cluster.ClusterComplianceReports = [];
        UseEndOfLife();
        UseImageUpdates();
        tagTimelines.IsEnabled.Returns(true);
        tagTimelines.Read(null!, Ctx).ReturnsForAnyArgs(TagTimelines.None);
        HomeService service = Service();
        HomeFilter filter = Since(-5);
        HomeTotalsDto zero = new(0, 0, 0, 0, 0);

        Assert.Equal((true, zero), Totals(await service.GetNewVulnerabilities(filter, Ctx)));
        Assert.Equal(zero, (await service.GetNewFixes(filter, Ctx)).Totals);
        Assert.Equal(zero, (await service.GetKnownExploited(filter, Ctx)).Totals);
        Assert.Equal(zero, (await service.GetFixWaiting(filter, Ctx)).Totals);
        Assert.Empty((await service.GetBaseOs(filter, Ctx)).Items);
        Assert.Empty((await service.GetFailingChecks(filter, Ctx)).Items);
        Assert.Empty((await service.GetOldestImages(filter, Ctx)).Items);
        Assert.Equal(0, (await service.GetImageUpdates(filter, Ctx)).Total);
        Assert.Equal((true, 0), Result(await service.GetTagDrift(filter, Ctx), x => (x.IsAvailable, x.Lanes)));
        Assert.Null((await service.GetExposedSecrets(filter, Ctx)).LastScanAt);
        Assert.Empty((await service.GetCompliance(Ctx)).Items);
        Assert.Empty((await service.GetPackageHotspots(filter, Ctx)).Items);
        Assert.Empty((await service.GetReachEpss(filter, null, Ctx)).Items);
        Assert.Empty(await service.GetNamespaces(Ctx));

        static (bool, HomeTotalsDto) Totals(HomeNewVulnerabilitiesDto dto) => (dto.IsAvailable, dto.Totals);
    }

    private HomeFilter Since(int days) => new(cluster.Day(days), null, null, 100);

    private HomeService Service()
    {
        HomeReportSources sources = cluster.Sources();
        IVulnerabilityReportService vulnerabilities = Substitute.For<IVulnerabilityReportService>();
        vulnerabilities.IsEnabled.Returns(true);
        IConfigAuditReportService configAudits = Substitute.For<IConfigAuditReportService>();
        configAudits.IsEnabled.Returns(true);

        return new HomeService(
            sources,
            new ActiveVulnerabilityTableCache(),
            cluster.TableBuilder(),
            new HomeAssessmentReportsLoader(sources),
            new HomeEnabledReports(
                vulnerabilities,
                Substitute.For<IClusterVulnerabilityReportService>(),
                configAudits,
                Substitute.For<IClusterConfigAuditReportService>(),
                Substitute.For<IRbacAssessmentReportService>(),
                Substitute.For<IClusterRbacAssessmentReportService>(),
                Substitute.For<IInfraAssessmentReportService>(),
                Substitute.For<IClusterInfraAssessmentReportService>(),
                Substitute.For<IExposedSecretReportService>(),
                Substitute.For<ISbomReportService>(),
                Substitute.For<IClusterSbomReportService>(),
                Substitute.For<IClusterComplianceReportService>()
            ),
            cluster.History,
            cluster.DigestLifetimes,
            tagTimelines,
            cluster.CveEnrichment,
            endOfLife,
            imageUpdates,
            watchers,
            jobs
        );
    }

    private void UseEndOfLife()
    {
        endOfLife.IsEnabled.Returns(true);
        endOfLife.GetAll(EolSubjectKindModel.Os, Ctx).ReturnsForAnyArgs(
            [
                TestEndOfLife.Info("debian", "12.4", "12", 2028),
                TestEndOfLife.Info("debian", "12.5", "12", 2028),
                TestEndOfLife.Info("debian", "11", "11", 2024, true),
            ]
        );
    }

    private void UseImageUpdates(params ImageUpdateInfoDto[] updates)
    {
        imageUpdates.IsEnabled.Returns(true);
        imageUpdates.GetAll(Ctx).ReturnsForAnyArgs(updates);
    }

    private void UseSecrets() => cluster.ExposedSecretReports =
    [
        TestReports.ExposedSecretReport(
            TestCluster.App1,
            [TestReports.Occurrence(), TestReports.Occurrence(namespaceName: "team-b"),],
            TestSnapshots.Day(1),
            TestReports.Secret("token"),
            TestReports.Secret("token", target: "/app/other"),
            TestReports.Secret("password")
        ),
        TestReports.ExposedSecretReport(
            TestCluster.App2,
            secrets: TestReports.Secret("token", Severities.Critical)
        ),
        TestReports.ExposedSecretReport(
            TestCluster.Web,
            [TestReports.Occurrence(namespaceName: "team-b"),],
            TestSnapshots.Day(3)
        ),
    ];

    private void UseTagTimelines()
    {
        Digest rebuilt = new("sha256:rebuilt");
        TagTimeline[] timelines =
        [
            Timeline(
                "team/app:1.0.0",
                [Build(TestCluster.App1, -6, isRunning: true), Build(rebuilt, -1, DriftSource.Registry, true),],
                isUpstreamAhead: true
            ),
            Timeline(
                "team/app:latest",
                [
                    Build(TestCluster.App2, -30, isRunning: true),
                    Build(new Digest("sha256:second"), -2, DriftSource.Cluster, true),
                    Build(new Digest("sha256:third"), -1, DriftSource.Registry, true),
                ],
                true,
                isMixed: true
            ),
            // rebuilt before the window
            Timeline("team/web:1.0.0", [Build(TestCluster.Web, -20, DriftSource.Cluster, true, true),]),
        ];
        tagTimelines.IsEnabled.Returns(true);
        tagTimelines.Read(null!, Ctx).ReturnsForAnyArgs(
            new TagTimelines(
                DateOnly.FromDateTime(cluster.Day(-6)),
                cluster.At(-50),
                timelines.ToDictionary(x => x.Tag)
            )
        );
    }

    private static TagTimeline Timeline(
        string image,
        TagBuild[] builds,
        bool isFloating = false,
        bool isUpstreamAhead = false,
        bool isMixed = false
    )
    {
        string[] parts = image.Split(':');

        return new TagTimeline(
            new ImageTagKey(
                new ImageRepositoryKey(new ImageRegistry("registry.example.com"), new ImageRepository(parts[0])),
                new ImageTag(parts[1])
            ),
            isFloating,
            builds,
            builds[^1],
            isUpstreamAhead,
            isMixed,
            false
        );
    }

    private TagBuild Build(
        Digest digest,
        int firstSeen,
        DriftSource foundBy = DriftSource.Cluster,
        bool isDrift = false,
        bool isRunning = false
    ) => new(
        digest,
        new HashSet<Digest> { digest, },
        cluster.At(firstSeen),
        foundBy,
        null,
        null,
        null,
        null,
        isRunning,
        isDrift,
        false
    );

    private static ImageUpdateInfoDto Update(
        Digest digest,
        ImageUpdateStatus status = ImageUpdateStatus.Checked,
        TagDigestState tagState = TagDigestState.Current,
        string? newerPatch = null,
        string? newerMinor = null
    ) => new(
        "registry.example.com",
        "team/app",
        "1.0.0",
        digest.Value,
        status,
        null,
        tagState,
        null,
        NewerTagState.None,
        newerPatch,
        newerMinor,
        null,
        null,
        null,
        [],
        0,
        null,
        null,
        false
    );

    private static JobStatus Job(string name, string group, JobState state, DateTime? lastSuccess, string? error) =>
        new(
            name,
            group,
            TimeSpan.FromMinutes(1),
            state,
            null,
            null,
            lastSuccess,
            null,
            "made-up summary",
            error,
            error is null ? 0 : 1
        );

    private static TResult Result<TDto, TResult>(TDto dto, Func<TDto, TResult> select) => select(dto);
}