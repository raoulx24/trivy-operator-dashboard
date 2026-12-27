using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Credentials;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Services;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.ImageUpdates.Services;

// a fake registry at registry.example.com, with its token service at auth.example.com
// a request is written as "METHOD address [Authorization]"
public sealed class RegistryClientTests
{
    private const string Api = "https://registry.example.com/v2/team/app";
    private const string Realm = "https://auth.example.com/token";
    private const string TokenRequest = $"GET {Realm}?service=registry&scope=repository%3Ateam%2Fapp%3Apull";
    private const string Secret = "s3cret";

    private static readonly RegistryEndpoint Endpoint =
        new("registry.example.com", "registry.example.com", "team/app");

    private static readonly RegistryCredential UserPassword = new("user", Secret, null, null, "file:registry");
    private static readonly string Basic = $"[Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes($"user:{Secret}"))}]";

    private readonly RegistryClient client;
    private readonly IRegistryCredentialProvider credentials = Substitute.For<IRegistryCredentialProvider>();
    private readonly ILogger<RegistryClient> logger = Substitute.For<ILogger<RegistryClient>>();
    private readonly FakeRegistry registry = new();

    public RegistryClientTests()
    {
        credentials.Find(default!, default!).ReturnsForAnyArgs((RegistryCredential?)null);
        IOptionsMonitor<ImageUpdatesOptions> options = Substitute.For<IOptionsMonitor<ImageUpdatesOptions>>();
        options.CurrentValue.Returns(new ImageUpdatesOptions());

        client = new RegistryClient(new HttpClient(registry), credentials, new RegistryTokenCache(), options, logger);
    }

    [Fact]
    public async Task Digest_of_a_tag_is_read_from_the_header()
    {
        registry.Answer = _ => WithDigest("sha256:abc");

        ManifestHeadResult result = await Head();

        Assert.Equal((RegistryResultStatus.Ok, new Digest("sha256:abc")), (result.Status, result.Digest));
        Assert.Equal([$"HEAD {Api}/manifests/1.0",], registry.Requests);
    }

    // SHA-256 of "hello"
    [Fact]
    public async Task Missing_digest_header_is_computed_from_the_manifest()
    {
        registry.Answer = _ => new HttpResponseMessage { Content = new StringContent("hello"), };

        ManifestHeadResult result = await Head();

        Assert.Equal(
            "sha256:2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824",
            result.Digest?.Value
        );
    }

    [Fact]
    public async Task Anonymous_token_is_fetched_once_and_used_again()
    {
        registry.Answer = RequireToken();

        Assert.Equal(RegistryResultStatus.Ok, (await Head()).Status);
        Assert.Equal(RegistryResultStatus.Ok, (await Head()).Status);

        Assert.Equal(
            [
                $"HEAD {Api}/manifests/1.0", TokenRequest, $"HEAD {Api}/manifests/1.0 [Bearer token1]",
                $"HEAD {Api}/manifests/1.0 [Bearer token1]",
            ],
            registry.Requests
        );
    }

    [Fact]
    public async Task Rejected_token_is_replaced()
    {
        registry.Answer = RequireToken();
        await Head();
        registry.ValidToken = "token2";
        registry.Requests.Clear();

        Assert.Equal(RegistryResultStatus.Ok, (await Head()).Status);

        Assert.Equal(
            [
                $"HEAD {Api}/manifests/1.0 [Bearer token1]", TokenRequest, $"HEAD {Api}/manifests/1.0 [Bearer token2]",
            ],
            registry.Requests
        );
    }

    [Fact]
    public async Task Password_goes_only_to_the_token_service()
    {
        Use(UserPassword);
        registry.Answer = RequireToken();

        await Head();

        Assert.Equal(
            [
                $"HEAD {Api}/manifests/1.0", $"{TokenRequest} {Basic}", $"HEAD {Api}/manifests/1.0 [Bearer token1]",
            ],
            registry.Requests
        );
    }

    // the address of the token service comes from the answer of the registry
    [Theory]
    [InlineData("http://auth.example.com/token")]
    [InlineData("/token")]
    [InlineData("")]
    public async Task Nothing_is_sent_to_a_token_service_without_https(string realm)
    {
        registry.Answer = RequireToken(realm);

        foreach (RegistryCredential credential in
                 new[] { UserPassword, new RegistryCredential(null, null, Secret, null, "file:registry"), })
        {
            Use(credential);
            registry.Requests.Clear();

            Assert.Equal(RegistryResultStatus.Unauthorized, (await Head()).Status);
            Assert.Equal([$"HEAD {Api}/manifests/1.0",], registry.Requests);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Basic_challenge_is_answered_only_with_a_credential(bool hasCredential)
    {
        Use(hasCredential ? UserPassword : null);
        registry.Answer = request => request.Headers.Authorization is null
            ? Challenge("Basic", "realm=\"registry\"") : WithDigest("sha256:abc");

        ManifestHeadResult result = await Head();

        Assert.Equal(hasCredential ? RegistryResultStatus.Ok : RegistryResultStatus.Unauthorized, result.Status);
        Assert.Equal(
            hasCredential ? [$"HEAD {Api}/manifests/1.0", $"HEAD {Api}/manifests/1.0 {Basic}",]
                : [$"HEAD {Api}/manifests/1.0",],
            registry.Requests
        );
    }

    [Fact]
    public async Task Registry_token_is_used_as_it_is()
    {
        Use(new RegistryCredential(null, null, null, Secret, "file:registry"));
        registry.Answer = RequireToken();

        Assert.Equal(RegistryResultStatus.Unauthorized, (await Head()).Status);

        Assert.Equal([$"HEAD {Api}/manifests/1.0 [Bearer {Secret}]",], registry.Requests);
    }

    // in the body, never in the address, which ends up in the logs of proxies
    [Fact]
    public async Task Identity_token_is_posted()
    {
        Use(new RegistryCredential(null, null, Secret, null, "file:registry"));
        registry.Answer = RequireToken();

        Assert.Equal(RegistryResultStatus.Ok, (await Head()).Status);

        Assert.Equal($"POST {Realm}", registry.Requests[1]);
        Assert.Contains("grant_type=refresh_token", registry.TokenForm);
        Assert.Contains($"refresh_token={Secret}", registry.TokenForm);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, RegistryResultStatus.NotFound)]
    [InlineData(HttpStatusCode.Unauthorized, RegistryResultStatus.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, RegistryResultStatus.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests, RegistryResultStatus.RateLimited)]
    [InlineData(HttpStatusCode.BadGateway, RegistryResultStatus.Error)]
    public async Task Status_code_gives_the_result(HttpStatusCode statusCode, RegistryResultStatus expected)
    {
        registry.Answer = _ =>
        {
            HttpResponseMessage response = new(statusCode);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30));

            return response;
        };

        ManifestHeadResult head = await Head();
        TagListResult tags = await Tags();

        Assert.Equal((expected, expected), (head.Status, tags.Status));
        // only a limit says when to come back
        Assert.Equal(expected == RegistryResultStatus.RateLimited ? TimeSpan.FromSeconds(30) : null, head.RetryAfter);
    }

    [Fact]
    public async Task Failures_become_results_without_secrets()
    {
        Exception[] failures =
            [new HttpRequestException("no route"), new TaskCanceledException(), new InvalidOperationException(),];

        foreach (Exception failure in failures)
        {
            registry.Answer = _ => throw failure;
            Assert.Equal(RegistryResultStatus.Error, (await Head()).Status);
        }

        registry.Answer = _ => new HttpResponseMessage { Content = new StringContent("<html>"), };
        Assert.Equal(RegistryResultStatus.Error, (await Tags()).Status);

        // the token service refuses the password
        Use(UserPassword);
        Func<HttpRequestMessage, HttpResponseMessage> requireToken = RequireToken();
        registry.Answer = request => request.RequestUri!.Host == "auth.example.com"
            ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : requireToken(request);
        ManifestHeadResult refused = await Head();

        Assert.Equal(RegistryResultStatus.Unauthorized, refused.Status);
        string[] texts =
        [
            refused.ErrorMessage ?? string.Empty,
            .. logger.ReceivedCalls().SelectMany(x => x.GetArguments()).Select(x => x?.ToString() ?? string.Empty),
        ];
        Assert.Contains(texts, x => x.Contains("file:registry"));
        Assert.DoesNotContain(texts, x => x.Contains(Secret) || x.Contains(Basic[7..^1]));
    }

    [Fact]
    public async Task Stopping_the_app_is_not_a_failure()
    {
        using CancellationTokenSource stopping = new();
        await stopping.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.HeadManifest(Endpoint, new ImageTag("1.0"), stopping.Token)
        );
    }

    [Theory]
    [InlineData("/v2/team/app/tags/list?last=1.1&n=1000")]
    [InlineData("https://registry.example.com/v2/team/app/tags/list?last=1.1&n=1000")]
    public async Task Tags_are_read_page_by_page(string next)
    {
        registry.Answer = request =>
            request.RequestUri!.Query.Contains("last") ? Tags(null, "1.2") : Tags(next, "1.0", "1.1");

        TagListResult result = await Tags();

        Assert.Equal(["1.0", "1.1", "1.2",], result.Tags);
        Assert.Equal((2, false), (result.Pages, result.Truncated));
        Assert.Equal(
            [$"GET {Api}/tags/list?n=1000", $"GET {Api}/tags/list?last=1.1&n=1000",],
            registry.Requests
        );
    }

    // the credential of the registry would go with the request
    [Theory]
    [InlineData("https://evil.example.com/v2/team/app/tags/list?last=1.1")]
    [InlineData("//evil.example.com/v2/team/app/tags/list?last=1.1")]
    [InlineData("http://registry.example.com/v2/team/app/tags/list?last=1.1")]
    [InlineData("https://registry.example.com:8443/v2/team/app/tags/list?last=1.1")]
    [InlineData("https://registry.example.com@evil.example.com/v2/team/app/tags/list?last=1.1")]
    public async Task Next_page_on_another_host_is_not_followed(string next)
    {
        registry.Answer = _ => Tags(next, "1.0");

        TagListResult result = await Tags();

        Assert.Equal(["1.0",], result.Tags);
        Assert.Single(registry.Requests);
        // newer tags can be missing
        Assert.True(result.Truncated);
    }

    [Fact]
    public async Task Endless_tag_list_is_cut()
    {
        registry.Answer = _ => Tags("/v2/team/app/tags/list?last=1.1", "1.0", "1.1");

        TagListResult result = await Tags(3);

        Assert.True(result.Truncated);
        Assert.Equal((4, 2), (result.Tags.Count, result.Pages));
    }

    [Fact]
    public async Task Platforms_of_an_index_are_read_without_the_attestations()
    {
        registry.Answer = _ => Json(
            "application/vnd.oci.image.index.v1+json",
            """
            { "manifests": [
              { "digest": "sha256:amd", "platform": { "os": "linux", "architecture": "amd64" } },
              { "digest": "sha256:arm", "platform": { "os": "linux", "architecture": "arm64" } },
              { "digest": "sha256:att", "platform": { "os": "unknown", "architecture": "unknown" } },
              { "digest": "sha256:sig", "annotations": { "vnd.docker.reference.type": "attestation-manifest" } }
            ] }
            """
        );

        IndexChildrenResult result = await Children();

        Assert.Equal(["sha256:amd", "sha256:arm",], result.Children.Select(x => x.Value).Order());
    }

    [Fact]
    public async Task Image_for_one_platform_has_no_children()
    {
        registry.Answer = _ => Json("application/vnd.oci.image.manifest.v1+json", """{ "layers": [] }""");

        IndexChildrenResult result = await Children();

        Assert.Equal(RegistryResultStatus.Ok, result.Status);
        Assert.Empty(result.Children);
    }

    private void Use(RegistryCredential? credential) =>
        credentials.Find("registry.example.com", "team/app").Returns(credential);

    private Task<ManifestHeadResult> Head() =>
        client.HeadManifest(Endpoint, new ImageTag("1.0"), TestContext.Current.CancellationToken);

    private Task<TagListResult> Tags(int maxTags = 100) =>
        client.GetTags(Endpoint, maxTags, TestContext.Current.CancellationToken);

    private Task<IndexChildrenResult> Children() =>
        client.GetIndexChildren(Endpoint, new Digest("sha256:index"), TestContext.Current.CancellationToken);

    // the registry accepts only the valid token, which the token service gives
    private Func<HttpRequestMessage, HttpResponseMessage> RequireToken(string realm = Realm) => request =>
    {
        if (request.RequestUri!.Host != "registry.example.com")
        {
            return Json("application/json", $$"""{ "token": "{{registry.ValidToken}}", "expires_in": 300 }""");
        }

        return request.Headers.Authorization?.Parameter == registry.ValidToken ? WithDigest("sha256:abc")
            : Challenge("Bearer", $"realm=\"{realm}\",service=\"registry\",scope=\"repository:team/app:pull\"");
    };

    private static HttpResponseMessage Challenge(string scheme, string parameter)
    {
        HttpResponseMessage response = new(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Add(new AuthenticationHeaderValue(scheme, parameter));

        return response;
    }

    private static HttpResponseMessage WithDigest(string digest)
    {
        HttpResponseMessage response = new();
        response.Headers.Add("Docker-Content-Digest", digest);

        return response;
    }

    private static HttpResponseMessage Tags(string? next, params string[] tags)
    {
        HttpResponseMessage response = Json(
            "application/json",
            $$"""{ "tags": [ {{string.Join(", ", tags.Select(x => $"\"{x}\""))}} ] }"""
        );

        if (next is not null)
        {
            response.Headers.TryAddWithoutValidation("Link", $"<{next}>; rel=\"next\"");
        }

        return response;
    }

    private static HttpResponseMessage Json(string mediaType, string json) => new()
    {
        Content = new StringContent(json, Encoding.UTF8, mediaType),
    };

    private sealed class FakeRegistry : HttpMessageHandler
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Answer { get; set; } = _ => new HttpResponseMessage();
        public List<string> Requests { get; } = [];
        public string TokenForm { get; private set; } = string.Empty;
        public string ValidToken { get; set; } = "token1";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            cancellationToken.ThrowIfCancellationRequested();

            string authorization = request.Headers.Authorization is { } header ? $" [{header}]" : string.Empty;
            Requests.Add($"{request.Method} {request.RequestUri!.AbsoluteUri}{authorization}");

            if (request.Content is not null)
            {
                TokenForm = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return Answer(request);
        }
    }
}