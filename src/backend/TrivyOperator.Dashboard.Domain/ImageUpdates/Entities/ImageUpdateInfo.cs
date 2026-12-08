using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;

// the result for one subject: check A (tag digest) and check B (newer tags), each with its own state
// UpstreamDigest is what the tag points to now (when check A has run); CheckedAt is the older of the two checks
// that ran ("last checked at"), null when none did; TagCheckedAt is check A's own moment (null when it has not run)
public sealed record ImageUpdateInfo(
    ImageUpdateSubject Subject,
    ImageUpdateStatus Status,
    ImageExclusionReason? ExclusionReason,
    TagDigestState TagState,
    Digest? UpstreamDigest,
    NewerTagState NewerTagState,
    NewerTags NewerTags,
    string? ErrorMessage,
    Timestamp? CheckedAt,
    Timestamp? TagCheckedAt
)
{
    public static ImageUpdateInfo Pending(ImageUpdateSubject subject) =>
        new(
            subject,
            ImageUpdateStatus.Pending,
            null,
            TagDigestState.Pending,
            null,
            NewerTagState.Pending,
            NewerTags.None,
            null,
            null,
            null
        );

    public static ImageUpdateInfo Excluded(ImageUpdateSubject subject, ImageExclusionReason reason) =>
        new(
            subject,
            ImageUpdateStatus.Excluded,
            reason,
            TagDigestState.NotComparable,
            null,
            NewerTagState.NotComparable,
            NewerTags.None,
            null,
            null,
            null
        );

    // the status follows the two checks: both pending -> Pending, both failed -> Error, otherwise Checked
    // errorMessage: the error(s) of the failed check(s), if any
    public static ImageUpdateInfo FromChecks(
        ImageUpdateSubject subject,
        TagDigestState tagState,
        Digest? upstreamDigest,
        Timestamp? tagCheckedAt,
        NewerTagState newerTagState,
        NewerTags newerTags,
        Timestamp? newerTagsCheckedAt,
        string? errorMessage
    )
    {
        ImageUpdateStatus status = (tagState, newerTagState) switch
        {
            (TagDigestState.Pending, NewerTagState.Pending) => ImageUpdateStatus.Pending,
            (TagDigestState.Error, NewerTagState.Error) => ImageUpdateStatus.Error,
            _ => ImageUpdateStatus.Checked,
        };

        Timestamp? checkedAt = (tagCheckedAt, newerTagsCheckedAt) switch
        {
            ({ } a, { } b) => a < b ? a : b,
            ({ } a, null) => a,
            (null, { } b) => b,
            _ => null,
        };

        return new ImageUpdateInfo(
            subject,
            status,
            null,
            tagState,
            upstreamDigest,
            newerTagState,
            newerTags,
            errorMessage,
            checkedAt,
            tagCheckedAt
        );
    }
}
