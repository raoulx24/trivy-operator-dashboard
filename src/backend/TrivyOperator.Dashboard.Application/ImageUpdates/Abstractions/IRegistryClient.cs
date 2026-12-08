using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;

// the OCI distribution API of a registry; anonymous, or with a credential from the credentials folder, using the
// bearer token challenge flow; failures are returned as results, never thrown (except cancellation)
public interface IRegistryClient
{
    // HEAD /v2/<repo>/manifests/<tag>, accepting index and manifest media types
    Task<ManifestHeadResult> HeadManifest(RegistryEndpoint endpoint, ImageTag tag, CancellationToken ctx = default);

    // GET /v2/<repo>/manifests/<index digest>; only when the running digest is not the tag's digest
    Task<IndexChildrenResult> GetIndexChildren(
        RegistryEndpoint endpoint,
        Digest index,
        CancellationToken ctx = default
    );

    // GET /v2/<repo>/tags/list, following the Link header until maxTags tags are read (the page size is the
    // registry's: Quay answers 100 per page whatever is asked); the timeout applies to each page
    Task<TagListResult> GetTags(RegistryEndpoint endpoint, int maxTags, CancellationToken ctx = default);
}
