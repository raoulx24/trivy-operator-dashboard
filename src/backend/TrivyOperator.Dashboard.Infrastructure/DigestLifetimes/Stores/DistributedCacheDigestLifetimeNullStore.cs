using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Stores;

// no persistence: nothing is kept, nothing is read
public sealed class DistributedCacheDigestLifetimeNullStore : IDigestLifetimeStore
{
    public bool IsEnabled => false;

    public Task<IReadOnlyDictionary<Digest, DigestLifetime>> GetAllAsync(CancellationToken ctx = default) =>
        Task.FromResult<IReadOnlyDictionary<Digest, DigestLifetime>>(new Dictionary<Digest, DigestLifetime>());

    public Task MergeAsync(IReadOnlyCollection<DigestLifetime> lifetimes, CancellationToken ctx = default) =>
        Task.CompletedTask;

    public Task<int> DeleteAsync(IReadOnlyCollection<Digest> digests, CancellationToken ctx = default) =>
        Task.FromResult(0);
}
