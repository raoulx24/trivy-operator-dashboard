using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Application.DigestLifetimes.Models;

// the tag timelines of the running digests, and the range in which their rebuilds are known
// - From: the first day of the range, the later of the recording start (the earliest digest first seen in the cluster)
//   and today minus the retention (before it the inactive digests are removed, so rebuilds there cannot be known); the
//   range ends today
// - RecordingStartedAt: the earliest digest first seen in the cluster (null: nothing recorded yet)
public sealed record TagTimelines(
    DateOnly From,
    Timestamp? RecordingStartedAt,
    IReadOnlyDictionary<ImageTagKey, TagTimeline> ByTag
)
{
    public static readonly TagTimelines None = new(
        DateOnly.FromDateTime(DateTime.UtcNow),
        null,
        new Dictionary<ImageTagKey, TagTimeline>()
    );

    public Timestamp Since => new(From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

    // the rebuilds of the tag first seen in the range
    public int RebuildsInRange(TagTimeline timeline) => timeline.Builds.Count(x => x.IsDrift && x.FirstSeenAt >= Since);
}
