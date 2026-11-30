using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Models;

// one subject (a tag of a running digest) of the current context's namespaced vulnerability reports, with its result
// - Registry / Repository: normalized (docker.io, library/nginx); Tag null: referenced by digest only
// - TagState / UpstreamDigest: check A (does the tag still point to the running digest)
// - NewerTagState / NewerPatch / NewerMinor / NewerMajor: check B (newer tags of the same shape)
// - CheckedAt: the older of the two checks that ran ("last checked at")
// - NamespaceNames / Workloads: where this tag of the digest runs (the report occurrences), sorted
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
    int Workloads);

public static class ImageUpdateInfoDtoExtensions
{
    public static ImageUpdateInfoDto ToImageUpdateInfoDto(
        this ImageUpdateInfo info,
        IReadOnlyList<string> namespaceNames,
        int workloads) =>
        new(
            Registry: info.Subject.Repository.Registry.Value,
            Repository: info.Subject.Repository.Repo.Value,
            Tag: info.Subject.Tag?.Value,
            Digest: info.Subject.Digest.Value,
            Status: info.Status,
            ExclusionReason: info.ExclusionReason,
            TagState: info.TagState,
            UpstreamDigest: info.UpstreamDigest?.Value,
            NewerTagState: info.NewerTagState,
            NewerPatch: info.NewerTags.Patch?.Value,
            NewerMinor: info.NewerTags.Minor?.Value,
            NewerMajor: info.NewerTags.Major?.Value,
            ErrorMessage: info.ErrorMessage,
            CheckedAt: info.CheckedAt?.Value,
            NamespaceNames: namespaceNames,
            Workloads: workloads);
}
