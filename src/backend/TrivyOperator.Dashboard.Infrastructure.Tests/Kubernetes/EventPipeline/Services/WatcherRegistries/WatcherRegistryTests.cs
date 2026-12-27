using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Options;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Models;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.EventPublishers.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.ResourceWatches.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions.Failures;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions.Failures.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatcherRegistries;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Factories;
using k8s;
using k8s.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.EventPipeline.Services.WatcherRegistries;

// each running watcher waits for the answer to its first list; the fake API server knows which ones wait
public sealed class WatcherRegistryTests : IAsyncDisposable
{
    private static readonly WatcherScope A = Scope("team-a");
    private static readonly WatcherScope B = Scope("team-b");
    private static readonly WatcherScope C = Scope("team-c");

    private readonly FakeCluster cluster = new();
    private readonly NamespacedWatcherRegistry<V1NamespaceList, V1Namespace> registry;
    private readonly CancellationTokenSource stopping = new();

    public WatcherRegistryTests()
    {
        IHostApplicationLifetime lifetime = Substitute.For<IHostApplicationLifetime>();
        lifetime.ApplicationStopping.Returns(stopping.Token);
        registry = new NamespacedWatcherRegistry<V1NamespaceList, V1Namespace>(
            cluster,
            lifetime,
            NullLogger<NamespacedWatcherRegistry<V1NamespaceList, V1Namespace>>.Instance
        );
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        await stopping.CancelAsync();
        stopping.Dispose();
    }

    [Fact]
    public async Task Watchers_of_several_scopes_run_side_by_side()
    {
        await registry.StartWatcher(A, Ctx);
        await registry.StartWatcher(B, Ctx);

        AssertRunning(A, B);
        Assert.Equal(typeof(V1Namespace), registry.WatchedKubernetesObjectType);
    }

    [Fact]
    public async Task Watcher_started_twice_runs_once()
    {
        await registry.StartWatcher(A, Ctx);
        await registry.StartWatcher(A, Ctx);

        Assert.Equal([A,], cluster.Created);
    }

    // the second start arrives while the first one is still creating the watcher
    [Fact]
    public async Task Watcher_started_twice_at_once_runs_once()
    {
        Task? second = null;
        cluster.OnCreate = () =>
        {
            cluster.OnCreate = null;
            second = registry.StartWatcher(A, Ctx);
        };

        await registry.StartWatcher(A, Ctx);
        await second!;

        Assert.Equal([A,], cluster.Created);
    }

    // the pages must not keep the reports of a namespace that is not watched any more
    [Fact]
    public async Task Stopped_watcher_ends_and_its_data_is_dropped()
    {
        await registry.StartWatcher(A, Ctx);
        await registry.StartWatcher(B, Ctx);

        await registry.StopWatcher(A, Ctx);

        AssertRunning(B);
        Assert.Equal([A,], cluster.Flushed);
    }

    [Fact]
    public async Task Stopping_an_unknown_watcher_does_nothing()
    {
        await registry.StartWatcher(A, Ctx);

        await registry.StopWatcher(B, Ctx);

        AssertRunning(A);
        Assert.Empty(cluster.Flushed);
    }

    [Fact]
    public async Task Stopped_watcher_can_start_again()
    {
        await registry.StartWatcher(A, Ctx);
        await registry.StopWatcher(A, Ctx);

        await registry.StartWatcher(A, Ctx);

        AssertRunning(A);
        Assert.Equal([A, A,], cluster.Created);
    }

    [Fact]
    public async Task Watcher_can_start_again_after_a_stop_that_failed()
    {
        await registry.StartWatcher(A, Ctx);
        cluster.FailFlush = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.StopWatcher(A, Ctx));

        await registry.StartWatcher(A, Ctx);

        AssertRunning(A);
        Assert.Equal([A, A,], cluster.Created);
    }

    [Fact]
    public async Task Recreated_watcher_starts_from_nothing()
    {
        await registry.StartWatcher(A, Ctx);

        await registry.RecreateWatcher(A, Ctx);

        AssertRunning(A);
        Assert.Equal([A,], cluster.Flushed);
        Assert.Equal([A, A,], cluster.Created);
    }

    [Fact]
    public async Task Recreating_a_watcher_that_is_not_there_starts_it()
    {
        await registry.RecreateWatcher(A, Ctx);

        AssertRunning(A);
        Assert.Empty(cluster.Flushed);
    }

    [Fact]
    public async Task Watchers_end_with_the_app()
    {
        await registry.StartWatcher(A, Ctx);
        await registry.StartWatcher(B, Ctx);

        await stopping.CancelAsync();

        await cluster.AllEnded.WaitAsync(TimeSpan.FromSeconds(10), Ctx);
        AssertRunning();
    }

    // the namespaces of the cluster changed: C is new, A is gone, B keeps its connection
    [Fact]
    public async Task Reconcile_starts_the_new_ones_and_stops_the_others()
    {
        await registry.Reconcile([A, B,], Ctx);

        await registry.Reconcile([B, C,], Ctx);

        AssertRunning(B, C);
        Assert.Equal([A,], cluster.Flushed);
        Assert.Single(cluster.Created, B);
    }

    [Fact]
    public async Task Reconcile_without_a_change_does_nothing()
    {
        await registry.Reconcile([A, B,], Ctx);

        await registry.Reconcile([B, A, B,], Ctx);

        Assert.Equal(2, cluster.Created.Count);
        Assert.Empty(cluster.Flushed);
    }

    [Fact]
    public async Task Reconcile_with_nothing_stops_everything()
    {
        await registry.Reconcile([A, B,], Ctx);

        await registry.Reconcile([], Ctx);

        AssertRunning();
        Assert.Equal(2, cluster.Flushed.Count);
    }

    // the same namespace in two clusters
    [Fact]
    public async Task Clusters_do_not_mix()
    {
        WatcherScope other = A with { ContextName = new ContextName("cluster-two"), };
        await registry.Reconcile([A, other,], Ctx);

        await registry.Reconcile([other,], Ctx);

        AssertRunning(other);
    }

    private static WatcherScope Scope(string name) => new(new ContextName("cluster-one"), new NamespaceName(name));

    private void AssertRunning(params WatcherScope[] expected) => Assert.Equal(
        expected.OrderBy(x => x.ToString(), StringComparer.Ordinal),
        cluster.Running.OrderBy(x => x.ToString(), StringComparer.Ordinal)
    );

    private sealed class FakeCluster : IKubernetesWatchSessionFactory<V1NamespaceList, V1Namespace>,
        IKubernetesResourceWatch<V1NamespaceList, V1Namespace>, IKubernetesEventPublisher<V1Namespace>,
        IKubernetesWatchSessionThrottle
    {
        private readonly TaskCompletionSource allEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<WatcherScope> created = [];
        private readonly List<WatcherScope> flushed = [];
        private readonly Lock gate = new();
        private readonly List<WatcherScope> running = [];

        public Task AllEnded => allEnded.Task;
        public IReadOnlyList<WatcherScope> Created => Copy(created);
        public IReadOnlyList<WatcherScope> Flushed => Copy(flushed);
        public IReadOnlyList<WatcherScope> Running => Copy(running);

        // the next drop of the data fails
        public bool FailFlush { get; set; }

        public Action? OnCreate { get; set; }

        public KubernetesWatchSession<V1NamespaceList, V1Namespace> Create(WatcherScope scope)
        {
            lock (gate)
            {
                created.Add(scope);
            }

            OnCreate?.Invoke();

            return new KubernetesWatchSession<V1NamespaceList, V1Namespace>(
                scope,
                this,
                this,
                this,
                new WatchFailureClassifier(),
                Substitute.For<IWatchRetryPolicy>(),
                new KnownKubernetesTypeFactory(),
                Options.Create(new WatchersOptions()),
                NullLogger<KubernetesWatchSession<V1NamespaceList, V1Namespace>>.Instance
            );
        }

        public async Task<ResourcePage<V1Namespace>> GetInitialResources(
            WatcherScope scope,
            string? continueToken,
            int pageSize,
            CancellationToken cancellationToken = default
        )
        {
            lock (gate)
            {
                running.Add(scope);
            }

            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            finally
            {
                lock (gate)
                {
                    running.Remove(scope);
                    if (running.Count == 0)
                    {
                        allEnded.TrySetResult();
                    }
                }
            }

            throw new InvalidOperationException();
        }

        public IAsyncEnumerable<WatchEvent<V1Namespace>> GetWatchList(
            WatcherScope scope,
            string? resourceVersion,
            int timeoutSeconds,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task Publish(
            WatcherScope scope,
            PipelineEventType eventType,
            CancellationToken ctx,
            V1Namespace? kubernetesObject = null,
            WatchFailure? failure = null,
            MalformedObject? malformed = null
        )
        {
            Assert.Equal(PipelineEventType.Flushed, eventType);

            if (FailFlush)
            {
                FailFlush = false;

                throw new InvalidOperationException("made-up failure");
            }

            lock (gate)
            {
                flushed.Add(scope);
            }

            return Task.CompletedTask;
        }

        public Task<T> Run<T>(
            Func<CancellationToken, Task<T>> work,
            Func<Task> onThrottled,
            CancellationToken ctx = default
        ) => work(ctx);

        private WatcherScope[] Copy(List<WatcherScope> list)
        {
            lock (gate)
            {
                return [.. list,];
            }
        }
    }
}