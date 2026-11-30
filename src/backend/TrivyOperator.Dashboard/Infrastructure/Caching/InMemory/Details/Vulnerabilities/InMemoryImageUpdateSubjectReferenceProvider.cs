using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.CacheEntries;

namespace TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.Details.Vulnerabilities;

// the image update subjects of the active images: every occurrence (each tag) of every namespaced vulnerability
// report, per context; occurrences whose image cannot be parsed are skipped
public sealed class InMemoryImageUpdateSubjectReferenceProvider(
    IResourceDictionaryCache<Digest, CacheEntry<VulnerabilityReportSlim, Digest>> cache
) : InMemoryDetailReferenceProvider<VulnerabilityReportSlim, Digest, ImageUpdateSubject>(cache)
{
    protected override IEnumerable<ImageUpdateSubject> GetIds(VulnerabilityReportSlim slim)
    {
        foreach (ReportImageOccurrence occurrence in slim.Occurrences)
        {
            if (ImageUpdateSubject.TryFrom(occurrence.ImageMeta, slim.ImageDigest, out ImageUpdateSubject subject))
            {
                yield return subject;
            }
        }
    }
}
