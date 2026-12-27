using System.Globalization;
using System.Text.Json;
using NSubstitute.ExceptionExtensions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.CustomResources;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.VulnerabilityReports.Models;
using k8s;
using k8s.Models;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Kubernetes.CustomResources;

// the list of the API server is a string: a letter is a good object, a "!" is one that cannot be read; the continue
// token is the position of the next one
public sealed class CustomResourcePageReaderTests
{
    private const string Version = "42";

    private readonly List<string> calls = [];
    private string objects = string.Empty;

    // an exception instead of the answer for this token
    private (string Token, Exception Exception)? failure;

    [Fact]
    public async Task Good_page_is_read_with_one_call()
    {
        objects = "abcde";

        ResourcePage<VulnerabilityReportCr> page = await Read(3, null);

        Assert.Equal("abc", Names(page));
        Assert.Equal(("3", Version), (page.ContinueToken, page.ResourceVersion));
        Assert.Equal(["typed 3 at 0",], calls);
    }

    [Theory]
    [InlineData("ab!de", 5, "abde", 1, null)]
    [InlineData("!!c", 5, "c", 2, null)]
    [InlineData("!", 5, "", 1, null)]
    // the page ends where the good one would have ended, so nothing is read twice and nothing is left out
    [InlineData("a!cde", 3, "ac", 1, "3")]
    [InlineData("ab!de", 3, "ab", 1, "3")]
    public async Task Malformed_object_does_not_lose_the_others(
        string list,
        int limit,
        string good,
        int malformed,
        string? next
    )
    {
        objects = list;

        ResourcePage<VulnerabilityReportCr> page = await Read(limit, null);

        Assert.Equal(good, Names(page));
        Assert.Equal(malformed, page.Malformed.Count);
        Assert.Equal(next, page.ContinueToken);
        Assert.Equal(Version, page.ResourceVersion);
    }

    [Fact]
    public async Task Pages_after_the_first_one_go_on_from_their_token()
    {
        objects = "ab!def";

        ResourcePage<VulnerabilityReportCr> page = await Read(3, "2");

        Assert.Equal("de", Names(page));
        Assert.Equal("!2", Assert.Single(page.Malformed).Name);
        Assert.Equal("5", page.ContinueToken);
    }

    [Fact]
    public async Task Without_a_limit_everything_is_read()
    {
        objects = "a!cdefgh";

        ResourcePage<VulnerabilityReportCr> page = await Read(null, null);

        Assert.Equal("acdefgh", Names(page));
        Assert.Null(page.ContinueToken);
    }

    // the watcher decides what to do: after a 410 it starts the list again
    [Theory]
    [InlineData("ab", "0")]
    // in the middle of reading one by one
    [InlineData("a!cd", "2")]
    public async Task Failure_of_the_server_is_not_taken_for_a_malformed_object(string list, string token)
    {
        objects = list;
        KubernetesException gone = new(new V1Status { Code = 410, });
        failure = (token, gone);

        Assert.Same(gone, await Assert.ThrowsAsync<KubernetesException>(() => Read(5, null)));
    }

    private static string Names(ResourcePage<VulnerabilityReportCr> page) =>
        string.Concat(page.Items.Select(x => x.Metadata.Name));

    private Task<ResourcePage<VulnerabilityReportCr>> Read(int? limit, string? token) =>
        CustomResourcePageReader.Read(ReadTyped, ReadRaw, limit, token, TestContext.Current.CancellationToken);

    private Task<ResourcePage<VulnerabilityReportCr>> ReadTyped(int? limit, string? token, CancellationToken ctx)
    {
        calls.Add($"typed {limit} at {token ?? "0"}");
        (string items, string? next) = Slice(limit, token);

        // as the client throws it
        return items.Contains('!') ? throw new InvalidOperationException("list", new JsonException("made-up")) :
            Task.FromResult(
                new ResourcePage<VulnerabilityReportCr>(
                    [
                        .. items.Select(x => new VulnerabilityReportCr
                            {
                                Metadata = new V1ObjectMeta { Name = x.ToString(), },
                            }
                        ),
                    ],
                    [],
                    next,
                    Version
                )
            );
    }

    private Task<JsonElement> ReadRaw(string? token, CancellationToken ctx)
    {
        (_, string? next) = Slice(1, token);

        return Task.FromResult(
            JsonSerializer.SerializeToElement(
                new
                {
                    metadata = new Dictionary<string, string?> { ["continue"] = next, ["resourceVersion"] = Version, },
                    items = new object[] { new { metadata = new { name = $"!{token ?? "0"}", }, report = 1, }, },
                }
            )
        );
    }

    private (string Items, string? Next) Slice(int? limit, string? token)
    {
        if (failure is { } expected && expected.Token == (token ?? "0"))
        {
            throw expected.Exception;
        }

        int from = int.Parse(token ?? "0", CultureInfo.InvariantCulture);
        int to = Math.Min(objects.Length, from + (limit ?? objects.Length));

        return (objects[from..to], to < objects.Length ? to.ToString(CultureInfo.InvariantCulture) : null);
    }
}