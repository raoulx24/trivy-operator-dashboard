using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.CveEnrichment.Models;
using TrivyOperator.Dashboard.Application.CveEnrichment.Options;
using TrivyOperator.Dashboard.Domain.CveEnrichment.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.CveEnrichment.Services;
using TrivyOperator.Dashboard.Infrastructure.Tests.Http;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.CveEnrichment.Services;

public sealed class EpssClientTests
{
    private readonly EpssClient client;
    private readonly FakeWebServer web = new();

    public EpssClientTests()
    {
        IOptionsMonitor<CveEnrichmentOptions> options = Substitute.For<IOptionsMonitor<CveEnrichmentOptions>>();
        options.CurrentValue.Returns(new CveEnrichmentOptions());
        client = new EpssClient(web.CreateClient(string.Empty), options, NullLogger<EpssClient>.Instance);
        web.Answer = _ => FakeWebServer.Json("""{ "data": [] }""");
    }

    [Fact]
    public async Task Scores_are_asked_together()
    {
        web.Answer = _ => FakeWebServer.Json(
            """
            { "data": [ { "cve": "CVE-2026-0001", "epss": "0.5", "percentile": "0.9", "date": "2026-01-15" } ] }
            """
        );

        CveProviderResult<EpssScore> result = await Get("CVE-2026-0001", "CVE-2026-0002", "CVE-2026-0001", "made-up");

        Assert.Equal(["CVE-2026-0001",], result.Items!.Select(x => x.Id.Value));
        Assert.Equal(
            ["https://epss.example.com/v1/epss?cve=CVE-2026-0001,CVE-2026-0002&limit=2",],
            web.Requests
        );
    }

    // an empty question returns the whole database
    [Fact]
    public async Task Nothing_to_ask_sends_no_request()
    {
        CveProviderResult<EpssScore> result = await Get("made-up");

        Assert.Empty(result.Items!);
        Assert.Empty(web.Requests);
    }

    // a longer question silently returns nothing
    [Fact]
    public async Task Long_question_is_split()
    {
        string[] ids = [.. Enumerable.Range(1000, 300).Select(x => $"CVE-2026-{x}"),];

        await Get(ids);

        string[][] asked =
            [.. web.Requests.Select(x => new Uri(x).Query.Split('&')[0]["?cve=".Length..].Split(',')),];
        Assert.Equal(3, asked.Length);
        Assert.Equal(ids, asked.SelectMany(x => x));
        Assert.All(asked, x => Assert.InRange(string.Join(',', x).Length, 1, 1900));
    }

    // some scores of a failed question would look like "the others have none"
    [Fact]
    public async Task Failed_part_fails_the_whole_question()
    {
        web.Answer = _ => web.Requests.Count == 1 ? FakeWebServer.Json("""{ "data": [] }""")
            : FakeWebServer.Status(HttpStatusCode.TooManyRequests, 60);

        CveProviderResult<EpssScore> result =
            await Get([.. Enumerable.Range(1000, 300).Select(x => $"CVE-2026-{x}"),]);

        Assert.Equal(
            (CveProviderStatuses.Error, TimeSpan.FromMinutes(1), 2),
            (result.Status, result.RetryAfter, web.Requests.Count)
        );
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("{}")]
    public async Task Answer_without_data_is_an_error(string content)
    {
        web.Answer = _ => FakeWebServer.Json(content);

        Assert.Equal(CveProviderStatuses.Error, (await Get("CVE-2026-0001")).Status);
    }

    private Task<CveProviderResult<EpssScore>> Get(params string[] ids) => client.GetScores(
        "https://epss.example.com/v1/",
        [.. ids.Select(x => new CveId(x)),],
        TestContext.Current.CancellationToken
    );
}