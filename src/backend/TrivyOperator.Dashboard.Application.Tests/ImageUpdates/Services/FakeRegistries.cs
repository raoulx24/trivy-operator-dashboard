using System.Collections.Concurrent;
using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Application.Tests.ImageUpdates.Services;

// all the registries; the requests are kept as "HEAD host/path:tag", "INDEX digest" and "TAGS host/path"
internal sealed class FakeRegistries : IRegistryClient
{
    private readonly ConcurrentQueue<string> requests = new();

    // by tag; a tag without an answer has the digest that runs
    public Dictionary<string, ManifestHeadResult> Heads { get; } = [];

    public IndexChildrenResult Index { get; set; } = IndexChildrenResult.Ok(new HashSet<Digest>());

    // by host/path; a repository without an answer has no other tags
    public Dictionary<string, TagListResult> Tags { get; } = [];

    // the requests since the last call, sorted: they run in parallel
    public string[] TakeRequests()
    {
        List<string> result = [];
        while (requests.TryDequeue(out string? request))
        {
            result.Add(request);
        }

        return [.. result.Order(StringComparer.Ordinal),];
    }

    public Task<ManifestHeadResult> HeadManifest(
        RegistryEndpoint endpoint,
        ImageTag tag,
        CancellationToken ctx = default
    )
    {
        requests.Enqueue($"HEAD {endpoint}:{tag}");

        return Task.FromResult(
            Heads.GetValueOrDefault($"{endpoint}:{tag}") ?? ManifestHeadResult.Ok(TestReports.ImageDigest, null)
        );
    }

    public Task<IndexChildrenResult> GetIndexChildren(
        RegistryEndpoint endpoint,
        Digest index,
        CancellationToken ctx = default
    )
    {
        requests.Enqueue($"INDEX {index}");

        return Task.FromResult(Index);
    }

    public Task<TagListResult> GetTags(RegistryEndpoint endpoint, int maxTags, CancellationToken ctx = default)
    {
        requests.Enqueue($"TAGS {endpoint}");

        return Task.FromResult(Tags.GetValueOrDefault($"{endpoint}") ?? TagListResult.Ok([], false, 1));
    }
}