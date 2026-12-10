using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.CacheEntries;

namespace TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.Details.Vulnerabilities;

// the running images with their OS: one per namespaced vulnerability report (digest), per context; the reports without
// a valid OS are skipped (as the base OS widget does)
public sealed class InMemoryEolImageReferenceProvider(
    IResourceDictionaryCache<Digest, CacheEntry<VulnerabilityReportSlim, Digest>> cache
) : InMemoryDetailReferenceProvider<VulnerabilityReportSlim, Digest, EolImage>(cache)
{
    protected override IEnumerable<EolImage> GetIds(VulnerabilityReportSlim slim)
    {
        EolSubject subject = EolSubject.FromOs(slim.Os);

        if (subject.IsValid)
        {
            yield return new EolImage(slim.ImageDigest, subject);
        }
    }
}
