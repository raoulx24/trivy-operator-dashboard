using System.Text.Json;
using TrivyOperator.Dashboard.Domain.AdvisoryDetails.Entities;
using TrivyOperator.Dashboard.Domain.CveDetails.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.Osv.Mappers;
using TrivyOperator.Dashboard.Infrastructure.Osv.Models;
using TrivyOperator.Dashboard.Infrastructure.Osv.Serializations;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Osv.Mappers;

// a shortened answer of the OSV API
public sealed class OsvMapperTests
{
    private const string Json = """
        { "id": "GHSA-aaaa-bbbb-cccc", "summary": " short ", "details": "long",
          "published": "2026-01-02T10:15:09Z", "modified": "2026-01-03T10:15:09Z", "withdrawn": "2026-01-04T10:15:09Z",
          "aliases": ["CVE-2026-0001", "cve-2026-0001", " "], "upstream": ["CVE-2026-0002"],
          "severity": [ { "type": "CVSS_V3", "score": "CVSS:3.1/A" }, { "type": "CVSS_V4" } ],
          "database_specific": { "severity": "MODERATE", "cwe_ids": ["CWE-79", "cwe-79", 5, "CWE-20"] },
          "references": [ { "type": "WEB", "url": "https://example.com/1" },
            { "type": "FIX", "url": "https://example.com/1" }, { "type": "WEB" } ] }
        """;

    private static readonly VulnerabilityId Id = new("GHSA-aaaa-bbbb-cccc");

    [Fact]
    public void Record_is_mapped()
    {
        AdvisoryDetailsInfo info = Read(Json).ToDomain(Id)!;

        Assert.Equal((Id, "short", "long"), (info.Id, info.Summary, info.Description));
        Assert.Equal(
            (2, 3, 4),
            (info.Published!.Value.Value.Day, info.LastModified!.Value.Value.Day, info.Withdrawn!.Value.Value.Day)
        );
        Assert.Equal(["CVE-2026-0001",], info.Aliases);
        Assert.Equal(["CVE-2026-0002",], info.Upstream);
        Assert.Equal([new AdvisoryDetailsSeverity("CVSS_V3", "CVSS:3.1/A"),], info.Severities);
        Assert.Equal(["CWE-79", "CWE-20",], info.Weaknesses);
        CveDetailsReference reference = Assert.Single(info.References);
        Assert.Equal("https://example.com/1", reference.Url.InitialValue);
        Assert.Equal(["WEB", "FIX",], reference.Tags);
    }

    // this part of the record is free: each source has its own
    [Theory]
    [InlineData("""{ "severity": "critical" }""", "CRITICAL")]
    [InlineData("""{ "severity": "HIGH" }""", "HIGH")]
    [InlineData("""{ "severity": "MODERATE" }""", "MEDIUM")]
    [InlineData("""{ "severity": "LOW" }""", "LOW")]
    [InlineData("""{ "severity": "made-up" }""", null)]
    [InlineData("""{ "severity": 7, "cwe_ids": "CWE-79" }""", null)]
    [InlineData("[]", null)]
    [InlineData("null", null)]
    public void Severity_is_the_one_of_the_source_or_none(string databaseSpecific, string? expected)
    {
        AdvisoryDetailsInfo info =
            Read($$"""{ "id": "GHSA-aaaa-bbbb-cccc", "database_specific": {{databaseSpecific}} }""").ToDomain(Id)!;

        Assert.Equal(expected, info.Severity?.Value);
        Assert.Empty(info.Weaknesses);
    }

    [Fact]
    public void Another_record_gives_nothing()
    {
        Assert.Null(Read(Json).ToDomain(new VulnerabilityId("GHSA-aaaa-bbbb-dddd")));
        Assert.Null(Read("{}").ToDomain(Id));
    }

    private static OsvVulnerabilityResponse Read(string json) =>
        JsonSerializer.Deserialize(json, OsvJsonContext.Default.OsvVulnerabilityResponse)!;
}