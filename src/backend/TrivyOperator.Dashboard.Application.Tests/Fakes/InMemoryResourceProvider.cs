using TrivyOperator.Dashboard.Domain.Shared.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

// the reports of the cluster; the summaries are the whole reports
internal sealed class InMemoryResourceProvider<TResource, TKey>(params IReadOnlyList<TResource> resources)
    : IResourceProvider<TResource, TKey>
    where TResource : IEntity<TKey>
    where TKey : notnull
{
    public Task<TResource?> GetResource(TKey key, CancellationToken ctx = default) =>
        Task.FromResult(resources.FirstOrDefault(x => x.Id.Equals(key)));

    public Task<IReadOnlyList<TResource>> GetResources(CancellationToken ctx = default) => Task.FromResult(resources);

    public Task<IReadOnlyList<TResource>> GetResources(IEnumerable<TKey> keys, CancellationToken ctx = default)
    {
        HashSet<TKey> wanted = [.. keys,];

        return Task.FromResult<IReadOnlyList<TResource>>([.. resources.Where(x => wanted.Contains(x.Id)),]);
    }

    public Task<TResource?> GetResourceSummary(TKey key, CancellationToken ctx = default) => GetResource(key, ctx);

    public Task<IReadOnlyList<TResource>> GetResourceSummaries(CancellationToken ctx = default) => GetResources(ctx);

    public Task<IReadOnlyList<TKey>> GetResourceIds(CancellationToken ctx = default) =>
        Task.FromResult<IReadOnlyList<TKey>>([.. resources.Select(x => x.Id),]);
}