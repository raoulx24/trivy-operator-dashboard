using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;

public interface IDigestLifetimeStore
{
    // false: no persistence (the null store); the readers say "not available" instead of "nothing seen"
    bool IsEnabled { get; }

    // every lifetime, in one read (oldest running images, drift, retention)
    Task<IReadOnlyDictionary<Digest, DigestLifetime>> GetAllAsync(CancellationToken ctx = default);

    // merges each lifetime into the stored one (DigestLifetime.Merge), creating it when missing (the cluster and the
    // registry both create lifetimes); a concurrent write is never overwritten blindly
    Task MergeAsync(IReadOnlyCollection<DigestLifetime> lifetimes, CancellationToken ctx = default);

    // removes the lifetimes of these digests (retention decides which); returns how many were removed
    Task<int> DeleteAsync(IReadOnlyCollection<Digest> digests, CancellationToken ctx = default);
}
