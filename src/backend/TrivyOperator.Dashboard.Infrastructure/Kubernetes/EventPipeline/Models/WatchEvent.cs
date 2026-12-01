using k8s;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;

namespace TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Models;

// exactly one of Object / Malformed is set
public record WatchEvent<TKubernetesObject>
{
    public WatchEventType Type { get; init; }
    public TKubernetesObject? Object { get; init; }
    public MalformedObject? Malformed { get; init; }
}
