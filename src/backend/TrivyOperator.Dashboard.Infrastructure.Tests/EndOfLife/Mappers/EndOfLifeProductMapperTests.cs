using System.Text.Json;
using TrivyOperator.Dashboard.Domain.EndOfLife.Entities;
using TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.EndOfLife.Mappers;
using TrivyOperator.Dashboard.Infrastructure.EndOfLife.Models;
using TrivyOperator.Dashboard.Infrastructure.EndOfLife.Serializations;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.EndOfLife.Mappers;

// a shortened answer of the endoflife.date API
public sealed class EndOfLifeProductMapperTests
{
    private static readonly ProductId Id = new("debian");

    [Fact]
    public void Product_is_mapped()
    {
        EolProduct product = Read(
                """
                { "schema_version": "1.2.0", "last_modified": "2026-01-15T14:00:00+02:00", "result": {
                  "name": "debian", "label": "Debian",
                  "labels": { "eoas": "Full support", "eol": "Security support", "eoes": null },
                  "links": { "html": "https://example.com/debian", "releasePolicy": "https://example.com/policy" },
                  "releases": [ {
                    "name": "12", "codename": "Bookworm", "label": "12 (Bookworm)", "releaseDate": "2023-06-10",
                    "isLts": true, "ltsFrom": "2026-06-10", "isEoas": false, "eoasFrom": "2026-06-11", "isEol": false,
                    "eolFrom": "2028-06-30", "isEoes": true, "eoesFrom": "2033-06-30", "isMaintained": true,
                    "latest": { "name": "12.9", "date": "2025-01-11", "link": "https://example.com/12.9" }
                  } ]
                } }
                """
            )
            .ToDomain(Id)!;

        Assert.Equal((Id, "Debian"), (product.Id, product.Label));
        Assert.Equal("https://example.com/debian", product.Link.InitialValue);
        Assert.Equal("https://example.com/policy", product.ReleasePolicyLink.InitialValue);
        Assert.Equal(new EolPhaseLabels("Security support", "Full support", null), product.Labels);
        Assert.Equal(new Timestamp(new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc)), product.LastModified);
        Assert.Equal(
            new EolRelease(
                new EolCycle("12"),
                "Bookworm",
                "12 (Bookworm)",
                new DateOnly(2023, 6, 10),
                true,
                new DateOnly(2026, 6, 10),
                false,
                new DateOnly(2028, 6, 30),
                true,
                false,
                new DateOnly(2026, 6, 11),
                true,
                new DateOnly(2033, 6, 30),
                new EolLatestVersion("12.9", new DateOnly(2025, 1, 11), new ResourceUrl("https://example.com/12.9"))
            ),
            Assert.Single(product.Releases)
        );
    }

    [Fact]
    public void Missing_values_get_defaults()
    {
        EolProduct product =
            Read("""{ "result": { "releases": [ { "name": "12", "latest": { "date": "2025-01-11" } } ] } }""")
                .ToDomain(Id)!;

        Assert.Equal((Id, "debian"), (product.Id, product.Label));
        Assert.Equal(new EolPhaseLabels("End of Life", null, null), product.Labels);
        Assert.False(product.Link.IsValid);
        Assert.Null(product.LastModified);
        EolRelease release = Assert.Single(product.Releases);
        Assert.Equal("12", release.Label);
        Assert.Null(release.Latest);
        // not "no": the product may not have this phase
        Assert.Null(release.IsEoas);
        Assert.Empty(Read("""{ "result": { } }""").ToDomain(Id)!.Releases);
        Assert.Null(Read("{}").ToDomain(Id));
    }

    private static EndOfLifeProductResponse Read(string json) =>
        JsonSerializer.Deserialize(json, EndOfLifeJsonContext.Default.EndOfLifeProductResponse)!;
}