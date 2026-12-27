using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.CveDetails.Options;
using TrivyOperator.Dashboard.Domain.CveDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.Nvd.Services;
using TrivyOperator.Dashboard.Infrastructure.Tests.Http;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Nvd.Services;

public sealed class NvdClientTests
{
    private static readonly CveId Id = new("CVE-2026-0001");
    private readonly FakeWebServer web = new() { ShownHeader = "apiKey", };

    private static CancellationToken Ctx => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Record_is_asked_by_its_id()
    {
        web.Answer = _ => FakeWebServer.Json(
            """{ "totalResults": 1, "vulnerabilities": [ { "cve": { "id": "CVE-2026-0001" } } ] }"""
        );

        VulnerabilitySourceResult<CveDetailsInfo> result = await Client().GetCve(Id, Ctx);

        Assert.Equal((VulnerabilitySourceStatuses.Ok, Id), (result.Status, result.Data!.Id));
        Assert.Equal(["https://nvd.example.com/cves?cveId=CVE-2026-0001",], web.Requests);
    }

    [Fact]
    public async Task Api_key_is_sent_as_a_header()
    {
        await Client(" made-up-key ").GetCve(Id, Ctx);

        Assert.Equal(["https://nvd.example.com/cves?cveId=CVE-2026-0001 [made-up-key]",], web.Requests);
    }

    [Fact]
    public async Task Unknown_cve_is_not_listed()
    {
        web.Answer = _ => FakeWebServer.Json("""{ "totalResults": 0, "vulnerabilities": [] }""");

        Assert.Equal(VulnerabilitySourceStatuses.NotListed, (await Client().GetCve(Id, Ctx)).Status);
    }

    // with a key NVD allows more
    [Theory]
    [InlineData(null, 5)]
    [InlineData("made-up-key", 50)]
    public async Task Own_limit_stops_the_request_before_it_is_sent(string? apiKey, int limit)
    {
        NvdClient client = Client(apiKey);
        for (int i = 0; i < limit; i++)
        {
            await client.GetCve(Id, Ctx);
        }

        VulnerabilitySourceResult<CveDetailsInfo> refused = await client.GetCve(Id, Ctx);

        Assert.Equal(limit, web.Requests.Count);
        Assert.StartsWith($"NVD rate limit reached ({limit} requests per 30s", refused.ErrorMessage);
    }

    [Fact]
    public async Task Refused_request_tells_when_to_come_back()
    {
        web.Answer = _ => FakeWebServer.Status(HttpStatusCode.Forbidden, 7);

        VulnerabilitySourceResult<CveDetailsInfo> result = await Client("made-up-key").GetCve(Id, Ctx);

        Assert.Equal(VulnerabilitySourceStatuses.Error, result.Status);
        Assert.EndsWith("rate limited, busy or invalid api key - retry in 7s", result.ErrorMessage);
        Assert.DoesNotContain("made-up-key", result.ErrorMessage);
    }

    [Fact]
    public async Task Text_that_is_no_cve_id_is_not_asked()
    {
        Assert.Equal("Not a CVE id", (await Client().GetCve(new CveId("made-up"), Ctx)).ErrorMessage);

        Assert.Empty(web.Requests);
    }

    private NvdClient Client(string? apiKey = null)
    {
        IOptionsMonitor<NvdOptions> options = Substitute.For<IOptionsMonitor<NvdOptions>>();
        options.CurrentValue.Returns(new NvdOptions { BaseUrl = "https://nvd.example.com/cves/", ApiKey = apiKey, });

        return new NvdClient(web, new NvdRateLimiter(), options, NullLogger<NvdClient>.Instance);
    }
}