using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Options;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Services;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Models;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.DigestLifetimes.Services;

// the digests are "a" to "e"; the retention is 60 days
public sealed class DigestLifetimeRetentionTimedHostedServiceTests : IAsyncLifetime
{
    private static readonly ImageTagKey Tag = new(
        new ImageRepositoryKey(new ImageRegistry("registry.example.com"), new ImageRepository("team/app")),
        new ImageTag("1.0.0")
    );

    private readonly LoopClock clock = new();
    private readonly RecordedJobs jobs = new();
    private readonly IOptionsMonitor<DigestLifetimeOptions> options =
        Substitute.For<IOptionsMonitor<DigestLifetimeOptions>>();

    private readonly DigestLifetimeRetentionTimedHostedService service;
    private readonly InMemoryDigestLifetimeStore store = new();
    private readonly TestCache<WatcherId, WatcherStateInfo> watchers = new();

    // only "a" runs
    public DigestLifetimeRetentionTimedHostedServiceTests()
    {
        options.CurrentValue.Returns(new DigestLifetimeOptions());
        watchers.Set<VulnerabilityReport>("team-a", WatcherStateStatus.Green);
        service = new DigestLifetimeRetentionTimedHostedService(
            options,
            store,
            new InMemoryResourceProvider<VulnerabilityReportSlim, Digest>(
                TestReports.VulnerabilityReport(Id('a')).ToSlim()
            ),
            watchers,
            jobs,
            clock,
            NullLogger<DigestLifetimeRetentionTimedHostedService>.Instance
        );
    }

    public async ValueTask InitializeAsync()
    {
        await service.StartAsync(TestContext.Current.CancellationToken);
        await clock.UntilWaiting();
    }

    public async ValueTask DisposeAsync()
    {
        await service.StopAsync(CancellationToken.None);
        service.Dispose();
    }

    [Fact]
    public async Task Digest_that_nobody_saw_for_long_is_removed()
    {
        await Stored('b', 61);
        await Stored('c', 59);

        Assert.Equal(2, await Count());
        await clock.Step();

        Assert.Equal("c", await Left());
        Assert.Equal(["started", "ok 1 removed",], jobs.Take());
        Assert.Equal(clock.Now.Value.AddHours(1), jobs.NextRunAt);
    }

    // its report was not renewed, but it still runs
    [Fact]
    public async Task Running_digest_is_kept_whatever_its_age()
    {
        await Stored('a', 100);
        // an index with the running image in it
        await Stored('b', 100, 'a');
        await Stored('c', 100, 'd');

        await clock.Step();

        Assert.Equal("ab", await Left());
    }

    // the registry still shows it
    [Fact]
    public async Task Newest_moment_of_all_sources_counts()
    {
        await Stored('b', 100);
        await store.MergeAsync(
            [
                new DigestLifetime(
                    Id('b'),
                    null,
                    null,
                    new Dictionary<ImageTagKey, TagSighting> { [Tag] = TagSighting.SeenInRegistry(Ago(90), Ago(1)), },
                    DigestLifetime.NoManifests
                ),
            ],
            TestContext.Current.CancellationToken
        );

        await clock.Step();

        Assert.Equal("b", await Left());
        Assert.Equal(["started", "ok nothing to remove",], jobs.Take());
    }

    // a running digest would look unused, and lose its first seen moment
    [Theory]
    [InlineData(WatcherStateStatus.Yellow)]
    [InlineData(WatcherStateStatus.Red)]
    public async Task Nothing_is_removed_until_the_reports_are_loaded(WatcherStateStatus status)
    {
        watchers.Set<VulnerabilityReport>("team-b", status);
        await Stored('b', 1000);

        await clock.Step();
        Assert.Equal("b", await Left());
        Assert.Equal(["skipped",], jobs.Take());

        watchers.Set<VulnerabilityReport>("team-b", WatcherStateStatus.Green);
        await clock.Step();
        Assert.Equal("", await Left());
    }

    [Fact]
    public async Task Nothing_is_removed_before_the_first_watcher_starts()
    {
        watchers.Clear();
        await Stored('b', 1000);

        await clock.Step();

        Assert.Equal("b", await Left());
    }

    [Fact]
    public async Task Zero_days_remove_nothing()
    {
        options.CurrentValue.Returns(new DigestLifetimeOptions { RetentionInDays = 0, });
        await Stored('b', 1000);

        await clock.Step();

        Assert.Equal("b", await Left());
        Assert.Equal(["skipped",], jobs.Take());
    }

    private static Digest Id(char letter) => new($"sha256:{new string(letter, 64)}");

    private Timestamp Ago(int days) => new(clock.Now.Value.AddDays(-days));

    private Task Stored(char letter, int daysAgo, params char[] manifests) => store.MergeAsync(
        [
            new DigestLifetime(
                Id(letter),
                Ago(daysAgo),
                Ago(daysAgo),
                new Dictionary<ImageTagKey, TagSighting>(),
                manifests.Select(Id).ToHashSet()
            ),
        ]
    );

    private async Task<int> Count() => (await store.GetAllAsync()).Count;

    private async Task<string> Left() =>
        string.Concat((await store.GetAllAsync()).Keys.Select(x => x.Value[7]).Order());
}