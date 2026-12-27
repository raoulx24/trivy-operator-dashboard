using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Codecs;
using TrivyOperator.Dashboard.Infrastructure.Caching.CacheEntityCodec.Codecs.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.CacheEntries;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.CacheEntryBuilders.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.CacheEntryBuilders;
using TrivyOperator.Dashboard.Testing;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Trivy.CacheEntryBuilders;

// the memory holds a report as a small entry plus its packed details: together they give the report back
public sealed class CacheEntryBuilderTests
{
    private static readonly ICacheEntityCodec Codec = new BrotliMemoryPackCacheEntityCodec();
    private static readonly Title Shared = new("made-up title");

    [Fact]
    public void Vulnerability_report_comes_back()
    {
        VulnerabilityReport report = Vulnerable();
        VulnerabilityReportCacheEntryBuilder<VulnerabilityReport, Digest> builder = new(Codec);

        CacheEntry<VulnerabilityReport, Digest> entry = builder.ToCacheEntry(report);

        Assert.Empty(entry.Entry.Vulnerabilities);
        Assert.Equivalent(report, builder.ToEntity(entry), true);
    }

    [Fact]
    public void Slim_vulnerability_report_comes_back()
    {
        VulnerabilityReport report = Vulnerable();
        ICacheEntryBuilder<VulnerabilityReport, VulnerabilityReportSlim, Digest> builder =
            new VulnerabilityReportSlimCacheEntryBuilder<VulnerabilityReport, VulnerabilityReportSlim, Digest>(Codec);

        CacheEntry<VulnerabilityReportSlim, Digest> entry = builder.ToCacheEntry(report);

        Assert.Equivalent(report, builder.ToEntity(entry), true);
        VulnerabilityReport summary = builder.ToSummary(entry);
        Assert.Empty(summary.Vulnerabilities);
        Assert.Equal(report.SeverityCounters, summary.SeverityCounters);
    }

    // a package on two paths: the rows share one score
    [Fact]
    public void Highest_score_of_a_repeated_package_is_kept()
    {
        VulnerabilityReportSlimCacheEntryBuilder<VulnerabilityReport, VulnerabilityReportSlim, Digest> builder =
            new(Codec);

        VulnerabilityReport back = builder.ToEntity(
            builder.ToCacheEntry(
                TestReports.VulnerabilityReport(
                    vulnerabilities:
                    [
                        TestReports.Vulnerability(score: 5),
                        TestReports.Vulnerability(score: 7),
                        TestReports.Vulnerability(score: 6),
                    ]
                )
            )
        );

        Assert.Equal([7, 7, 7,], back.Vulnerabilities.Select(x => x.Score.Value));
    }

    [Fact]
    public void Exposed_secret_report_comes_back()
    {
        ExposedSecretReport report =
            TestReports.ExposedSecretReport(secrets: [TestReports.Secret("one"), TestReports.Secret("two"),]);
        ExposedSecretReportCacheEntryBuilder builder = new(Codec);

        CacheEntry<ExposedSecretReport, Digest> entry = builder.ToCacheEntry(report);

        Assert.Empty(entry.Entry.Secrets);
        Assert.Equivalent(report, builder.ToEntity(entry), true);
    }

    [Fact]
    public void Config_audit_report_comes_back()
    {
        ConfigAuditReport report = TestReports.Assessment<ConfigAuditReport>(
            "team-a",
            checks: [TestReports.Check("KSV001"), TestReports.Check("KSV002", Severities.Low),]
        );
        SecurityAssessmentReportCacheEntryBuilder<ConfigAuditReport, Uid> builder = new(Codec);

        CacheEntry<ConfigAuditReport, Uid> entry = builder.ToCacheEntry(report);

        Assert.Empty(entry.Entry.Checks);
        Assert.Equivalent(report, builder.ToEntity(entry), true);
    }

    [Fact]
    public void Compliance_report_comes_back()
    {
        ClusterComplianceReport report =
            TestReports.ClusterComplianceReport("made-up", 1, 2, ("1.1", Severities.High, 2));
        ClusterComplianceReportCacheEntryBuilder builder = new(Codec);

        CacheEntry<ClusterComplianceReport, Uid> entry = builder.ToCacheEntry(report);

        Assert.Empty(entry.Entry.ControlChecks);
        Assert.Equivalent(report, builder.ToEntity(entry), true);
    }

    // the components get new ids: the root and the dependencies must follow them
    [Fact]
    public void Sbom_comes_back_with_its_dependencies()
    {
        SbomReport report = TestReports.SbomReport(
            components:
            [
                TestReports.Component("image", dependsOn: ["curl", "zlib",]),
                TestReports.Component("curl", "pkg:deb/debian/curl@8", dependsOn: "zlib"),
                TestReports.Component("zlib", "pkg:deb/debian/zlib@1"),
            ]
        );
        SbomReportCacheEntryBuilder<SbomReport, Digest> builder = new(Codec);

        CacheEntry<SbomReport, Digest> entry = builder.ToCacheEntry(report);
        SbomReport back = builder.ToEntity(entry);

        Assert.Empty(entry.Entry.Components);
        Assert.Equal(["image > curl zlib", "curl > zlib", "zlib > ",], back.Components.Select(Describe));
        Assert.Equal(back.Components[0].Id, back.RootNodeBomRef);
        Assert.Equal(report.Components.Select(x => x.Purl), back.Components.Select(x => x.Purl));

        string Describe(Component component) =>
            $"{component.Name.Value} > " + string.Join(
                ' ',
                component.DependsOnIds.Select(id => back.Components.Single(x => x.Id == id).Name.Value)
            );
    }

    // one CVE in two packages: its title is stored once
    private static VulnerabilityReport Vulnerable() => TestReports.VulnerabilityReport(
        vulnerabilities:
        [
            TestReports.Vulnerability(fixedVersion: "3.0.1", score: 7.5m),
            TestReports.Vulnerability("CVE-2026-0002", Severities.Low, "zlib", fixedVersion: "2") with
            {
                Title = Shared,
            },
            TestReports.Vulnerability("CVE-2026-0002", Severities.High, "curl", fixedVersion: "8") with
            {
                Title = Shared,
            },
        ]
    );
}