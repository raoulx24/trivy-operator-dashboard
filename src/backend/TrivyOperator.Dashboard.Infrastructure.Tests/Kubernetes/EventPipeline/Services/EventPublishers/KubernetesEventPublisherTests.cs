using k8s.Models;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Application.Kubernetes.EventPipeline.BackgroundQueues.Abstractions;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.Namespaces;
using TrivyOperator.Dashboard.Application.Kubernetes.Namespaces.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.EventPublishers;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.ResourceMaterializer.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.VulnerabilityReports.Models;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.EventPipeline.Services.EventPublishers;

// a cluster wide watcher; the namespace "hidden" is excluded
public sealed class KubernetesEventPublisherTests
{
    private static readonly WatcherScope Scope = new(new ContextName("cluster"), new NamespaceName());

    private readonly IResourceMaterializer<VulnerabilityReportCr, VulnerabilityReport, Digest> materializer =
        Substitute.For<IResourceMaterializer<VulnerabilityReportCr, VulnerabilityReport, Digest>>();

    private readonly KubernetesEventPublisher<VulnerabilityReportCr, VulnerabilityReport, Digest> publisher;

    private readonly IKubernetesBackgroundQueue<VulnerabilityReport, Digest> queue =
        Substitute.For<IKubernetesBackgroundQueue<VulnerabilityReport, Digest>>();

    private readonly List<KubernetesEvent<VulnerabilityReport, Digest>> queued = [];
    private readonly VulnerabilityReport report = TestReports.VulnerabilityReport();

    public KubernetesEventPublisherTests()
    {
        queue.QueueBackgroundWorkItemAsync(
                Arg.Do<KubernetesEvent<VulnerabilityReport, Digest>>(queued.Add),
                Arg.Any<CancellationToken>()
            )
            .Returns(ValueTask.CompletedTask);

        materializer.Materialize(Arg.Any<VulnerabilityReportCr>()).Returns(report);

        INamespacePolicyProvider policyProvider = Substitute.For<INamespacePolicyProvider>();
        policyProvider.Get(Arg.Any<ContextName>())
            .Returns(new NamespacePolicy(null, new HashSet<NamespaceName> { new("hidden"), }));

        publisher = new KubernetesEventPublisher<VulnerabilityReportCr, VulnerabilityReport, Digest>(
            queue,
            materializer,
            policyProvider,
            NullLogger<KubernetesEventPublisher<VulnerabilityReportCr, VulnerabilityReport, Digest>>.Instance
        );
    }

    [Fact]
    public async Task Object_is_queued_with_its_own_namespace()
    {
        await Publish(PipelineEventType.Added, Object("team-a"));

        KubernetesEvent<VulnerabilityReport, Digest> queuedEvent = Assert.Single(queued);
        Assert.Equal(PipelineEventType.Added, queuedEvent.PipelineEventType);
        Assert.Same(report, queuedEvent.Resource);
        Assert.Equal(Scope, queuedEvent.Scope);
        Assert.Equal(
            new ResourceLocation(Scope.ContextName, new NamespaceName("team-a")),
            queuedEvent.Location
        );
        Assert.NotNull(queuedEvent.ResourceId);
    }

    // the last guard: also when the API server sends it
    [Fact]
    public async Task Nothing_of_an_excluded_namespace_is_queued()
    {
        await Publish(PipelineEventType.Added, Object("hidden"));
        await Publish(PipelineEventType.Deleted, Object("hidden"));
        await Publish(PipelineEventType.Skipped, malformed: Malformed("hidden"));

        Assert.Empty(queued);
    }

    [Fact]
    public async Task Malformed_object_is_queued_without_a_resource()
    {
        MalformedObject malformed = Malformed("team-a");

        await Publish(PipelineEventType.Skipped, malformed: malformed);

        KubernetesEvent<VulnerabilityReport, Digest> queuedEvent = Assert.Single(queued);
        Assert.Same(malformed, queuedEvent.Malformed);
        Assert.Null(queuedEvent.Resource);
        Assert.Equal("team-a", queuedEvent.Location.NamespaceName.Value);
    }

    // an exception would make the watcher list everything again, forever
    [Theory]
    [InlineData(PipelineEventType.InitialAdded)]
    [InlineData(PipelineEventType.Modified)]
    public async Task Object_that_cannot_be_mapped_is_skipped_like_a_malformed_one(PipelineEventType eventType)
    {
        ArgumentOutOfRangeException failure = new("score");
        materializer.Materialize(Arg.Any<VulnerabilityReportCr>()).Throws(failure);
        VulnerabilityReportCr bad = Object("team-a");

        await Publish(eventType, bad);

        KubernetesEvent<VulnerabilityReport, Digest> queuedEvent = Assert.Single(queued);
        Assert.Equal(PipelineEventType.Skipped, queuedEvent.PipelineEventType);
        Assert.Null(queuedEvent.Resource);
        Assert.Equal("team-a", queuedEvent.Location.NamespaceName.Value);
        Assert.Equal(
            new MalformedObject(bad.Metadata.Uid, "replicaset-app", "team-a", null, failure),
            queuedEvent.Malformed
        );
    }

    [Theory]
    [InlineData(PipelineEventType.Flushed)]
    [InlineData(PipelineEventType.Initialized)]
    [InlineData(PipelineEventType.Error)]
    public async Task Event_of_the_watcher_itself_is_always_queued(PipelineEventType eventType)
    {
        await Publish(eventType);

        Assert.Equal(Scope.ToResourceLocation(), Assert.Single(queued).Location);
    }

    [Fact]
    public async Task Full_or_closed_queue_does_not_stop_the_watcher()
    {
        queue.QueueBackgroundWorkItemAsync(default!, TestContext.Current.CancellationToken)
            .ThrowsAsyncForAnyArgs(new InvalidOperationException("closed"));

        await Publish(PipelineEventType.Added, Object("team-a"));

        Assert.NotEmpty(queue.ReceivedCalls());
    }

    private Task Publish(
        PipelineEventType eventType,
        VulnerabilityReportCr? kubernetesObject = null,
        MalformedObject? malformed = null
    ) => publisher.Publish(
        Scope,
        eventType,
        TestContext.Current.CancellationToken,
        kubernetesObject,
        malformed: malformed
    );

    private static MalformedObject Malformed(string namespaceName) =>
        new("uid", "bad", namespaceName, "1", new InvalidOperationException());

    private static VulnerabilityReportCr Object(string namespaceName) => new()
    {
        Metadata = new V1ObjectMeta
        {
            Name = "replicaset-app",
            NamespaceProperty = namespaceName,
            Uid = Guid.NewGuid().ToString(),
        },
    };
}