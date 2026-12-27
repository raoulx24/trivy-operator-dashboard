using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Services;

// one subject's result from the fetch cache entries (no I/O); the exclusions are decided by the caller
// check A
// - no fetch: Pending; never fetched successfully: Error
// - the running digest is the tag's digest: Current; the tag points to a single manifest: Moved
// - the tag points to an index: Current when the running digest is one of its platform manifests, otherwise Moved;
//   Pending while the index is not fetched, Error when its fetch failed
// - a failed refetch keeps the previous digest (the result may be stale) and adds the error
// check B
// - a tag that is not a version: NotComparable; no newer tags yet: Pending, or Error when the list fetch failed
// - a failed refetch keeps the previous newer tags and adds the error; a truncated list adds a note
public static class ImageUpdateResolver
{
    public static ImageUpdateInfo Resolve(
        ImageUpdateSubject subject,
        TagDigestFetch? tagDigest,
        IndexChildrenFetch? indexChildren,
        NewerTagsFetch? newerTags,
        TagListFetch? tagList
    )
    {
        if (subject.Tag is not { } tag)
        {
            return ImageUpdateInfo.FromChecks(
                subject,
                TagDigestState.NotComparable,
                null,
                null,
                NewerTagState.NotComparable,
                NewerTags.None,
                null,
                null
            );
        }

        List<string> errors = [];
        (TagDigestState tagState, Timestamp? tagCheckedAt) =
            ResolveTagDigest(subject, tagDigest, indexChildren, errors);
        (NewerTagState newerState, NewerTags tags, Timestamp? newerCheckedAt) =
            ResolveNewerTags(tag, newerTags, tagList, errors);

        ImageUpdateInfo info = ImageUpdateInfo.FromChecks(
            subject,
            tagState,
            tagDigest?.Digest,
            tagCheckedAt,
            newerState,
            tags,
            newerCheckedAt,
            errors.Count == 0 ? null : string.Join(" | ", errors)
        );

        // check A's own moment only when its last fetch succeeded: a failed refetch keeps the previous digest, and its
        // moment is not a registry observation
        return tagDigest?.Status == RegistryResultStatus.Ok ? info : info with
        {
            TagCheckedAt = null,
        };
    }

    private static (TagDigestState State, Timestamp? CheckedAt) ResolveTagDigest(
        ImageUpdateSubject subject,
        TagDigestFetch? fetch,
        IndexChildrenFetch? indexChildren,
        List<string> errors
    )
    {
        if (fetch is null)
        {
            return (TagDigestState.Pending, null);
        }

        if (fetch.Status != RegistryResultStatus.Ok && fetch.ErrorMessage is not null)
        {
            errors.Add(fetch.ErrorMessage);
        }

        if (fetch.Digest is not { } upstream)
        {
            return (TagDigestState.Error, fetch.FetchedAt);
        }

        if (upstream == subject.Digest)
        {
            return (TagDigestState.Current, fetch.FetchedAt);
        }

        if (!fetch.IsIndex)
        {
            return (TagDigestState.Moved, fetch.FetchedAt);
        }

        if (indexChildren is null)
        {
            return (TagDigestState.Pending, null);
        }

        if (indexChildren.Children is null)
        {
            if (indexChildren.ErrorMessage is not null)
            {
                errors.Add(indexChildren.ErrorMessage);
            }

            return (TagDigestState.Error, fetch.FetchedAt);
        }

        return (indexChildren.Children.Contains(subject.Digest) ? TagDigestState.Current : TagDigestState.Moved,
            fetch.FetchedAt);
    }

    private static (NewerTagState State, NewerTags Tags, Timestamp? CheckedAt) ResolveNewerTags(
        ImageTag tag,
        NewerTagsFetch? fetch,
        TagListFetch? tagList,
        List<string> errors
    )
    {
        if (!TagVersion.TryParse(tag.Value, out _))
        {
            return (NewerTagState.NotComparable, NewerTags.None, null);
        }

        if (tagList is { Status: not RegistryResultStatus.Ok, ErrorMessage: { } error, })
        {
            errors.Add(error);
        }

        if (fetch is null)
        {
            return tagList is null or { Status: RegistryResultStatus.Ok, }
                ? (NewerTagState.Pending, NewerTags.None, null)
                : (NewerTagState.Error, NewerTags.None, tagList.FetchedAt);
        }

        if (tagList?.Truncated == true)
        {
            errors.Add(
                "The tag list is not complete (MaxTagsPerRepository was reached, or the next page is on another " +
                "host); newer tags may be missing."
            );
        }

        return (fetch.State, fetch.Tags, fetch.FetchedAt);
    }
}
