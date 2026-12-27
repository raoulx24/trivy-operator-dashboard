using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Abstractions;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

internal static class TestEvents
{
    public static KubernetesEvent<TReport, TKey> Event<TReport, TKey>(
        TReport report,
        PipelineEventType eventType = PipelineEventType.Added
    )
        where TReport : class, IEntity<TKey> => new(
        new WatcherScope(new ContextName(), new NamespaceName()),
        new ResourceLocation(new ContextName(), new NamespaceName("team-a")),
        eventType,
        report,
        null
    );
}