using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.Tests.Fakes;

internal sealed class InMemoryDigestLifetimeStore : IDigestLifetimeStore
{
    private readonly Dictionary<Digest, DigestLifetime> lifetimes = [];

    // the lifetimes of each write
    public List<IReadOnlyCollection<DigestLifetime>> Writes { get; } = [];

    // the next write fails
    public bool FailNextWrite { get; set; }

    public DigestLifetime this[Digest digest] => lifetimes[digest];

    public bool IsEnabled { get; init; } = true;

    public Task<IReadOnlyDictionary<Digest, DigestLifetime>> GetAllAsync(CancellationToken ctx = default) =>
        Task.FromResult<IReadOnlyDictionary<Digest, DigestLifetime>>(lifetimes);

    public Task MergeAsync(IReadOnlyCollection<DigestLifetime> added, CancellationToken ctx = default)
    {
        if (FailNextWrite)
        {
            FailNextWrite = false;

            throw new IOException("made-up failure");
        }

        Writes.Add(added);
        foreach (DigestLifetime lifetime in added)
        {
            lifetimes[lifetime.Digest] = lifetimes.TryGetValue(lifetime.Digest, out DigestLifetime? stored)
                ? stored.Merge(lifetime) : lifetime;
        }

        return Task.CompletedTask;
    }

    public Task<int> DeleteAsync(IReadOnlyCollection<Digest> digests, CancellationToken ctx = default) =>
        Task.FromResult(digests.Count(lifetimes.Remove));
}