using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.AppVersions.Queries.Services;
using TrivyOperator.Dashboard.Application.Releases.Abstractions;
using TrivyOperator.Dashboard.Application.Releases.Options;
using TrivyOperator.Dashboard.Application.Releases.Services;
using TrivyOperator.Dashboard.Application.Tests.Fakes;
using TrivyOperator.Dashboard.Domain.Releases.Entities;
using TrivyOperator.Dashboard.Domain.Releases.ValueObjects;

namespace TrivyOperator.Dashboard.Application.Tests.Releases.Services;

// the first run is at the start
public sealed class GitHubReleaseCacheTimedHostedServiceTests
{
    private readonly TestCache<ReleaseId, Release> cache = new();
    private readonly LoopClock clock = new();
    private readonly RecordedJobs jobs = new();
    private readonly IReleaseProvider provider = Substitute.For<IReleaseProvider>();

    public GitHubReleaseCacheTimedHostedServiceTests()
    {
        cache[new ReleaseId("1")] = MadeUp("1");
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    // GitHub tells the latest one apart
    [Fact]
    public async Task Releases_replace_the_old_ones()
    {
        provider.GitHubReleases(default!, Ctx).ReturnsForAnyArgs([MadeUp("3") with { IsLatest = true, }, MadeUp("2"),]);
        provider.GetLatestRelease(default!, Ctx).ReturnsForAnyArgs(MadeUp("2"));

        await Run();

        Assert.Equal(["2 True", "3 False",], cache.Values.Select(x => $"{x.Id} {x.IsLatest}").Order());
        Assert.Equal(["started", "ok 2 releases",], jobs.Take());
    }

    [Fact]
    public async Task Failed_download_keeps_the_old_releases()
    {
        provider.GitHubReleases(default!, Ctx).ReturnsForAnyArgs((Release[]?)null);

        await Run();

        Assert.Equal(["1",], cache.Keys.Select(x => x.Value));
        Assert.Equal(["started", "failed Could not fetch the releases from GitHub",], jobs.Take());
    }

    [Fact]
    public async Task Exception_keeps_the_old_releases()
    {
        provider.GitHubReleases(default!, Ctx).ThrowsAsyncForAnyArgs(new IOException("made-up failure"));

        await Run();

        Assert.Equal(["1",], cache.Keys.Select(x => x.Value));
        Assert.Equal(["started", "failed made-up failure",], jobs.Take());
    }

    [Fact]
    public async Task Check_that_is_off_calls_nobody()
    {
        await Run(false);

        Assert.Empty(provider.ReceivedCalls());
        Assert.Equal(["skipped",], jobs.Take());
    }

    // GitHub allows few requests, so a wrong interval is the default one
    [Theory]
    [InlineData(5, 5)]
    [InlineData(0, 360)]
    [InlineData(-1, 360)]
    public async Task Check_runs_again_after_the_interval(int configured, int minutes)
    {
        provider.GitHubReleases(default!, Ctx).ReturnsForAnyArgs([]);
        using GitHubReleaseCacheTimedHostedService service = Service(
            new ReleaseOptions { CheckForUpdatesIntervalInMinutes = configured, }
        );
        await service.StartAsync(Ctx);
        await jobs.UntilFinished();
        jobs.Take();

        clock.Advance(TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(1));
        Assert.Empty(jobs.Take());
        clock.Advance(TimeSpan.FromSeconds(1));
        await jobs.UntilFinished();

        Assert.Equal(["started", "ok 0 releases",], jobs.Take());
        Assert.Equal(TimeSpan.FromMinutes(minutes), jobs.Definition?.Interval);
        await service.StopAsync(CancellationToken.None);
    }

    private static Release MadeUp(string id) => new() { Id = new ReleaseId(id), };

    private async Task Run(bool isOn = true)
    {
        using GitHubReleaseCacheTimedHostedService service = Service(
            new ReleaseOptions { ServerCheckForUpdates = isOn, }
        );
        await service.StartAsync(Ctx);
        await jobs.UntilFinished();
        await service.StopAsync(CancellationToken.None);
    }

    private GitHubReleaseCacheTimedHostedService Service(ReleaseOptions options) => new(
        provider,
        Options.Create(options),
        cache,
        jobs,
        clock,
        NullLogger<AppVersionsService>.Instance
    );
}