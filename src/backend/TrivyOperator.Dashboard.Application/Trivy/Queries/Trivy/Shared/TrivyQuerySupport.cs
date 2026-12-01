using TrivyOperator.Dashboard.Application.Shared.Queries;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities.Abstracts;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;

public static class TrivyQuerySupport
{
    public static async Task<IReadOnlyList<TResource>> GetResources<TResource, TId>(
        IResourceProvider<TResource, TId> resourceProvider,
        string? namespaceName,
        CancellationToken ctx = default)
        where TResource : ITrivyReport<TResource, TId>
    {
        IReadOnlyList<TResource> summaries =
            await resourceProvider.GetResourceSummaries(ctx);

        NamespaceName ns = new(namespaceName);

        // filter summaries first to avoid fetching reports we don't need
        IReadOnlyList<TId> ids =
        [
            .. summaries
                .Where(x => namespaceName is null || x.HasNamespaceName(ns))
                .Select(x => x.Id),
        ];

        return await resourceProvider.GetResources(ids, ctx);
    }
    
    // the reports a page asked for (see TrivyReportFilter): in one of the namespaces and with one of the severities;
    // the trimming of the details is done by the mappers
    public static async Task<IReadOnlyList<TResource>> GetResources<TResource, TId>(
        IResourceProvider<TResource, TId> resourceProvider,
        TrivyReportFilter filter,
        CancellationToken ctx = default)
        where TResource : IHasSeverityCounters, ITrivyReport<TResource, TId>
    {
        // no filter: the reports can be fetched directly
        if (!filter.HasNamespaceFilter && !filter.HasSeverityFilter)
        {
            return await resourceProvider.GetResources(ctx);
        }

        IReadOnlyList<TResource> summaries = await resourceProvider.GetResourceSummaries(ctx);

        IReadOnlyList<NamespaceName>? namespaceNames = filter.NamespaceNames?.Select(static x => new NamespaceName(x)).ToList();
        IReadOnlySet<int>? severityIds = filter.IncludedSeverityIds;

        // filter summaries first to avoid fetching reports we don't need
        IReadOnlyList<TId> ids =
        [
            .. summaries
                .Where(x =>
                    (namespaceNames is null || namespaceNames.Any(x.HasNamespaceName)) &&
                    (severityIds is null || x.SeverityCounters.HasAnyOf(severityIds)))
                .Select(x => x.Id),
        ];

        return await resourceProvider.GetResources(ids, ctx);
    }

    public static async Task<TResource?> GetImageDigestReportDtoByUid<TResource>(
        IResourceProvider<TResource, Digest> resourceProvider,
        string uid,
        CancellationToken ctx = default)
    where TResource : class, IImageReport<TResource>
    {
        IReadOnlyList<TResource> values =
            await resourceProvider.GetResourceSummaries(ctx);

        Uid valueUid = new(uid);

        Digest? digest = values
            .FirstOrDefault(x =>
                x.Occurrences.Any(y => y.Metadata.Uid == valueUid))?
            .ImageDigest;

        if (digest is not { } d)
            return null;

        return await resourceProvider.GetResource(d, ctx); 
    }

    public static async Task<IReadOnlySet<string>> GetActiveNamespaces<TResource>(
        IResourceProvider<TResource, Uid> resourceProvider,
        CancellationToken ctx = default
    )
        where TResource : IResourceReport<TResource>
    {
        IReadOnlyList<TResource> resources = await resourceProvider.GetResourceSummaries(ctx);

        return resources
            .Select(r => r.Metadata.NamespaceName.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static async Task<IReadOnlySet<string>> GetActiveNamespaces<TResource>(
        IResourceProvider<TResource, Digest> resourceProvider,
        CancellationToken ctx = default
    )
        where TResource : IImageReport<TResource>
    {
        IReadOnlyList<TResource> resources = await resourceProvider.GetResourceSummaries(ctx);

        return resources
            .SelectMany(r => r.Occurrences)
            .Select(o => o.Metadata.NamespaceName.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }


}
