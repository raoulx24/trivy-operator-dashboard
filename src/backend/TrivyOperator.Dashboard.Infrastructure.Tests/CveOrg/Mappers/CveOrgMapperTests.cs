using System.Text.Json;
using TrivyOperator.Dashboard.Domain.CveDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.CveOrg.Mappers;
using TrivyOperator.Dashboard.Infrastructure.CveOrg.Models;
using TrivyOperator.Dashboard.Infrastructure.CveOrg.Serializations;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.CveOrg.Mappers;

// a shortened record of CVE.org: the author (CNA) and one that added to it (ADP)
public sealed class CveOrgMapperTests
{
    private const string Json = """
        { "cveMetadata": { "cveId": "CVE-2026-0001", "state": "PUBLISHED",
            "datePublished": "2026-01-02T10:15:09.143Z", "dateUpdated": "2026-01-03T10:15:09.143Z" },
          "containers": {
            "cna": { "providerMetadata": { "shortName": "author" },
              "descriptions": [ { "lang": "fr", "value": "autre" }, { "lang": "en-US", "value": " made-up " } ],
              "metrics": [ { "format": "CVSS", "cvssV3_1": { "version": "3.1", "baseScore": 5.0,
                "baseSeverity": "MEDIUM", "vectorString": "CVSS:3.1/A" } },
                { "cvssV2_0": { "version": "2.0", "baseScore": 9.3, "vectorString": "AV:N" } } ],
              "problemTypes": [ { "descriptions": [
                { "lang": "en", "description": "CWE-79 Cross-site Scripting" },
                { "lang": "en", "description": "something else" } ] } ],
              "references": [ { "url": "https://example.com/1", "tags": ["patch"] } ] },
            "adp": [ { "providerMetadata": { "shortName": "other" },
              "metrics": [ { "other": { "type": "ssvc" } },
                { "cvssV4_0": { "version": "4.0", "baseScore": 9.1, "vectorString": "CVSS:4.0/B" } },
                { "cvssV3_1": { "version": "3.1", "baseScore": 7.5, "baseSeverity": "HIGH",
                  "vectorString": "CVSS:3.1/C" } } ],
              "problemTypes": [ { "descriptions": [ { "cweId": "CWE-79" }, { "cweId": "CWE-20" } ] } ],
              "references": [ { "url": "https://example.com/1", "tags": ["PATCH", "advisory"] },
                { "url": "https://example.com/2" } ] } ]
          } }
        """;

    private static readonly CveId Id = new("CVE-2026-0001");

    [Fact]
    public void Record_is_mapped()
    {
        CveDetailsInfo info = Read(Json).ToDomain(Id)!;

        Assert.Equal((Id, "made-up"), (info.Id, info.Description));
        Assert.Equal((2, 3), (info.Published!.Value.Value.Day, info.LastModified!.Value.Value.Day));
        Assert.Equal(["CWE-79", "CWE-20",], info.Weaknesses);
        Assert.Equal(
            ["https://example.com/1", "https://example.com/2",],
            info.References.Select(x => x.Url.InitialValue)
        );
        Assert.Equal(["patch", "advisory",], info.References[0].Tags);
    }

    // a score without a name gets the one of its range; version 2 has no critical
    [Fact]
    public void Newest_version_and_the_author_come_first()
    {
        Assert.Equal(
            [
                new CveDetailsCvss("4.0", "other", 9.1m, Severities.Critical, "CVSS:4.0/B"),
                new CveDetailsCvss("3.1", "author", 5.0m, Severities.Medium, "CVSS:3.1/A"),
                new CveDetailsCvss("3.1", "other", 7.5m, Severities.High, "CVSS:3.1/C"),
                new CveDetailsCvss("2.0", "author", 9.3m, Severities.High, "AV:N"),
            ],
            Read(Json).ToDomain(Id)!.Cvss
        );
    }

    [Fact]
    public void Description_in_another_language_is_better_than_none() => Assert.Equal(
        "autre",
        Read(Json.Replace("en-US", "de")).ToDomain(Id)!.Description
    );

    [Fact]
    public void Rejected_missing_or_another_record_gives_nothing()
    {
        Assert.Null(Read(Json.Replace("PUBLISHED", "REJECTED")).ToDomain(Id));
        Assert.Null(Read(Json).ToDomain(new CveId("CVE-2026-0002")));
        Assert.Null(Read("""{ "cveMetadata": { "cveId": "CVE-2026-0001", "state": "PUBLISHED" } }""").ToDomain(Id));
        Assert.Null(Read("{}").ToDomain(Id));
    }

    private static CveOrgRecordResponse Read(string json) =>
        JsonSerializer.Deserialize(json, CveOrgJsonContext.Default.CveOrgRecordResponse)!;
}