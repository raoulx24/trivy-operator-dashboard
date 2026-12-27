using System.Text.Json;
using TrivyOperator.Dashboard.Domain.CveDetails.Entities;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Nvd.Mappers;
using TrivyOperator.Dashboard.Infrastructure.Nvd.Models;
using TrivyOperator.Dashboard.Infrastructure.Nvd.Serializations;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Nvd.Mappers;

// a shortened answer of the NVD API
public sealed class NvdMapperTests
{
    private const string Json = """
        { "resultsPerPage": 1, "totalResults": 1, "vulnerabilities": [ { "cve": {
          "id": "CVE-2026-0001", "published": "2026-01-02T10:15:09.143", "lastModified": "2026-01-03T10:15:09.143",
          "descriptions": [ { "lang": "es", "value": "en otro idioma" }, { "lang": "en", "value": " made-up " } ],
          "metrics": {
            "cvssMetricV2": [ { "source": "nvd@nist.gov", "type": "Primary", "baseSeverity": "HIGH",
              "cvssData": { "version": "2.0", "vectorString": "AV:N", "baseScore": 9.3 } } ],
            "cvssMetricV31": [
              { "source": "cna@example.com", "type": "Secondary",
                "cvssData": { "version": "3.1", "vectorString": "CVSS:3.1/A", "baseScore": 5.0,
                  "baseSeverity": "MEDIUM" } },
              { "source": "nvd@nist.gov", "type": "Primary",
                "cvssData": { "version": "3.1", "vectorString": "CVSS:3.1/B", "baseScore": 9.8,
                  "baseSeverity": "CRITICAL" } },
              { "source": "without a score", "type": "Primary", "cvssData": { "version": "3.1" } }
            ],
            "cvssMetricV40": [ { "source": "cna@example.com", "type": "Secondary",
              "cvssData": { "version": "4.0", "vectorString": "CVSS:4.0/C", "baseScore": 7.1,
                "baseSeverity": "HIGH" } } ]
          },
          "weaknesses": [
            { "description": [ { "lang": "en", "value": "CWE-79" } ] },
            { "description": [ { "lang": "en", "value": "cwe-79" }, { "lang": "en", "value": "CWE-20" } ] }
          ],
          "references": [ { "url": "https://example.com/1", "tags": ["Patch"] }, { "url": " " },
            { "url": "https://example.com/2" } ]
        } } ] }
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
        Assert.Equal(["Patch",], info.References[0].Tags);
        Assert.Empty(info.References[1].Tags);
    }

    // the page shows the first one as the score of the CVE
    [Fact]
    public void Newest_version_and_the_own_score_of_NVD_come_first()
    {
        Assert.Equal(
            [
                new CveDetailsCvss("4.0", "cna@example.com", 7.1m, Severities.High, "CVSS:4.0/C"),
                new CveDetailsCvss("3.1", "nvd@nist.gov", 9.8m, Severities.Critical, "CVSS:3.1/B"),
                new CveDetailsCvss("3.1", "cna@example.com", 5.0m, Severities.Medium, "CVSS:3.1/A"),
                new CveDetailsCvss("2.0", "nvd@nist.gov", 9.3m, Severities.High, "AV:N"),
            ],
            Read(Json).ToDomain(Id)!.Cvss
        );
    }

    [Fact]
    public void Answer_without_the_asked_record_gives_nothing()
    {
        Assert.Null(Read(Json).ToDomain(new CveId("CVE-2026-0002")));
        Assert.Null(Read("""{ "vulnerabilities": [ { } ] }""").ToDomain(Id));
        Assert.Null(Read("{}").ToDomain(Id));
    }

    [Fact]
    public void Record_without_details_is_empty()
    {
        CveDetailsInfo info = Read("""{ "vulnerabilities": [ { "cve": { "id": "cve-2026-0001" } } ] }""").ToDomain(Id)!;

        Assert.Empty(info.Description);
        Assert.Null(info.Published);
        Assert.Empty(info.Cvss);
        Assert.Empty(info.Weaknesses);
        Assert.Empty(info.References);
    }

    private static NvdCveResponse Read(string json) =>
        JsonSerializer.Deserialize(json, NvdJsonContext.Default.NvdCveResponse)!;
}