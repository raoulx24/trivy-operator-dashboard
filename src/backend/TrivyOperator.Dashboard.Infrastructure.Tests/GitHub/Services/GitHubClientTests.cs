using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using TrivyOperator.Dashboard.Domain.Releases.Entities;
using TrivyOperator.Dashboard.Infrastructure.GitHub.Services;
using TrivyOperator.Dashboard.Infrastructure.Tests.Http;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.GitHub.Services;

public sealed class GitHubClientTests
{
    private const string Repository = "https://api.example.com/repos/team/app/";
    private readonly GitHubClient client;
    private readonly FakeWebServer web = new();

    public GitHubClientTests()
    {
        client = new GitHubClient(web.CreateClient(string.Empty), NullLogger<GitHubClient>.Instance);
    }

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Releases_are_read()
    {
        web.Answer = _ => FakeWebServer.Json("""[ { "id": 2, "tag_name": "2.0.0", "name": "Two" }, { "id": 1 } ]""");
        Release[]? releases = await client.GitHubReleases(Repository, Ctx);
        web.Answer = _ => FakeWebServer.Json("""{ "id": 2 }""");
        Release? latest = await client.GetLatestRelease(Repository, Ctx);

        Assert.Equal(["2", "1",], releases!.Select(x => x.Id.Value));
        Assert.Equal(("2.0.0", "Two"), (releases![0].Version.Value, releases[0].Name.Value));
        Assert.Equal("2", latest!.Id.Value);
        Assert.Equal(
            [
                "https://api.example.com/repos/team/app/releases",
                "https://api.example.com/repos/team/app/releases/latest",
            ],
            web.Requests
        );
    }

    // GitHub has a limit for requests without a key
    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "{}")]
    [InlineData(HttpStatusCode.OK, "<html>")]
    public async Task Failure_gives_nothing(HttpStatusCode status, string content)
    {
        web.Answer = _ => new HttpResponseMessage(status) { Content = new StringContent(content), };

        Assert.Null(await client.GitHubReleases(Repository, Ctx));
        Assert.Null(await client.GetLatestRelease(Repository, Ctx));
    }
}