using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using TrivyOperator.Dashboard.Application.EndOfLife.Models;
using TrivyOperator.Dashboard.Application.EndOfLife.Options;
using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.EndOfLife.Services;
using TrivyOperator.Dashboard.Infrastructure.Tests.Http;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.EndOfLife.Services;

public sealed class EndOfLifeClientTests
{
    private const string Url = "https://eol.example.com/v1/products/tux-linux";
    private readonly EndOfLifeClient client;
    private readonly FakeWebServer web = new() { ShownHeader = "If-None-Match", };

    public EndOfLifeClientTests()
    {
        IOptionsMonitor<EndOfLifeOptions> options = Substitute.For<IOptionsMonitor<EndOfLifeOptions>>();
        options.CurrentValue.Returns(new EndOfLifeOptions());
        client = new EndOfLifeClient(web.CreateClient(string.Empty), options, NullLogger<EndOfLifeClient>.Instance);
    }

    [Fact]
    public async Task Product_comes_with_its_tag()
    {
        web.Answer = _ =>
        {
            HttpResponseMessage response = FakeWebServer.Json(
                """{ "result": { "name": "tux-linux", "label": "Tux", "releases": [ { "name": "3.18" } ] } }"""
            );
            response.Headers.ETag = new EntityTagHeaderValue("\"e1\"");

            return response;
        };

        EolProviderResult result = await Get(null);

        Assert.Equal(
            (EolProviderStatus.Ok, "Tux", "\"e1\""),
            (result.Status, result.Product?.Label, result.ETag)
        );
        Assert.Equal([Url,], web.Requests);
    }

    [Fact]
    public async Task Tag_of_the_last_answer_is_sent()
    {
        web.Answer = _ => FakeWebServer.Status(HttpStatusCode.NotModified);

        Assert.Equal(EolProviderStatus.NotModified, (await Get("\"e1\"")).Status);
        Assert.Equal([$"{Url} [\"e1\"]",], web.Requests);
    }

    [Fact]
    public async Task Failures_are_told_apart()
    {
        web.Answer = _ => FakeWebServer.Status(HttpStatusCode.NotFound);
        Assert.Equal(EolProviderStatus.NotFound, (await Get(null)).Status);

        web.Answer = _ => FakeWebServer.Status(HttpStatusCode.TooManyRequests, 60);
        EolProviderResult limited = await Get(null);
        Assert.Equal((EolProviderStatus.Error, TimeSpan.FromMinutes(1)), (limited.Status, limited.RetryAfter));

        web.Answer = _ => FakeWebServer.Json("{}");
        Assert.Equal(EolProviderStatus.Error, (await Get(null)).Status);
    }

    private Task<EolProviderResult> Get(string? eTag) => client.GetProduct(
        "https://eol.example.com/v1/",
        new ProductId("tux-linux"),
        eTag,
        TestContext.Current.CancellationToken
    );
}