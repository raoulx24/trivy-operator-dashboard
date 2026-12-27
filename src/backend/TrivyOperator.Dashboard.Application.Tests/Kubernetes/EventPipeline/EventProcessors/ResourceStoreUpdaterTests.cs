using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrivyOperator.Dashboard.Application.Kubernetes.EventPipeline.EventProcessors;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.Kubernetes.EventPipeline.EventProcessors;

public sealed class ResourceStoreUpdaterTests
{
    private readonly VulnerabilityReport report = TestReports.VulnerabilityReport();

    private readonly IResourceStore<VulnerabilityReport, Digest> store =
        Substitute.For<IResourceStore<VulnerabilityReport, Digest>>();

    private Uid ReportUid => report.Occurrences[0].Metadata.Uid;

    [Theory]
    [InlineData(PipelineEventType.InitialAdded)]
    [InlineData(PipelineEventType.Added)]
    [InlineData(PipelineEventType.Modified)]
    public async Task New_and_changed_resources_are_stored(PipelineEventType eventType)
    {
        await Process(eventType, "team-a", report, ReportUid);

        await store.Received(1).Upsert(report, Arg.Any<CancellationToken>());
        Assert.Single(store.ReceivedCalls());
    }

    // by the uid too: the same image can still run in other namespaces
    [Fact]
    public async Task Deleted_resource_is_removed_by_its_id_and_uid()
    {
        await Process(PipelineEventType.Deleted, "team-a", report, ReportUid);

        await store.Received(1).Delete(report.Id, ReportUid, Arg.Any<CancellationToken>());
        Assert.Single(store.ReceivedCalls());
    }

    [Fact]
    public async Task Flush_of_a_namespace_leaves_the_others()
    {
        await Process(PipelineEventType.Flushed, "team-a");

        await store.Received(1).ClearByNamespace(new NamespaceName("team-a"), Arg.Any<CancellationToken>());
        Assert.Single(store.ReceivedCalls());
    }

    [Fact]
    public async Task Flush_of_a_cluster_wide_watcher_clears_the_context()
    {
        await Process(PipelineEventType.Flushed, null);

        await store.Received(1).ClearContext(Arg.Any<CancellationToken>());
        Assert.Single(store.ReceivedCalls());
    }

    // an error or a skipped object must not empty the pages
    [Theory]
    [InlineData(PipelineEventType.Error)]
    [InlineData(PipelineEventType.Skipped)]
    [InlineData(PipelineEventType.Throttled)]
    [InlineData(PipelineEventType.Bookmark)]
    [InlineData(PipelineEventType.Initialized)]
    [InlineData(PipelineEventType.WatcherConnected)]
    [InlineData(PipelineEventType.Unknown)]
    public async Task Other_events_keep_the_data(PipelineEventType eventType)
    {
        await Process(eventType, "team-a", report, ReportUid);

        Assert.Empty(store.ReceivedCalls());
    }

    [Theory]
    [InlineData(PipelineEventType.Added)]
    [InlineData(PipelineEventType.Deleted)]
    public async Task Event_without_its_resource_is_ignored(PipelineEventType eventType)
    {
        await Process(eventType, "team-a");

        Assert.Empty(store.ReceivedCalls());
    }

    private Task Process(
        PipelineEventType eventType,
        string? namespaceName,
        VulnerabilityReport? resource = null,
        Uid? uid = null
    )
    {
        WatcherScope scope = new(new ContextName(), new NamespaceName(namespaceName));

        return new ResourceStoreUpdater<VulnerabilityReport, Digest>(
            store,
            NullLogger<ResourceStoreUpdater<VulnerabilityReport, Digest>>.Instance
        ).ProcessEvent(
            new KubernetesEvent<VulnerabilityReport, Digest>(
                scope,
                scope.ToResourceLocation(),
                eventType,
                resource,
                uid
            ),
            TestContext.Current.CancellationToken
        );
    }
}