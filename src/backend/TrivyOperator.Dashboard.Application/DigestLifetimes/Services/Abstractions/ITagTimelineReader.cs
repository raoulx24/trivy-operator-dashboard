using TrivyOperator.Dashboard.Application.DigestLifetimes.Models;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.DigestLifetimes.Services.Abstractions;

// the tag timelines (TagTimelineBuilder) of the running digests, from the digest lifetimes, with the range they cover
public interface ITagTimelineReader
{
    // false: no digest lifetimes (the null store): there are no timelines to read
    bool IsEnabled { get; }

    // one read of the lifetimes; running: the digests that run now (in the scope of the caller)
    Task<TagTimelines> Read(IReadOnlySet<Digest> running, CancellationToken ctx = default);
}
