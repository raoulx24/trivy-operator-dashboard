using Microsoft.Extensions.Configuration;
using TrivyOperator.Dashboard.Composition.AdvisoryDetails;
using TrivyOperator.Dashboard.Composition.Configuration;
using TrivyOperator.Dashboard.Composition.CveDetails;
using TrivyOperator.Dashboard.Composition.CveEnrichment;
using TrivyOperator.Dashboard.Composition.CveSubjects;
using TrivyOperator.Dashboard.Composition.DigestLifetimes;
using TrivyOperator.Dashboard.Composition.DistributedCache;
using TrivyOperator.Dashboard.Composition.EndOfLife;
using TrivyOperator.Dashboard.Composition.GitHub;
using TrivyOperator.Dashboard.Composition.History;
using TrivyOperator.Dashboard.Composition.ImageUpdates;
using TrivyOperator.Dashboard.Composition.Kubernetes;
using TrivyOperator.Dashboard.Composition.ScanOnDemand;
using TrivyOperator.Dashboard.Composition.Tests.Fakes;
using TrivyOperator.Dashboard.Composition.Trivy;
using TrivyOperator.Dashboard.Composition.WatcherStates;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;

namespace TrivyOperator.Dashboard.Composition.Tests;

// which features are on, for the settings of the user
public sealed class CompositionModeTests
{
    private const string BothVulnerabilityReportsOff =
        "EnabledTrivyReports:VulnerabilityReport=false;EnabledTrivyReports:ClusterVulnerabilityReport=false";

    [Fact]
    public void Shipped_settings_need_a_cluster_and_redis()
    {
        Assert.Equal(
            [
                "AdvisoryDetails Enabled",
                "ConfigAuditReport DefaultContext",
                "CveDetails AnyCve",
                "CveEnrichment Enabled",
                "CveSubjects Enabled",
                "DigestLifetimes DistributedCache",
                "EndOfLife Enabled",
                "History DistributedCache",
                "ImageUpdates Enabled",
                "Kubernetes DefaultContext",
                "Namespaces DynamicDefaultContext",
                "Redis True",
                "Releases Enabled",
                "ScanOnDemand False",
                "VulnerabilityReport DefaultContext",
                "WatcherStates Enabled",
            ],
            Modes(string.Empty)
        );
    }

    // each row has everything that is not as with the shipped settings
    [Theory]
    [InlineData("AdvisoryDetails:Enabled=false", "AdvisoryDetails Disabled")]
    [InlineData("AdvisoryDetails:AllowAnyId=true", "AdvisoryDetails AnyId")]
    [InlineData("CveDetails:Enabled=false", "CveDetails Disabled")]
    [InlineData("CveDetails:AllowAnyCve=false", "CveDetails Enabled")]
    [InlineData(
        "CveEnrichment:Enabled=false;CveDetails:AllowAnyCve=false",
        "CveDetails Enabled, CveEnrichment Disabled"
    )]
    [InlineData("EndOfLife:Enabled=false", "EndOfLife Disabled")]
    [InlineData("ImageUpdates:Enabled=false", "ImageUpdates Disabled")]
    [InlineData("GitHub:ServerCheckForUpdates=false", "Releases Disabled")]
    [InlineData("ScanOnDemand:Enabled=true", "ScanOnDemand True")]
    [InlineData("EnabledTrivyReports:ConfigAuditReport=false", "ConfigAuditReport Disabled")]
    [InlineData("Kubernetes:NamespaceList=team-a", "Namespaces StaticDefaultContext")]
    // nobody asks for the CVE subjects any more
    [InlineData(
        "CveEnrichment:Enabled=false;CveDetails:Enabled=false",
        "CveDetails Disabled, CveEnrichment Disabled, CveSubjects NoConsumers"
    )]
    [InlineData("CveEnrichment:Enabled=false", "CveEnrichment Disabled, CveSubjects NoConsumers")]
    // the digest lifetimes are kept only when something else needs Redis
    [InlineData("History:Enabled=false", "DigestLifetimes Disabled, History Disabled, Redis False")]
    [InlineData("History:Enabled=false;ScanOnDemand:Enabled=true", "History Disabled, ScanOnDemand True")]
    // the cluster wide reports have CVEs too, but no history
    [InlineData(
        "EnabledTrivyReports:VulnerabilityReport=false",
        "DigestLifetimes Disabled, History Disabled, ImageUpdates NoVulnerabilityReports, Redis False, " +
        "VulnerabilityReport Disabled"
    )]
    [InlineData(
        "CveDetails:AllowAnyCve=false;" + BothVulnerabilityReportsOff,
        "AdvisoryDetails NoVulnerabilityReports, CveDetails NoVulnerabilityReports, " +
        "CveEnrichment NoVulnerabilityReports, CveSubjects NoVulnerabilityReports, DigestLifetimes Disabled, " +
        "EndOfLife NoVulnerabilityReports, History Disabled, ImageUpdates NoVulnerabilityReports, Redis False, " +
        "VulnerabilityReport Disabled"
    )]
    // not only the ids of the reports are looked up: the reports are not needed
    [InlineData(
        "AdvisoryDetails:AllowAnyId=true;" + BothVulnerabilityReportsOff,
        "AdvisoryDetails AnyId, CveEnrichment NoVulnerabilityReports, " +
        "CveSubjects NoVulnerabilityReports, DigestLifetimes Disabled, EndOfLife NoVulnerabilityReports, " +
        "History Disabled, ImageUpdates NoVulnerabilityReports, Redis False, VulnerabilityReport Disabled"
    )]
    [InlineData(
        "Kubernetes:UseDefaultContext=false;ScanOnDemand:Enabled=true;CveDetails:AllowAnyCve=false",
        "AdvisoryDetails EnabledOnDemand, ConfigAuditReport MultiContext, CveDetails EnabledOnDemand, " +
        "CveEnrichment NoDefaultContext, CveSubjects NoDefaultContext, DigestLifetimes Disabled, History Disabled, " +
        "ImageUpdates NoDefaultContext, Kubernetes MultiContext, Namespaces DynamicMultiContext, Redis False, " +
        "VulnerabilityReport MultiContext, WatcherStates Disabled"
    )]
    [InlineData(
        "Kubernetes:UseDefaultContext=false;Kubernetes:NamespaceList=team-a;CveDetails:AllowAnyCve=false",
        "AdvisoryDetails EnabledOnDemand, ConfigAuditReport MultiContext, CveDetails EnabledOnDemand, " +
        "CveEnrichment NoDefaultContext, CveSubjects NoDefaultContext, DigestLifetimes Disabled, History Disabled, " +
        "ImageUpdates NoDefaultContext, Kubernetes MultiContext, Namespaces StaticMultiContext, Redis False, " +
        "VulnerabilityReport MultiContext, WatcherStates Disabled"
    )]
    // the reports without a folder are off
    [InlineData(
        "FileRepository:BasePath=/reports;ScanOnDemand:Enabled=true;CveDetails:AllowAnyCve=false",
        "AdvisoryDetails EnabledOnDemand, ConfigAuditReport Disabled, CveDetails EnabledOnDemand, " +
        "CveEnrichment NoDefaultContext, CveSubjects NoDefaultContext, DigestLifetimes Disabled, History Disabled, " +
        "ImageUpdates NoDefaultContext, Kubernetes Disabled, Namespaces Disabled, Redis False, " +
        "VulnerabilityReport FileRepository"
    )]
    public void Setting_changes_only_what_depends_on_it(string settings, string changes)
    {
        Assert.Equal(changes, string.Join(", ", Modes(settings).Except(Modes(string.Empty))));
    }

    // the health probes of the deployment call this port
    [Theory]
    [InlineData("8080", 8080)]
    [InlineData("80", 8900)]
    [InlineData("70000", 8900)]
    [InlineData("made-up", 8900)]
    [InlineData("", 8900)]
    public void Port_that_cannot_be_used_is_the_default_one(string value, int port)
    {
        Assert.Equal(port, TestSettings.With($"MainAppPort={value}").GetPort("MainAppPort", 8900));
    }

    // the Helm chart always sets the port, empty by default
    [Theory]
    [InlineData("OpenTelemetry:Enabled=true;OpenTelemetry:PrometheusExporterPort=8901", true)]
    [InlineData("OpenTelemetry:Enabled=true;OpenTelemetry:PrometheusExporterPort=", false)]
    [InlineData("OpenTelemetry:Enabled=false;OpenTelemetry:PrometheusExporterPort=8901", false)]
    public void Metrics_are_exposed_only_with_a_port(string settings, bool isUsed)
    {
        Assert.Equal(isUsed, TestSettings.With(settings).LoadUsePrometheusExporter());
    }

    // the Helm chart sets them as upper case environment variables
    [Theory]
    [InlineData("FileRepository:VulnerabilityReportCrSubpath")]
    [InlineData("FILEREPOSITORY:VULNERABILITYREPORTCRSUBPATH")]
    public void Folder_of_a_report_is_read_in_any_case(string key)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([KeyValuePair.Create<string, string?>(key, "vulnerability_reports"),])
            .Build();

        Assert.True(configuration.LoadTrivyReportsInFileRepo().GetValueOrDefault(nameof(VulnerabilityReport)));
    }

    private static IEnumerable<string> Modes(string settings)
    {
        IConfiguration configuration = TestSettings.With(settings);

        return
        [
            $"AdvisoryDetails {AdvisoryDetailsCompositionResolver.Resolve(configuration)}",
            $"ConfigAuditReport {TrivyReportCompositionResolver.Resolve<ConfigAuditReport>(configuration)}",
            $"CveDetails {CveDetailsCompositionResolver.Resolve(configuration)}",
            $"CveEnrichment {CveEnrichmentCompositionResolver.Resolve(configuration)}",
            $"CveSubjects {CveSubjectsCompositionResolver.Resolve(configuration)}",
            $"DigestLifetimes {DigestLifetimeCompositionResolver.Resolve(configuration)}",
            $"EndOfLife {EndOfLifeCompositionResolver.Resolve(configuration)}",
            $"History {HistoryCompositionResolver.Resolve(configuration)}",
            $"ImageUpdates {ImageUpdatesCompositionResolver.Resolve(configuration)}",
            $"Kubernetes {KubernetesCompositionResolver.Resolve(configuration)}",
            $"Namespaces {NamespaceCompositionResolver.Resolve(configuration)}",
            $"Redis {DistributedCacheCompositionResolver.IsRequired(configuration)}",
            $"Releases {ReleasesCompositionResolver.Resolve(configuration)}",
            $"ScanOnDemand {ScanOnDemandCompositionResolver.IsEnabled(configuration)}",
            $"VulnerabilityReport {TrivyReportCompositionResolver.Resolve<VulnerabilityReport>(configuration)}",
            $"WatcherStates {WatcherStateCompositionResolver.Resolve(configuration)}",
        ];
    }
}