using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Options;
using TrivyOperator.Dashboard.Domain.AdvisoryDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.Osv.Services;
using TrivyOperator.Dashboard.Infrastructure.Tests.Http;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Osv.Services;

public sealed class OsvClientTests
{
    private readonly OsvClient client;
    private readonly FakeWebServer web = new();

    public OsvClientTests()
    {
        IOptionsMonitor<OsvOptions> options = Substitute.For<IOptionsMonitor<OsvOptions>>();
        options.CurrentValue.Returns(new OsvOptions { BaseUrl = "https://osv.example.com/vulns/", });
        client = new OsvClient(web, options, NullLogger<OsvClient>.Instance);
    }

    // OSV.dev tells upper and lower case apart
    [Theory]
    [InlineData("GHSA-abcd-efgh-ijkl", "GHSA-abcd-efgh-ijkl")]
    [InlineData("cga-abcd-efgh-ijkl", "CGA-abcd-efgh-ijkl")]
    [InlineData("go-2026-0001", "GO-2026-0001")]
    public async Task Advisory_is_asked_by_the_id_as_the_site_writes_it(string id, string asked)
    {
        web.Answer = _ => FakeWebServer.Json($$"""{ "id": "{{asked}}" }""");

        VulnerabilitySourceResult<AdvisoryDetailsInfo> result = await Get(id);

        Assert.Equal(VulnerabilitySourceStatuses.Ok, result.Status);
        Assert.Equal([$"https://osv.example.com/vulns/{asked}",], web.Requests);
    }

    [Fact]
    public async Task Unknown_advisory_is_not_listed()
    {
        web.Answer = _ => FakeWebServer.Status(HttpStatusCode.NotFound);

        Assert.Equal(VulnerabilitySourceStatuses.NotListed, (await Get("GO-2026-0001")).Status);
    }

    [Fact]
    public async Task Another_record_is_an_error()
    {
        web.Answer = _ => FakeWebServer.Json("""{ "id": "GO-2026-0002" }""");

        Assert.Equal(
            "OSV.dev returned another record (GO-2026-0002) for GO-2026-0001",
            (await Get("GO-2026-0001")).ErrorMessage
        );
    }

    [Fact]
    public async Task Refused_request_tells_when_to_come_back()
    {
        web.Answer = _ => FakeWebServer.Status(HttpStatusCode.ServiceUnavailable, 30);

        Assert.EndsWith("rate limited or busy - retry in 30s", (await Get("GO-2026-0001")).ErrorMessage);
    }

    private Task<VulnerabilitySourceResult<AdvisoryDetailsInfo>> Get(string id) =>
        client.GetAdvisory(new VulnerabilityId(id), TestContext.Current.CancellationToken);
}