using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.CveEnrichment.Models;
using TrivyOperator.Dashboard.Application.CveEnrichment.Options;
using TrivyOperator.Dashboard.Domain.CveEnrichment.Entities;
using TrivyOperator.Dashboard.Infrastructure.CveEnrichment.Services;
using TrivyOperator.Dashboard.Infrastructure.Tests.Http;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.CveEnrichment.Services;

public sealed class KevClientTests
{
    private const string Url = "https://kev.example.com/kev.json";
    private const string Validator = "Thu, 15 Jan 2026 12:00:00 GMT";
    private readonly KevClient client;
    private readonly FakeWebServer web = new() { ShownHeader = "If-Modified-Since", };

    public KevClientTests()
    {
        IOptionsMonitor<CveEnrichmentOptions> options = Substitute.For<IOptionsMonitor<CveEnrichmentOptions>>();
        options.CurrentValue.Returns(new CveEnrichmentOptions());
        client = new KevClient(web.CreateClient(string.Empty), options, NullLogger<KevClient>.Instance);
    }

    [Fact]
    public async Task Catalog_comes_with_its_moment()
    {
        web.Answer = _ =>
        {
            HttpResponseMessage response = FakeWebServer.Json(
                """
                { "vulnerabilities": [ { "cveID": "CVE-2026-0001", "dateAdded": "2026-01-01", "dueDate": "2026-02-01",
                  "requiredAction": "made-up" } ] }
                """
            );
            response.Content.Headers.LastModified = new DateTimeOffset(TestReports.Moment.Value);

            return response;
        };

        CveProviderResult<KevEntry> result = await Get(null);

        Assert.Equal((CveProviderStatuses.Ok, Validator), (result.Status, result.Validator));
        Assert.Equal(["CVE-2026-0001",], result.Items!.Select(x => x.Id.Value));
        Assert.Equal([Url,], web.Requests);
    }

    [Fact]
    public async Task Unchanged_catalog_is_not_downloaded()
    {
        web.Answer = _ => FakeWebServer.Status(HttpStatusCode.NotModified);

        Assert.Equal(CveProviderStatuses.NotModified, (await Get(Validator)).Status);
        Assert.Equal([$"{Url} [{Validator}]",], web.Requests);
    }

    // it would mark every CVE as not exploited
    [Theory]
    [InlineData("""{ "vulnerabilities": [] }""")]
    [InlineData("{}")]
    [InlineData("<html>")]
    public async Task Answer_without_a_catalog_is_an_error(string content)
    {
        web.Answer = _ => FakeWebServer.Json(content);

        Assert.Equal(CveProviderStatuses.Error, (await Get(null)).Status);
    }

    [Fact]
    public async Task Limit_of_the_site_tells_when_to_come_back()
    {
        web.Answer = _ => FakeWebServer.Status(HttpStatusCode.TooManyRequests, 60);

        CveProviderResult<KevEntry> result = await Get(null);

        Assert.Equal((CveProviderStatuses.Error, TimeSpan.FromMinutes(1)), (result.Status, result.RetryAfter));
    }

    private Task<CveProviderResult<KevEntry>> Get(string? validator) =>
        client.GetCatalog(Url, validator, TestContext.Current.CancellationToken);
}