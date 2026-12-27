using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.CveEnrichment.Models;
using TrivyOperator.Dashboard.Application.CveEnrichment.Options;
using TrivyOperator.Dashboard.Domain.CveEnrichment.Entities;
using TrivyOperator.Dashboard.Infrastructure.CveEnrichment.Services;
using TrivyOperator.Dashboard.Infrastructure.Tests.Http;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.CveEnrichment.Services;

public sealed class EuvdClientTests
{
    private const string Search = "https://euvd.example.com/api/search?exploited=true";
    private readonly EuvdClient client;

    // the pages, by their number
    private readonly List<string> pages = [];
    private readonly FakeWebServer web;

    public EuvdClientTests()
    {
        web = new FakeWebServer { Answer = _ => FakeWebServer.Json(pages[web!.Requests.Count - 1]), };
        IOptionsMonitor<CveEnrichmentOptions> options = Substitute.For<IOptionsMonitor<CveEnrichmentOptions>>();
        options.CurrentValue.Returns(new CveEnrichmentOptions());
        client = new EuvdClient(web.CreateClient(string.Empty), options, NullLogger<EuvdClient>.Instance);
    }

    [Fact]
    public async Task Pages_are_read_to_the_end()
    {
        Page(3, Item(1), Item(2));
        Page(3, Item(3));

        CveProviderResult<EuvdEntry> result = await Get(2);

        Assert.Equal([$"{Search}&page=0&size=2", $"{Search}&page=1&size=2",], web.Requests);
        Assert.Equal(["CVE-2026-0001", "CVE-2026-0002", "CVE-2026-0003",], result.Items!.Select(x => x.Id.Value));
    }

    // two entries of the database are about one CVE
    [Fact]
    public async Task Earliest_exploitation_wins()
    {
        Page(3, Item(1, "Jan 3, 2026, 12:00:00 AM"), Item(1, "Jan 2, 2026, 12:00:00 AM"), Item(1));

        EuvdEntry entry = Assert.Single((await Get()).Items!);

        Assert.Equal(2, entry.ExploitedSince!.Value.Value.Day);
    }

    // it would mark every CVE as not exploited
    [Fact]
    public async Task Empty_list_is_an_error()
    {
        Page(0);

        Assert.Equal(CveProviderStatuses.Error, (await Get()).Status);
    }

    [Fact]
    public async Task Failed_page_fails_the_whole_list()
    {
        web.Answer = _ => web.Requests.Count == 1 ? FakeWebServer.Json($$"""{ "total": 2, "items": [ {{Item(1)}} ] }""")
            : FakeWebServer.Status(HttpStatusCode.TooManyRequests, 60);

        CveProviderResult<EuvdEntry> result = await Get(1);

        Assert.Equal((CveProviderStatuses.Error, TimeSpan.FromMinutes(1)), (result.Status, result.RetryAfter));
    }

    private static string Item(int number, string? exploitedSince = null) =>
        $$"""
        { "id": "EUVD-2026-{{number}}", "aliases": "CVE-2026-000{{number}}\n",
          "exploitedSince": {{(exploitedSince is null ? "null" : $"\"{exploitedSince}\"")}} }
        """;

    private void Page(int total, params string[] items) =>
        pages.Add($$"""{ "total": {{total}}, "items": [ {{string.Join(',', items)}} ] }""");

    private Task<CveProviderResult<EuvdEntry>> Get(int pageSize = 100) =>
        client.GetExploited("https://euvd.example.com/api/", pageSize, TestContext.Current.CancellationToken);
}