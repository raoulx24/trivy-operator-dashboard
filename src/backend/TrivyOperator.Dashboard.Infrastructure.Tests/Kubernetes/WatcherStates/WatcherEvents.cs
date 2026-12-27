using System.Net;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using k8s.Autorest;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.WatcherStates;

// events of a watcher, for the classes that follow its state
internal static class WatcherEvents
{
    public static KubernetesEvent<VulnerabilityReport, Digest> Event(
        PipelineEventType type,
        WatcherScope scope,
        WatchFailure? failure = null
    ) => new(scope, scope.ToResourceLocation(), type, null, null, failure);

    // red at once: the app has no right to read the reports
    public static KubernetesEvent<VulnerabilityReport, Digest> Forbidden(WatcherScope scope) =>
        Event(PipelineEventType.Error, scope, Failure(WatchFailureCategory.Forbidden, HttpStatusCode.Forbidden));

    public static KubernetesEvent<VulnerabilityReport, Digest> Unavailable(WatcherScope scope, int failures = 1) =>
        Event(
            PipelineEventType.Error,
            scope,
            Failure(WatchFailureCategory.ServerTransient, HttpStatusCode.ServiceUnavailable, failures)
        );

    private static WatchFailure Failure(WatchFailureCategory category, HttpStatusCode code, int failures = 1) => new(
        category,
        WatchPhase.InitialList,
        (int)code,
        null,
        failures,
        DateTime.UtcNow,
        new HttpOperationException($"made-up {(int)code}")
        {
            Response = new HttpResponseMessageWrapper(new HttpResponseMessage(code), string.Empty),
        }
    );
}