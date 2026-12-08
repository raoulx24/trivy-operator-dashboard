using TrivyOperator.Dashboard.Application.DigestLifetimes.Queries.Models;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Models;

// the builds of one tag (the history of an image of the image updates page), oldest first, as far as the digest
// lifetimes keep them; "running" is cluster wide
// - IsAvailable: false when there are no digest lifetimes; Builds is empty when nothing of the tag runs
// - From: the first day of the range in which its rebuilds are known (see TagTimelines.From)
// - UpstreamAhead: the build the registry saw last does not run here; MixedRunning: 2+ of its builds run now (the ones
//   awaiting a rescan not counted); AwaitingRescan: one of its builds awaits a rescan
public sealed record ImageTagBuildsDto(
    bool IsAvailable,
    DateOnly From,
    bool IsFloating,
    bool UpstreamAhead,
    bool MixedRunning,
    bool AwaitingRescan,
    IReadOnlyList<TagBuildDto> Builds
);
