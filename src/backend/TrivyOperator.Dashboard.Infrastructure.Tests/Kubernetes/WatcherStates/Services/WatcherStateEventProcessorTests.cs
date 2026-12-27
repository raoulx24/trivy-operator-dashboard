using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Options;
using TrivyOperator.Dashboard.Application.Metrics.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.WatchSessions.Failures;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.WatcherStates.Services;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.WatcherStates.Services;

public sealed class WatcherStateEventProcessorTests
{
    private static readonly WatcherScope A = new(new ContextName("cluster-one"), new NamespaceName("team-a"));
    private static readonly WatcherScope B = new(new ContextName("cluster-one"), new NamespaceName("team-b"));

    private readonly Cache<WatcherId, WatcherStateInfo> cache = new(Substitute.For<IMetricsClient>());
    private readonly WatcherStateEventProcessor<VulnerabilityReport, Digest> processor;

    public WatcherStateEventProcessorTests()
    {
        processor = new WatcherStateEventProcessor<VulnerabilityReport, Digest>(
            cache,
            new WatchRetryPolicy(Options.Create(new WatchersOptions { RedAfterConsecutiveFailures = 3, })),
            NullLogger<WatcherStateEventProcessor<VulnerabilityReport, Digest>>.Instance
        );
    }

    [Theory]
    [InlineData(PipelineEventType.InitialAdded, WatcherStateStatus.Yellow, WatcherStateReason.Listing)]
    [InlineData(PipelineEventType.Throttled, WatcherStateStatus.Yellow, WatcherStateReason.Throttled)]
    [InlineData(PipelineEventType.Initialized, WatcherStateStatus.Green, WatcherStateReason.None)]
    [InlineData(PipelineEventType.Added, WatcherStateStatus.Green, WatcherStateReason.None)]
    [InlineData(PipelineEventType.Modified, WatcherStateStatus.Green, WatcherStateReason.None)]
    [InlineData(PipelineEventType.Deleted, WatcherStateStatus.Green, WatcherStateReason.None)]
    [InlineData(PipelineEventType.Bookmark, WatcherStateStatus.Green, WatcherStateReason.None)]
    public async Task Event_gives_the_state(
        PipelineEventType type,
        WatcherStateStatus status,
        WatcherStateReason reason
    )
    {
        await Process(WatcherEvents.Event(type, A));

        Assert.Equal((status, reason), (State(A)!.Status, State(A)!.Reason));
        Assert.Null(State(A)!.LastException);
    }

    [Fact]
    public async Task Short_failure_is_yellow_and_a_long_one_is_red()
    {
        await Process(WatcherEvents.Unavailable(A));
        Assert.Equal((WatcherStateStatus.Yellow, WatcherStateReason.Recovering), (State(A)!.Status, State(A)!.Reason));

        await Process(WatcherEvents.Unavailable(A, 3));
        Assert.Equal((WatcherStateStatus.Red, WatcherStateReason.Failed), (State(A)!.Status, State(A)!.Reason));
    }

    [Fact]
    public async Task Failure_is_shown_until_the_watcher_works_again()
    {
        await Process(WatcherEvents.Forbidden(A));

        Assert.Equal(WatcherStateStatus.Red, State(A)!.Status);
        Assert.Equal("made-up 403", State(A)!.LastException?.Message);
        Assert.Equal(HttpStatusCode.Forbidden, State(A)!.LastExceptionHttpStatus);

        await Process(WatcherEvents.Event(PipelineEventType.WatcherConnected, A));

        Assert.Equal(WatcherStateStatus.Green, State(A)!.Status);
        Assert.Null(State(A)!.LastException);
        Assert.Null(State(A)!.LastExceptionHttpStatus);
    }

    [Fact]
    public async Task Objects_are_counted_for_each_scope()
    {
        await Process(
            WatcherEvents.Event(PipelineEventType.InitialAdded, A),
            WatcherEvents.Event(PipelineEventType.InitialAdded, A),
            WatcherEvents.Event(PipelineEventType.InitialAdded, B),
            WatcherEvents.Event(PipelineEventType.Added, A),
            WatcherEvents.Event(PipelineEventType.Modified, A),
            WatcherEvents.Event(PipelineEventType.Deleted, A),
            WatcherEvents.Unavailable(A)
        );

        Assert.Equal((2, 1), (State(A)!.EventsGauge, State(B)!.EventsGauge));
    }

    // the list is read again after it, so the count starts again too
    [Fact]
    public async Task Dropped_data_removes_the_state_and_the_count()
    {
        await Process(
            WatcherEvents.Event(PipelineEventType.InitialAdded, A),
            WatcherEvents.Event(PipelineEventType.InitialAdded, B),
            WatcherEvents.Event(PipelineEventType.Flushed, A)
        );
        Assert.Null(State(A));
        Assert.NotNull(State(B));

        await Process(WatcherEvents.Event(PipelineEventType.InitialAdded, A));

        Assert.Equal(1, State(A)!.EventsGauge);
    }

    // one malformed object says nothing about the watcher
    [Fact]
    public async Task Skipped_object_does_not_change_the_state()
    {
        await Process(WatcherEvents.Forbidden(A));
        WatcherStateInfo? before = State(A);

        await Process(WatcherEvents.Event(PipelineEventType.Skipped, A));

        Assert.Same(before, State(A));
    }

    private async Task Process(params KubernetesEvent<VulnerabilityReport, Digest>[] events)
    {
        foreach (KubernetesEvent<VulnerabilityReport, Digest> kubernetesEvent in events)
        {
            await processor.ProcessEvent(kubernetesEvent, TestContext.Current.CancellationToken);
        }
    }

    private WatcherStateInfo? State(WatcherScope scope) =>
        cache.TryGetValue(new WatcherId(typeof(VulnerabilityReport), scope), out WatcherStateInfo? state) ? state
            : null;
}