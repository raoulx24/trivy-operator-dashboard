using System.Text.Json;
using TrivyOperator.Dashboard.Domain.CveEnrichment.Entities;
using TrivyOperator.Dashboard.Domain.CveEnrichment.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Infrastructure.CveEnrichment.Mappers;
using TrivyOperator.Dashboard.Infrastructure.CveEnrichment.Models;
using TrivyOperator.Dashboard.Infrastructure.CveEnrichment.Serializations;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.CveEnrichment.Mappers;

// shortened answers of the EPSS, EUVD and KEV sources; an entry that cannot be used must not lose the others
public sealed class CveEnrichmentMapperTests
{
    private static readonly CveId Id = new("CVE-2026-0001");

    [Fact]
    public void Epss_scores_are_read_and_the_bad_ones_skipped()
    {
        EpssResponse response = JsonSerializer.Deserialize(
            """
            { "status": "OK", "total": 7, "data": [
              { "cve": "CVE-2026-0001", "epss": "0.123450000", "percentile": "0.950000000", "date": "2026-01-15" },
              { "cve": "made-up", "epss": "0.1", "percentile": "0.1", "date": "2026-01-15" },
              { "cve": "CVE-2026-0002", "epss": "1.1", "percentile": "0.1", "date": "2026-01-15" },
              { "cve": "CVE-2026-0003", "epss": "NaN", "percentile": "0.1", "date": "2026-01-15" },
              { "cve": "CVE-2026-0004", "epss": "0,1", "percentile": "0.1", "date": "2026-01-15" },
              { "cve": "CVE-2026-0005", "epss": "0.1", "date": "2026-01-15" },
              { "cve": "CVE-2026-0006", "epss": "0.1", "percentile": "0.1" },
              { "cve": "CVE-2026-0007", "epss": "0", "percentile": "1", "date": "2026-01-15" }
            ] }
            """,
            CveEnrichmentJsonContext.Default.EpssResponse
        )!;

        Assert.Equal(
            [
                new EpssScore(Id, 0.12345, 0.95, new DateOnly(2026, 1, 15)),
                new EpssScore(new CveId("CVE-2026-0007"), 0, 1, new DateOnly(2026, 1, 15)),
            ],
            response.ToDomain()
        );
        Assert.Empty(new EpssResponse().ToDomain());
    }

    // one entry of EUVD can be for several CVEs; its other names are left out
    [Fact]
    public void Euvd_entry_is_for_each_of_its_CVEs()
    {
        EuvdItem item = Euvd(
            """
            { "id": "EUVD-2026-1", "aliases": "CVE-2026-0001\nGHSA-aaaa-bbbb-cccc\nCVE-2026-0002\n",
              "exploitedSince": "Jan 5, 2026, 1:02:03 PM", "epss": 12.5 }
            """
        );
        Timestamp since = new(new DateTime(2026, 1, 5, 13, 2, 3, DateTimeKind.Utc));

        Assert.Equal(
            [
                new EuvdEntry(Id, new EuvdId("EUVD-2026-1"), since, 0.125),
                new EuvdEntry(new CveId("CVE-2026-0002"), new EuvdId("EUVD-2026-1"), since, 0.125),
            ],
            item.ToDomain()
        );
    }

    [Theory]
    [InlineData("""{ "id": "EUVD-2026-1", "aliases": "CVE-2026-0001" }""")]
    [InlineData(
        """{ "id": "EUVD-2026-1", "aliases": "CVE-2026-0001", "exploitedSince": "yesterday", "epss": 101 }"""
    )]
    [InlineData("""{ "id": "EUVD-2026-1", "aliases": "CVE-2026-0001", "epss": -1 }""")]
    public void Euvd_values_that_make_no_sense_are_missing(string json) =>
        Assert.Equal([new EuvdEntry(Id, new EuvdId("EUVD-2026-1"), null, null),], Euvd(json).ToDomain());

    [Fact]
    public void Euvd_entry_without_a_CVE_gives_nothing() =>
        Assert.Empty(Euvd("""{ "id": "EUVD-2026-1" }""").ToDomain());

    // "Unknown" in the catalog does not mean "no", so nothing is said
    [Fact]
    public void Kev_entries_are_read_and_the_bad_ones_skipped()
    {
        KevCatalogResponse response = JsonSerializer.Deserialize(
            """
            { "catalogVersion": "2026.01.15", "count": 4, "vulnerabilities": [
              { "cveID": "CVE-2026-0001", "dateAdded": "2026-01-02", "dueDate": "2026-01-23",
                "knownRansomwareCampaignUse": "Known", "requiredAction": " Update. " },
              { "cveID": "CVE-2026-0002", "dateAdded": "2026-01-02", "dueDate": "2026-01-23",
                "knownRansomwareCampaignUse": "Unknown" },
              { "cveID": "made-up", "dateAdded": "2026-01-02", "dueDate": "2026-01-23" },
              { "cveID": "CVE-2026-0003", "dateAdded": "2026-01-02" },
              { "cveID": "CVE-2026-0004", "dueDate": "2026-01-23" }
            ] }
            """,
            CveEnrichmentJsonContext.Default.KevCatalogResponse
        )!;
        DateOnly added = new(2026, 1, 2);
        DateOnly due = new(2026, 1, 23);

        Assert.Equal(
            [
                new KevEntry(Id, added, due, true, "Update."),
                new KevEntry(new CveId("CVE-2026-0002"), added, due, null, string.Empty),
            ],
            response.ToDomain()
        );
        Assert.Empty(new KevCatalogResponse().ToDomain());
    }

    private static EuvdItem Euvd(string json) => JsonSerializer.Deserialize(
        $$"""{ "items": [ {{json}} ] }""",
        CveEnrichmentJsonContext.Default.EuvdSearchResponse
    )!.Items![0];
}