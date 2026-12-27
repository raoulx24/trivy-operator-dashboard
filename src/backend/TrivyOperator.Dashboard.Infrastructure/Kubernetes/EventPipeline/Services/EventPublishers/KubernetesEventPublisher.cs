using k8s;
using k8s.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.EventPipeline.BackgroundQueues.Abstractions;
using TrivyOperator.Dashboard.Application.Kubernetes.Models;
using TrivyOperator.Dashboard.Application.Kubernetes.Namespaces.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.EventPublishers.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.ResourceMaterializer.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.Kubernetes.EventPipeline.Services.EventPublishers;

public sealed class KubernetesEventPublisher<TKubernetesObject, TResource, TKey>(
    IKubernetesBackgroundQueue<TResource, TKey> backgroundQueue,
    IResourceMaterializer<TKubernetesObject, TResource, TKey> resourceMaterializer,
    INamespacePolicyProvider namespacePolicyProvider,
    ILogger<KubernetesEventPublisher<TKubernetesObject, TResource, TKey>> logger
) : IKubernetesEventPublisher<TKubernetesObject>
    where TKubernetesObject : class, IKubernetesObject<V1ObjectMeta>, new()
    where TResource : class, IEntity<TKey>
{
    public async Task Publish(
        WatcherScope scope,
        PipelineEventType eventType,
        CancellationToken ctx,
        TKubernetesObject? kubernetesObject = null,
        WatchFailure? failure = null,
        MalformedObject? malformed = null
    )
    {
        logger.LogDebug(
            "Sending to Queue - {kubernetesObjectType} - {watcherEventType} - {scope} - {kubernetesObjectName}",
            typeof(TKubernetesObject).Name,
            eventType,
            scope,
            kubernetesObject?.Metadata?.Name ?? malformed?.Name ?? "N/A"
        );

        ResourceLocation location = GetLocation(scope, kubernetesObject, malformed);

        // last guard of the namespace policy (watchers of excluded namespaces are not started, and cluster wide
        // watches filter them on the server); events without a resource are about the watcher and always pass
        if ((kubernetesObject is not null || malformed is not null) &&
            !namespacePolicyProvider.Get(scope.ContextName).IsAllowed(location.NamespaceName))
        {
            logger.LogDebug(
                "Dropped - {kubernetesObjectType} - {watcherEventType} - {scope} - namespace {namespace} is not allowed",
                typeof(TKubernetesObject).Name,
                eventType,
                scope,
                location.NamespaceName
            );

            return;
        }

        TResource? resource = null;
        Uid? resourceId = null;

        if (kubernetesObject?.Metadata?.Uid is not null)
        {
            resourceId = new Uid(kubernetesObject.Metadata.Uid);

            // an object that cannot be mapped is skipped, like a malformed one: an exception here would make the
            // watcher list everything again, and again, so one bad object would keep out its whole type
            try
            {
                resource = resourceMaterializer.Materialize(kubernetesObject);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Skipped object that could not be mapped - {kubernetesObjectType} - {watcherEventType} - {scope} - {namespace}/{name} - uid {uid} - {exceptionMessage}",
                    typeof(TKubernetesObject).Name,
                    eventType,
                    scope,
                    location.NamespaceName,
                    kubernetesObject.Metadata.Name,
                    kubernetesObject.Metadata.Uid,
                    ex.Message
                );

                eventType = PipelineEventType.Skipped;
                malformed = new MalformedObject(
                    kubernetesObject.Metadata.Uid,
                    kubernetesObject.Metadata.Name,
                    kubernetesObject.Metadata.NamespaceProperty,
                    kubernetesObject.Metadata.ResourceVersion,
                    ex
                );
            }
        }

        try
        {
            KubernetesEvent<TResource, TKey> kubernetesEvent = new(
                scope,
                location,
                eventType,
                resource,
                resourceId,
                failure,
                malformed
            );

            await backgroundQueue.QueueBackgroundWorkItemAsync(kubernetesEvent, ctx);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Watcher for {kubernetesObjectType} and scope {scope} could not enqueue {watcherEventType} - {exceptionMessage}",
                typeof(TKubernetesObject).Name,
                scope,
                eventType,
                ex.Message
            );
        }
    }

    // where the resource lives: the namespace of the object (none for cluster scoped kinds);
    // events without an object (Initialized, Flushed, Error, Throttled) are located at the scope itself
    private static ResourceLocation GetLocation(
        WatcherScope scope,
        TKubernetesObject? kubernetesObject,
        MalformedObject? malformed
    )
    {
        if (kubernetesObject is not null)
        {
            return new ResourceLocation(
                scope.ContextName,
                new NamespaceName(kubernetesObject.Metadata?.NamespaceProperty)
            );
        }

        if (malformed is not null)
        {
            return new ResourceLocation(scope.ContextName, new NamespaceName(malformed.Namespace));
        }

        return scope.ToResourceLocation();
    }
}
