using TrivyOperator.Dashboard.Application.DigestLifetimes.Models;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.ValueObjects;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Models;

// one subject (a tag of a running digest) of the current context's namespaced vulnerability reports, with its result
// - Registry / Repository: normalized (docker.io, library/nginx); Tag null: referenced by digest only
// - TagState / UpstreamDigest: check A (does the tag still point to the running digest)
// - NewerTagState / NewerPatch / NewerMinor / NewerMajor: check B (newer tags of the same shape)
// - CheckedAt: the older of the two checks that ran ("last checked at")
// - NamespaceNames / Workloads: where this tag of the digest runs (the report occurrences), sorted
// - Rebuilds / LastRebuildAt: the rebuilds of the tag in the digest lifetimes range (see TagTimelines.From) / its latest
//   rebuild (any time); null when there are no digest lifetimes or no timeline of the tag (no tag)
// - AwaitingRescan: the build of this digest awaits a rescan: a later build of the tag already runs here and the reports
//   of this digest are older than it, so whether it still runs is known at the next scan ("running" is cluster wide)
public sealed record ImageUpdateInfoDto(
    string Registry,
    string Repository,
    string? Tag,
    string Digest,
    ImageUpdateStatus Status,
    ImageExclusionReason? ExclusionReason,
    TagDigestState TagState,
    string? UpstreamDigest,
    NewerTagState NewerTagState,
    string? NewerPatch,
    string? NewerMinor,
    string? NewerMajor,
    string? ErrorMessage,
    DateTime? CheckedAt,
    IReadOnlyList<string> NamespaceNames,
    int Workloads,
    int? Rebuilds,
    DateTime? LastRebuildAt,
    bool AwaitingRescan
);

public static class ImageUpdateInfoDtoExtensions
{
    public static ImageUpdateInfoDto ToImageUpdateInfoDto(
        this ImageUpdateInfo info,
        IReadOnlyList<string> namespaceNames,
        int workloads,
        TagTimelines timelines
    )
    {
        TagTimeline? timeline = info.Subject.TagKey is { } key ? timelines.ByTag.GetValueOrDefault(key) : null;

        return new ImageUpdateInfoDto(
            info.Subject.Repository.Registry.Value,
            info.Subject.Repository.Repo.Value,
            info.Subject.Tag?.Value,
            info.Subject.Digest.Value,
            info.Status,
            info.ExclusionReason,
            info.TagState,
            info.UpstreamDigest?.Value,
            info.NewerTagState,
            info.NewerTags.Patch?.Value,
            info.NewerTags.Minor?.Value,
            info.NewerTags.Major?.Value,
            info.ErrorMessage,
            info.CheckedAt?.Value,
            namespaceNames,
            workloads,
            timeline is null ? null : timelines.RebuildsInRange(timeline),
            timeline?.Builds.LastOrDefault(static x => x.IsDrift)?.FirstSeenAt.Value,
            timeline?.Builds.Any(x => x.AwaitingRescan && x.ClusterDigests.Contains(info.Subject.Digest)) ?? false
        );
    }
}
