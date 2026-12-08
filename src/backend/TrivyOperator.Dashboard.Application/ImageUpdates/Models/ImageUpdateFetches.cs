using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Models;

// internal cache entries of the hosted service, in memory only; an entry is removed as soon as no subject (active,
// or within its grace period, see ImageUpdateContextSubjects) uses it

// check A, per (registry, repository, tag): the digest the tag pointed to at the last fetch, and whether it is an
// index (multi-platform); Digest and IsIndex are kept from a previous successful fetch when a later refetch fails
public sealed record TagDigestFetch(
    ImageTagKey Key,
    RegistryResultStatus Status,
    Digest? Digest,
    bool IsIndex,
    string? ErrorMessage,
    Timestamp FetchedAt,
    Timestamp NextFetchAt
)
{
    public bool IsDue(Timestamp now) => now >= NextFetchAt;

    public TagDigestFetch MarkStale() => this with
    {
        NextFetchAt = new Timestamp(DateTime.MinValue),
    };
}

// the platform manifests of an index digest; the content of a digest never changes, so a successful fetch has no
// TTL; a failed one (Children null) is retried at NextFetchAt
public sealed record IndexChildrenFetch(
    Digest Index,
    IReadOnlySet<Digest>? Children,
    string? ErrorMessage,
    Timestamp NextFetchAt
)
{
    public bool IsDue(Timestamp now) => Children is null && now >= NextFetchAt;
}

// check B, per (registry, repository): when the tag list was last fetched (the list itself is not kept)
public sealed record TagListFetch(
    ImageRepositoryKey Key,
    RegistryResultStatus Status,
    bool Truncated,
    string? ErrorMessage,
    Timestamp FetchedAt,
    Timestamp NextFetchAt
)
{
    public bool IsDue(Timestamp now) => now >= NextFetchAt;

    public TagListFetch MarkStale() => this with
    {
        NextFetchAt = new Timestamp(DateTime.MinValue),
    };
}

// check B, per (registry, repository, tag): the newer tags selected from the repository's list at its last
// successful fetch; a tag seen for the first time after its repository's fetch has no entry, which makes the
// repository due
public sealed record NewerTagsFetch(ImageTagKey Key, NewerTagState State, NewerTags Tags, Timestamp FetchedAt);
