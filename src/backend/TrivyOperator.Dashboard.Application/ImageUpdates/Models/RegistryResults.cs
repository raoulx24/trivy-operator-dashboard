using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Models;

public enum RegistryResultStatus
{
    Ok,
    NotFound,

    // 401 / 403, also after a credential from the credentials folder was used
    Unauthorized,

    // 429; RetryAfter is set when the registry said when to retry
    RateLimited,
    Error,
}

// HEAD of a tag's manifest: the digest the tag points to now (an index for multi-arch images)
public sealed record ManifestHeadResult(
    RegistryResultStatus Status,
    Digest? Digest,
    string? MediaType,
    string? ErrorMessage,
    TimeSpan? RetryAfter
)
{
    public static ManifestHeadResult Ok(Digest digest, string? mediaType) => new(
        RegistryResultStatus.Ok,
        digest,
        mediaType,
        null,
        null
    );

    public static ManifestHeadResult Failed(
        RegistryResultStatus status,
        string? errorMessage,
        TimeSpan? retryAfter = null
    ) =>
        new(status, null, null, errorMessage, retryAfter);
}

// the platform manifests of an index (attestation entries excluded); empty for a single-platform manifest
public sealed record IndexChildrenResult(
    RegistryResultStatus Status,
    IReadOnlySet<Digest> Children,
    string? ErrorMessage,
    TimeSpan? RetryAfter
)
{
    public static IndexChildrenResult Ok(IReadOnlySet<Digest> children) =>
        new(RegistryResultStatus.Ok, children, null, null);

    public static IndexChildrenResult Failed(
        RegistryResultStatus status,
        string? errorMessage,
        TimeSpan? retryAfter = null
    ) =>
        new(status, new HashSet<Digest>(), errorMessage, retryAfter);
}

// all the tags of a repository (every page); Truncated when the tag cap was reached or the next page was refused (it is
// on another host); Pages: the requests made
// the list is used once, to select the newer tags, and never kept
public sealed record TagListResult(
    RegistryResultStatus Status,
    IReadOnlyList<string> Tags,
    bool Truncated,
    int Pages,
    string? ErrorMessage,
    TimeSpan? RetryAfter
)
{
    public static TagListResult Ok(IReadOnlyList<string> tags, bool truncated, int pages) =>
        new(RegistryResultStatus.Ok, tags, truncated, pages, null, null);

    public static TagListResult Failed(
        RegistryResultStatus status,
        string? errorMessage,
        TimeSpan? retryAfter = null,
        int pages = 1
    ) =>
        new(status, [], false, pages, errorMessage, retryAfter);
}
