using Microsoft.Extensions.Options;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Options;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.EventPipeline.Services.WatchSessions;

// at most some watchers read their first list at the same time
public sealed class KubernetesWatchSessionThrottleTests
{
    private readonly List<string> log = [];

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    // a wrong setting must not stop all watchers
    [InlineData(0, 1)]
    public async Task List_over_the_limit_waits_for_a_free_place(int limit, int running)
    {
        using KubernetesWatchSessionThrottle throttle = Throttle(limit);
        TaskCompletionSource<int> end = new();
        Task<int>[] first = [.. Enumerable.Range(0, running).Select(_ => Run(throttle, "first", end.Task)),];

        Task<int> next = Run(throttle, "next", Task.FromResult(2));
        Assert.Equal([.. Enumerable.Repeat("first starts", running), "next waits",], log);

        end.SetResult(1);
        await Task.WhenAll(first);
        Assert.Equal(2, await next.WaitAsync(TimeSpan.FromSeconds(30), Ctx));
        Assert.Equal("next starts", log[^1]);
    }

    [Fact]
    public async Task Failed_list_frees_its_place()
    {
        using KubernetesWatchSessionThrottle throttle = Throttle(1);

        await Assert.ThrowsAsync<IOException>(() =>
            Run(throttle, "first", Task.FromException<int>(new IOException("made-up failure")))
        );
        await Run(throttle, "next", Task.FromResult(1)).WaitAsync(TimeSpan.FromSeconds(30), Ctx);

        Assert.Equal(["first starts", "next starts",], log);
    }

    // the watcher is stopped while it waits
    [Fact]
    public async Task Cancelled_wait_takes_no_place()
    {
        using KubernetesWatchSessionThrottle throttle = Throttle(1);
        using CancellationTokenSource stop = new();
        TaskCompletionSource<int> end = new();
        Task<int> first = Run(throttle, "first", end.Task);
        Task<int> stopped = Run(throttle, "stopped", Task.FromResult(1), stop.Token);

        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopped);
        end.SetResult(1);
        await first;
        await Run(throttle, "next", Task.FromResult(1)).WaitAsync(TimeSpan.FromSeconds(30), Ctx);

        Assert.Equal(["first starts", "stopped waits", "next starts",], log);
    }

    private static KubernetesWatchSessionThrottle Throttle(int limit) =>
        new(Options.Create(new WatchersOptions { MaxConcurrentInitialLists = limit, }));

    private Task<int> Run(
        KubernetesWatchSessionThrottle throttle,
        string name,
        Task<int> work,
        CancellationToken? ctx = null
    ) => throttle.Run(
        _ =>
        {
            log.Add($"{name} starts");

            return work;
        },
        () =>
        {
            log.Add($"{name} waits");

            return Task.CompletedTask;
        },
        ctx ?? Ctx
    );
}