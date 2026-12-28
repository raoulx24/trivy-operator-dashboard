using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.History.VulnerabilityReportsHistory.Retention;
using TrivyOperator.Dashboard.Application.Home.Queries.Models;
using TrivyOperator.Dashboard.Application.Home.Queries.Services;
using TrivyOperator.Dashboard.Application.Home.Services;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Entities;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Home.Queries.Services;

// the days are looked up by their date, never by position: the test may run at midnight
//
// image  snapshots (day: vulnerabilities)
// app1   -4: 0003; -2: + 0001 critical, 0001 high, 0002
// app2   -3: 0003; -1: + 0001 critical, 0005 medium, 0009 (which no image has now)
// gone   -4: 0003; -2: + 0002, 0004; it does not run any more
public sealed class HomeTimelineServiceTests : IAsyncLifetime
{
    private static readonly int[] AllSeverities = [0, 1, 2, 3, 4,];
    private static readonly Digest Gone = new($"sha256:{new string('d', 64)}");

    private readonly TestCluster cluster = new();
    private readonly HomeFilter filter = new(DateTime.MinValue, null, null, 100);
    private readonly InMemoryVulnerabilityReportsHistoryStore history = new();

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        Vulnerability old = TestCluster.Vulnerability(3, "curl", Severities.Low, "8.0.0");
        Vulnerability critical = TestCluster.Vulnerability(1, "openssl", Severities.Critical, "3.0.0");
        Vulnerability high = TestCluster.Vulnerability(1, "libssl", Severities.High, "3.0.0");
        Vulnerability zlib = TestCluster.Vulnerability(2, "zlib", Severities.High, "1.2.0");
        Vulnerability kernel = TestCluster.Vulnerability(4, "linux", Severities.High, "6.1");
        Vulnerability medium = TestCluster.Vulnerability(5, "zlib", Severities.Medium, "1.1.0");
        Vulnerability solved = TestCluster.Vulnerability(9, "bash", Severities.High, "5.0.0");
        await Record(TestCluster.App1, "team-a", (-4, [old,]), (-2, [old, critical, high, zlib,]));
        await Record(TestCluster.App2, "team-a", (-3, [old,]), (-1, [old, critical, medium, solved,]));
        await Record(Gone, "team-b", (-4, [old,]), (-2, [old, zlib, kernel,]));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // one vulnerability in several images is one on that day; what is solved now is not shown
    [Fact]
    public async Task Added_vulnerabilities_are_counted_once_a_day()
    {
        HomeHistoryDriftDto dto = await Service().GetHistoryDrift(7, filter, Ctx);

        Assert.Equal((3, new HomeSeverityCountsDto(1, 2, 0, 0, 0), 2), Drift(dto, -2));
        Assert.Equal((1, new HomeSeverityCountsDto(1, 0, 0, 0, 0), 1), Drift(dto, -1));
    }

    // the first scan finds everything at once: that is no change
    [Fact]
    public async Task First_snapshot_is_not_a_change()
    {
        HomeHistoryDriftDto dto =
            await Service().GetHistoryDrift(7, filter with { SeverityIds = AllSeverities, }, Ctx);

        Assert.Equal(0, Drift(dto, -4).Added);
        Assert.Equal(0, Drift(dto, -3).Added);
        Assert.Equal(3, Drift(dto, -2).Added);
        Assert.Equal(2, Drift(dto, -1).Added);
    }

    // CVE-2026-0004 was added only in the image that is gone, but a node still has it
    [Fact]
    public async Task Images_that_do_not_run_are_counted_when_asked()
    {
        HomeFilter withGone = filter with { ActiveImagesOnly = false, };

        Assert.Equal(4, Drift(await Service().GetHistoryDrift(7, withGone, Ctx), -2).Added);
        // the node is in no namespace
        Assert.Equal(
            3,
            Drift(await Service().GetHistoryDrift(7, withGone with { Namespaces = ["team-b",], }, Ctx), -2).Added
        );
    }

    [Fact]
    public async Task Window_has_every_day_until_today()
    {
        HomeHistoryDriftDto dto = await Service().GetHistoryDrift(3, filter, Ctx);

        Assert.Equal(dto.From, dto.Days[0].Day);
        Assert.Equal(3, dto.Days.Count);
        Assert.All(dto.Days.Skip(1).Zip(dto.Days), x => Assert.Equal(x.First.Day, x.Second.Day.AddDays(1)));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-5, 1)]
    [InlineData(1, 1)]
    [InlineData(100000, 366)]
    // not asked: as long as the history is kept
    [InlineData(null, 60)]
    public async Task Number_of_days_is_limited(int? days, int expected) =>
        Assert.Equal(expected, (await Service().GetHistoryDrift(days, filter, Ctx)).Days.Count);

    // the pivot table counts packages, for each image and moment
    [Fact]
    public async Task Normalized_changes_point_to_their_images_and_vulnerabilities()
    {
        HomeHistoryDriftNormalizedDto dto = await Service().GetHistoryDriftNormalized(7, filter, Ctx);

        Assert.Equal(
            [("CVE-2026-0001", 0), ("CVE-2026-0001", 1), ("CVE-2026-0002", 1),],
            dto.Pairs.Select(x => (x.VulnerabilityId, x.SeverityId))
        );
        Assert.Equal([cluster.Day(-2), cluster.Day(-1),], dto.Entries.Select(x => x.AddedAt));
        Assert.Equal(
            [TestCluster.App1.Value, TestCluster.App2.Value,],
            dto.Entries.Select(x => dto.Images[x.ImageIndex].Digest)
        );
        Assert.Equal([0, 1, 2,], dto.Entries[0].Pairs.Select(x => x.PairIndex));
        Assert.Equal([new HomePivotPairCountDto(0, 1),], dto.Entries[1].Pairs);
        Assert.Equal(["team-a",], dto.NamespaceNames);
    }

    [Fact]
    public async Task New_images_are_shown_with_what_they_brought()
    {
        HomeNewImagesDto dto = await Service().GetNewImages(7, filter with { SeverityIds = AllSeverities, }, Ctx);

        Assert.Equal(cluster.Day(-50), dto.HistoryStartedAt);
        Assert.Equal(
            new HomeNewImagesDayDto(Date(-2), 1, 2, new HomeSeverityCountsDto(1, 0, 0, 1, 0), 1),
            dto.Days.Single(x => x.Day == Date(-2))
        );
        Assert.Equal(
            new HomeNewImagesDayDto(Date(-1), 1, 3, new HomeSeverityCountsDto(0, 1, 1, 1, 0), 0),
            dto.Days.Single(x => x.Day == Date(-1))
        );
        Assert.Equal(2, dto.Days.Sum(x => x.Images));
    }

    [Fact]
    public async Task Normalized_new_images_are_listed_from_the_oldest()
    {
        HomeNewImagesNormalizedDto dto = await Service().GetNewImagesNormalized(7, filter, Ctx);

        Assert.Equal([TestCluster.App2.Value, TestCluster.Web.Value,], dto.Images.Select(x => x.Digest));
        Assert.Equal(["CVE-2026-0001", "CVE-2026-0002",], dto.Pairs.Select(x => x.VulnerabilityId));
        Assert.Equal([[0,], [1,],], dto.Images.Select(x => x.NamespaceIndexes));
        Assert.Equal([new HomePivotPairCountDto(1, 1),], dto.Images[1].Pairs);
    }

    [Fact]
    public async Task New_vulnerabilities_are_summed_by_day()
    {
        HomeNewVulnerabilitiesSummaryDto dto = await Service().GetNewVulnerabilitiesSummary(14, filter, Ctx);

        // two packages of one vulnerability
        Assert.Equal(new HomeDaySummaryDto(Date(-10), 2, 1), dto.Days.Single(x => x.Day == Date(-10)));
        Assert.Equal(new HomeDaySummaryDto(Date(-1), 1, 1), dto.Days.Single(x => x.Day == Date(-1)));
        Assert.Equal(3, dto.Days.Sum(x => x.ActiveVulnerabilities));
    }

    [Fact]
    public async Task New_fixes_are_summed_by_day()
    {
        HomeNewFixesSummaryDto dto = await Service().GetNewFixesSummary(14, filter, Ctx);

        Assert.Equal(new HomeDaySummaryDto(Date(-2), 1, 1), dto.Days.Single(x => x.ActiveVulnerabilities > 0));
    }

    [Theory]
    [InlineData(7, 2)]
    [InlineData(60, 3)]
    public async Task Known_exploited_are_summed_by_the_day_of_the_catalog(int days, int expected)
    {
        HomeKnownExploitedSummaryDto dto = await Service().GetKnownExploitedSummary(days, filter, Ctx);

        Assert.Equal(new HomeDaySummaryDto(Date(-3), 2, 1), dto.Days.Single(x => x.Day == Date(-3)));
        Assert.Equal(expected, dto.Days.Sum(x => x.ActiveVulnerabilities));
    }

    [Fact]
    public async Task Timelines_say_when_their_data_is_not_available()
    {
        cluster.History.IsEnabled.Returns(false);
        cluster.CveEnrichment.IsEnabled.Returns(false);
        HomeTimelineService service = Service();

        Assert.Contains("history", (await service.GetHistoryDrift(7, filter, Ctx)).UnavailableReason);
        Assert.Contains("history", (await service.GetNewImages(7, filter, Ctx)).UnavailableReason);
        Assert.Contains("history", (await service.GetNewFixesSummary(7, filter, Ctx)).UnavailableReason);
        Assert.Contains("CVE enrichment", (await service.GetKnownExploitedSummary(7, filter, Ctx)).UnavailableReason);
    }

    private (int Added, HomeSeverityCountsDto Severities, int KnownExploited) Drift(HomeHistoryDriftDto dto, int day)
    {
        HomeHistoryDriftDayDto result = dto.Days.Single(x => x.Day == Date(day));

        return (result.Added, result.AddedBySeverity, result.AddedKnownExploited);
    }

    private DateOnly Date(int day) => DateOnly.FromDateTime(cluster.Day(day));

    private HomeTimelineService Service() => new(
        cluster.Sources(),
        new ActiveVulnerabilityTableCache(),
        cluster.TableBuilder(),
        history,
        cluster.History,
        cluster.CveEnrichment,
        Options.Create(new RetentionOptions())
    );

    private async Task Record(
        Digest digest,
        string namespaceName,
        params (int Day, Vulnerability[] Vulnerabilities)[] scans
    )
    {
        Snapshot? previous = null;
        foreach ((int day, Vulnerability[] vulnerabilities) in scans)
        {
            Snapshot snapshot = TestSnapshots.Snapshot(cluster.At(day), vulnerabilities);
            snapshot = (snapshot with
            {
                Key = snapshot.Key with { Digest = digest, },
                Metadata = snapshot.Metadata with { NamespaceNames = [new NamespaceName(namespaceName),], },
            }).ProcessDeltas(previous);
            await history.UpsertSnapshotAsync(snapshot, Ctx);
            previous = snapshot;
        }
    }
}