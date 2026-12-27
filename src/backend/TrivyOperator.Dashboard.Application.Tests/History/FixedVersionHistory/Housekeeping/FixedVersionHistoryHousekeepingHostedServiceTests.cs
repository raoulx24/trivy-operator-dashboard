using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.History.FixedVersionHistory.Housekeeping;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Models;
using TrivyOperator.Dashboard.Application.Shared.Details.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Details.Options;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Entities;
using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.History.FixedVersionHistory.Housekeeping;

// a pair is written as the last digit of its CVE; the grace is 72 hours
public sealed class FixedVersionHistoryHousekeepingHostedServiceTests : IAsyncLifetime
{
    private readonly LoopClock clock = new();
    private readonly List<string> deleted = [];
    private readonly RecordedJobs jobs = new();
    private readonly IOptionsMonitor<DetailsOptions> options = Substitute.For<IOptionsMonitor<DetailsOptions>>();
    private readonly IDetailReferenceProvider<PackageVulnerabilityKey> clusterReports = NoReferences();
    private readonly IDetailReferenceProvider<PackageVulnerabilityKey> reports = NoReferences();
    private readonly FixedVersionHistoryHousekeepingHostedService service;
    private readonly IFixedVersionHistoryStore store = Substitute.For<IFixedVersionHistoryStore>();
    private readonly TestCache<WatcherId, WatcherStateInfo> watchers = new();
    private readonly List<Type> watchedReportTypes = [typeof(VulnerabilityReport), typeof(ClusterVulnerabilityReport),];
    private bool isTouchedMeanwhile;

    public FixedVersionHistoryHousekeepingHostedServiceTests()
    {
        options.CurrentValue.Returns(new DetailsOptions());
        watchers.Set<VulnerabilityReport>("team-a", WatcherStateStatus.Green);
        watchers.Set<ClusterVulnerabilityReport>("", WatcherStateStatus.Green);
        store.DeleteIfUntouchedAsync(default!, Ctx)
            .ReturnsForAnyArgs(x =>
                {
                    deleted.Add(x.Arg<FixedVersionState>().Key.VulnerabilityId.Value[^1..]);

                    return !isTouchedMeanwhile;
                }
            );
        service = new FixedVersionHistoryHousekeepingHostedService(
            options,
            store,
            [reports, clusterReports,],
            watchedReportTypes,
            watchers,
            jobs,
            clock,
            NullLogger<FixedVersionHistoryHousekeepingHostedService>.Instance
        );
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await service.StartAsync(Ctx);
        await clock.UntilWaiting();
    }

    public async ValueTask DisposeAsync()
    {
        await service.StopAsync(CancellationToken.None);
        service.Dispose();
    }

    [Fact]
    public async Task Pair_that_no_report_has_is_removed_after_the_grace()
    {
        Stored((1, 73), (2, 71));

        Assert.Empty(store.ReceivedCalls());
        await clock.Step();

        Assert.Equal(["1",], deleted);
        Assert.Equal(["started", "ok 1 removed",], jobs.Take());
    }

    // the history is one for all contexts and both kinds of reports
    [Fact]
    public async Task Pair_that_a_report_has_is_kept()
    {
        Stored((1, 1000), (2, 1000), (3, 1000));
        Refer(reports, "context-a", 1);
        Refer(clusterReports, "context-b", 2);

        await clock.Step();

        Assert.Equal(["3",], deleted);
    }

    // a report came while the job was working
    [Fact]
    public async Task Pair_touched_meanwhile_is_not_counted_as_removed()
    {
        Stored((1, 73));
        isTouchedMeanwhile = true;

        await clock.Step();

        Assert.Equal(["started", "ok nothing to remove",], jobs.Take());
    }

    // a pair in use would look unused, lose its history and come back as new
    [Theory]
    [InlineData(WatcherStateStatus.Yellow, WatcherStateStatus.Green)]
    [InlineData(WatcherStateStatus.Red, WatcherStateStatus.Green)]
    [InlineData(WatcherStateStatus.Green, WatcherStateStatus.Yellow)]
    public async Task Nothing_is_removed_until_both_kinds_of_reports_are_loaded(
        WatcherStateStatus reportsStatus,
        WatcherStateStatus clusterReportsStatus
    )
    {
        watchers.Set<VulnerabilityReport>("team-b", reportsStatus);
        watchers.Set<ClusterVulnerabilityReport>("", clusterReportsStatus);
        Stored((1, 1000));

        await clock.Step();
        Assert.Empty(deleted);
        Assert.Equal(["skipped",], jobs.Take());

        watchers.Set<VulnerabilityReport>("team-b", WatcherStateStatus.Green);
        watchers.Set<ClusterVulnerabilityReport>("", WatcherStateStatus.Green);
        await clock.Step();
        Assert.Equal(["1",], deleted);
    }

    // it never gets a watcher, so waiting for one would stop the clean-up for good
    [Fact]
    public async Task Disabled_kind_of_report_is_not_waited_for()
    {
        watchedReportTypes.Remove(typeof(ClusterVulnerabilityReport));
        watchers.Clear();
        watchers.Set<VulnerabilityReport>("team-a", WatcherStateStatus.Green);
        Stored((1, 1000));

        await clock.Step();

        Assert.Equal(["1",], deleted);
    }

    [Fact]
    public async Task Zero_hours_remove_nothing()
    {
        options.CurrentValue.Returns(new DetailsOptions { FixedVersionHistoryGraceInHours = 0, });
        Stored((1, 1000));

        await clock.Step();

        Assert.Empty(deleted);
        Assert.Equal(["skipped",], jobs.Take());
    }

    // without the reports, every pair would look unused
    [Fact]
    public async Task Nothing_is_removed_when_the_reports_cannot_be_read()
    {
        Stored((1, 1000));
        clusterReports.GetReferencedIds(Ctx).ThrowsAsyncForAnyArgs(new IOException("made-up failure"));

        await clock.Step();

        Assert.Empty(deleted);
        Assert.Equal(["started", "failed made-up failure",], jobs.Take());
    }

    private static PackageVulnerabilityKey Key(int number) =>
        new(new VulnerabilityId($"CVE-2026-000{number}"), new PackageKey("pkg:deb/debian/openssl"));

    private static IDetailReferenceProvider<PackageVulnerabilityKey> NoReferences()
    {
        IDetailReferenceProvider<PackageVulnerabilityKey> provider =
            Substitute.For<IDetailReferenceProvider<PackageVulnerabilityKey>>();
        provider.GetReferencedIds(Ctx)
            .ReturnsForAnyArgs(new Dictionary<ContextName, IReadOnlySet<PackageVulnerabilityKey>>());

        return provider;
    }

    private static void Refer(
        IDetailReferenceProvider<PackageVulnerabilityKey> provider,
        string contextName,
        int number
    ) => provider.GetReferencedIds(Ctx)
        .ReturnsForAnyArgs(
            new Dictionary<ContextName, IReadOnlySet<PackageVulnerabilityKey>>
            {
                [new ContextName(contextName)] = new HashSet<PackageVulnerabilityKey> { Key(number), },
            }
        );

    private void Stored(params (int Number, int HoursAgo)[] pairs) => store.GetAllStatesAsync(Ctx)
        .ReturnsForAnyArgs(
            [
                .. pairs.Select(x => new FixedVersionState(
                        Key(x.Number),
                        new FixedVersionEntry(null, TestReports.Moment),
                        new Timestamp(clock.Now.Value.AddHours(-x.HoursAgo))
                    )
                ),
            ]
        );
}