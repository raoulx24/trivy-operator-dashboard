using k8s;
using System.Runtime.CompilerServices;
using System.Text.Json;
using TrivyOperator.Dashboard.Application.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.ClientFactory.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Contexts.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.CustomResources;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Services.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Kubernetes.Services;

public class ClusterScopedCustomResourceService<TKubernetesObject>(
    IKubernetesClientFactory kubernetesClientFactory,
    IContextProvider contextProvider,
    IKubernetesContextResolver contextResolver,
    ICrdFactory customResourceDefinitionFactory
) : ClusterScopedResourceService<TKubernetesObject, CustomResourceList<TKubernetesObject>>(
    kubernetesClientFactory, contextProvider, contextResolver)
    where TKubernetesObject : CustomResource
{
    private CustomResourceDefinition Crd =>
        field ??= customResourceDefinitionFactory.Get<TKubernetesObject>();

    public override Task<CustomResourceList<TKubernetesObject>> GetResourceList(
        int? pageLimit = null,
        string? continueToken = null,
        CancellationToken cancellationToken = default
    ) => GetKubernetesClient()
        .ListClusterCustomObjectAsync<CustomResourceList<TKubernetesObject>>(
            Crd.Group,
            Crd.Version,
            Crd.PluralName,
            limit: pageLimit,
            continueParameter: continueToken,
            cancellationToken: cancellationToken
        );

    // typed, as a plain list; a page that fails to deserialize is re-read item by item to skip the malformed one
    public override Task<ResourcePage<TKubernetesObject>> GetResourcePage(
        int? pageLimit = null,
        string? continueToken = null,
        CancellationToken cancellationToken = default
    ) =>
        CustomResourcePageReader.Read<TKubernetesObject>(
            (limit, token, ct) => base.GetResourcePage(limit, token, ct),
            (token, ct) => GetKubernetesClient()
                .ListClusterCustomObjectAsync<JsonElement>(
                    Crd.Group,
                    Crd.Version,
                    Crd.PluralName,
                    limit: 1,
                    continueParameter: token,
                    cancellationToken: ct
                ),
            pageLimit,
            continueToken,
            cancellationToken
        );

    public override Task<TKubernetesObject>
        GetResource(string resourceName, CancellationToken cancellationToken = default) => GetKubernetesClient()
        .CustomObjects.GetClusterCustomObjectAsync<TKubernetesObject>(
            Crd.Group,
            Crd.Version,
            Crd.PluralName,
            resourceName,
            cancellationToken
        );

    public override async IAsyncEnumerable<WatchEvent<TKubernetesObject>> GetResourceWatchList(
        string? lastResourceVersion = null,
        int? timeoutSeconds = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    )
    {
        Exception? watchException = null;
        
        IAsyncEnumerable<(WatchEventType, object)> watchStream = GetKubernetesClient()
            .CustomObjects.WatchListClusterCustomObjectAsync(
                Crd.Group,
                Crd.Version,
                Crd.PluralName,
                resourceVersion: lastResourceVersion,
                allowWatchBookmarks: true,
                timeoutSeconds: timeoutSeconds,
                // Status (ERROR) events arrive here, not as items; keep the first one
                onError: ex => watchException ??= ex,
                cancellationToken: cancellationToken);
        await foreach ((WatchEventType type, object item) in watchStream)
        {
            yield return CustomResourceJson.ToWatchEvent<TKubernetesObject>(type, item);
        }
        
        if (watchException is not null)
            throw watchException;
    }
}
