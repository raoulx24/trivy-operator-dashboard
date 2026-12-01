using k8s;
using k8s.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.ClientFactory.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Services.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Kubernetes.Services;

public abstract class NamespacedResourceService<TKubernetesObject, TKubernetesObjectList>(
    IKubernetesClientFactory kubernetesClientFactory,
    IContextProvider contextProvider,
    IKubernetesContextResolver contextResolver,
    IClusterScopedResourceService<V1Namespace, V1NamespaceList> namespaceService
) : KubernetesResourceService<TKubernetesObject>(kubernetesClientFactory, contextProvider, contextResolver),
    INamespacedResourceService<TKubernetesObject, TKubernetesObjectList>
    where TKubernetesObject : IKubernetesObject<V1ObjectMeta>, IMetadata<V1ObjectMeta>
    where TKubernetesObjectList : IKubernetesObject<V1ListMeta>, IItems<TKubernetesObject>
{
    public override async Task<IList<TKubernetesObject>> GetResources(CancellationToken cancellationToken = default)
    {
        IEnumerable<V1Namespace> v1Namespaces = await namespaceService.GetResources(cancellationToken);
        List<TKubernetesObject> trivyReports = [];
        foreach (V1Namespace v1Namespace in v1Namespaces)
        {
            IList<TKubernetesObject> trivyReportsInNamespace =
                await GetResources(v1Namespace.Name(), cancellationToken);
            if (cancellationToken is { IsCancellationRequested: true, })
            {
                return [];
            }

            trivyReports.AddRange(trivyReportsInNamespace);
        }

        return trivyReports;
    }

    public async Task<IList<TKubernetesObject>> GetResources(
        string namespaceName,
        CancellationToken cancellationToken = default
    )
    {
        TKubernetesObjectList kubernetesObjectList =
            await GetResourceList(namespaceName, cancellationToken: cancellationToken);
        return kubernetesObjectList.Items;
    }

    public abstract Task<TKubernetesObjectList> GetResourceList(
        string namespaceName,
        int? pageLimit = null,
        string? continueToken = null,
        CancellationToken cancellationToken = default
    );

    // typed resources cannot be deserialized item by item, so the page has no malformed items
    public virtual async Task<ResourcePage<TKubernetesObject>> GetResourcePage(
        string namespaceName,
        int? pageLimit = null,
        string? continueToken = null,
        CancellationToken cancellationToken = default
    )
    {
        TKubernetesObjectList list = await GetResourceList(namespaceName, pageLimit, continueToken, cancellationToken);

        return new ResourcePage<TKubernetesObject>(
            [.. list.Items ?? [],],
            [],
            list.Metadata?.ContinueProperty,
            list.Metadata?.ResourceVersion
        );
    }

    public abstract Task<ResourcePage<TKubernetesObject>> GetAllNamespacesResourcePage(
        int? pageLimit = null,
        string? continueToken = null,
        string? fieldSelector = null,
        CancellationToken cancellationToken = default
    );

    public abstract IAsyncEnumerable<WatchEvent<TKubernetesObject>> GetAllNamespacesResourceWatchList(
        string? lastResourceVersion = null,
        int? timeoutSeconds = null,
        string? fieldSelector = null,
        CancellationToken cancellationToken = default
    );

    public abstract Task<TKubernetesObject> GetResource(
        string resourceName,
        string namespaceName,
        CancellationToken cancellationToken = default
    );

    public abstract IAsyncEnumerable<WatchEvent<TKubernetesObject>> GetResourceWatchList(
        string namespaceName,
        string? lastResourceVersion = null,
        int? timeoutSeconds = null,
        CancellationToken cancellationToken = default
    );
}
