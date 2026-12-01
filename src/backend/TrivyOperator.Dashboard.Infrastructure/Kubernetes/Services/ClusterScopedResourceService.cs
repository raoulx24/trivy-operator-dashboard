using k8s;
using k8s.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.ClientFactory.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Services.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Kubernetes.Services;

public abstract class ClusterScopedResourceService<TKubernetesObject, TKubernetesObjectList>(
    IKubernetesClientFactory kubernetesClientFactory,
    IContextProvider contextProvider,
    IKubernetesContextResolver contextResolver
) : KubernetesResourceService<TKubernetesObject>(kubernetesClientFactory, contextProvider, contextResolver),
    IClusterScopedResourceService<TKubernetesObject, TKubernetesObjectList>
    where TKubernetesObject : IKubernetesObject<V1ObjectMeta>, IMetadata<V1ObjectMeta>
    where TKubernetesObjectList : IKubernetesObject<V1ListMeta>, IItems<TKubernetesObject>
{
    public override async Task<IList<TKubernetesObject>> GetResources(CancellationToken cancellationToken = default)
    {
        TKubernetesObjectList kubernetesObjectList = await GetResourceList(cancellationToken: cancellationToken);
        return kubernetesObjectList.Items;
    }

    public abstract Task<TKubernetesObjectList> GetResourceList(
        int? pageLimit = null,
        string? continueToken = null,
        CancellationToken cancellationToken = default
    );

    // typed resources cannot be deserialized item by item, so the page has no malformed items
    public virtual async Task<ResourcePage<TKubernetesObject>> GetResourcePage(
        int? pageLimit = null,
        string? continueToken = null,
        CancellationToken cancellationToken = default
    )
    {
        TKubernetesObjectList list = await GetResourceList(pageLimit, continueToken, cancellationToken);

        return new ResourcePage<TKubernetesObject>(
            [.. list.Items ?? [],],
            [],
            list.Metadata?.ContinueProperty,
            list.Metadata?.ResourceVersion
        );
    }

    public abstract Task<TKubernetesObject> GetResource(
        string resourceName,
        CancellationToken cancellationToken = default
    );

    public abstract IAsyncEnumerable<WatchEvent<TKubernetesObject>> GetResourceWatchList(
        string? lastResourceVersion = null,
        int? timeoutSeconds = null,
        CancellationToken cancellationToken = default
    );
}
