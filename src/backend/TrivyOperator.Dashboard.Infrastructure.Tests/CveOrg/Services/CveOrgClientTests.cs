using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.CveDetails.Options;
using TrivyOperator.Dashboard.Domain.CveDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.CveOrg.Services;
using TrivyOperator.Dashboard.Infrastructure.Tests.Http;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.CveOrg.Services;

public sealed class CveOrgClientTests
{
    private static readonly CveId Id = new("CVE-2026-0001");
    private readonly CveOrgClient client;
    private readonly FakeWebServer web = new();

    public CveOrgClientTests()
    {
        IOptionsMonitor<CveOrgOptions> options = Substitute.For<IOptionsMonitor<CveOrgOptions>>();
        options.CurrentValue.Returns(new CveOrgOptions { BaseUrl = "https://cve.example.com/api/cve/", });
        client = new CveOrgClient(web, options, NullLogger<CveOrgClient>.Instance);
    }

    [Fact]
    public async Task Record_is_asked_by_its_id()
    {
        web.Answer = _ => FakeWebServer.Json(
            """{ "cveMetadata": { "cveId": "CVE-2026-0001", "state": "PUBLISHED" }, "containers": { "cna": {} } }"""
        );

        VulnerabilitySourceResult<CveDetailsInfo> result = await Get();

        Assert.Equal((VulnerabilitySourceStatuses.Ok, Id), (result.Status, result.Data!.Id));
        Assert.Equal(["https://cve.example.com/api/cve/CVE-2026-0001",], web.Requests);
    }

    [Fact]
    public async Task Unknown_cve_is_not_listed()
    {
        web.Answer = _ => FakeWebServer.Status(HttpStatusCode.NotFound);

        Assert.Equal(VulnerabilitySourceStatuses.NotListed, (await Get()).Status);
    }

    // the service has a header of its own for it
    [Fact]
    public async Task Refused_request_tells_when_to_come_back()
    {
        web.Answer = _ =>
        {
            HttpResponseMessage response = FakeWebServer.Status(HttpStatusCode.TooManyRequests);
            response.Headers.Add("RateLimit-Reset", "12");

            return response;
        };

        Assert.EndsWith("rate limited or busy - retry in 12s", (await Get()).ErrorMessage);
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("null")]
    public async Task Answer_that_is_no_record_is_an_error(string content)
    {
        web.Answer = _ => FakeWebServer.Json(content);

        Assert.Equal(VulnerabilitySourceStatuses.Error, (await Get()).Status);
    }

    [Fact]
    public async Task Site_that_cannot_be_reached_is_an_error()
    {
        web.Answer = _ => throw new HttpRequestException("made-up failure");
        Assert.EndsWith("made-up failure", (await Get()).ErrorMessage);

        // the timeout of the request
        web.Answer = _ => throw new TaskCanceledException();
        Assert.Equal("Timeout while calling CVE.org for CVE-2026-0001", (await Get()).ErrorMessage);
    }

    // the user closed the page: it is no failure of the source
    [Fact]
    public async Task Cancelled_request_is_no_error()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetCve(Id, new CancellationToken(true)));
    }

    private Task<VulnerabilitySourceResult<CveDetailsInfo>> Get() =>
        client.GetCve(Id, TestContext.Current.CancellationToken);
}