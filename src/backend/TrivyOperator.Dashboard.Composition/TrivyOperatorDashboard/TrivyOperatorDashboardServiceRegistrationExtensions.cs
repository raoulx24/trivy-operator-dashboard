using Microsoft.Extensions.DependencyInjection.Extensions;
using TrivyOperator.Dashboard.Composition.AdvisoryDetails;
using TrivyOperator.Dashboard.Composition.Alerts;
using TrivyOperator.Dashboard.Composition.BackendSettings;
using TrivyOperator.Dashboard.Composition.CveDetails;
using TrivyOperator.Dashboard.Composition.CveEnrichment;
using TrivyOperator.Dashboard.Composition.CveSubjects;
using TrivyOperator.Dashboard.Composition.DigestLifetimes;
using TrivyOperator.Dashboard.Composition.DistributedCache;
using TrivyOperator.Dashboard.Composition.EndOfLife;
using TrivyOperator.Dashboard.Composition.GitHub;
using TrivyOperator.Dashboard.Composition.History;
using TrivyOperator.Dashboard.Composition.Home;
using TrivyOperator.Dashboard.Composition.ImageOverview;
using TrivyOperator.Dashboard.Composition.ImageUpdates;
using TrivyOperator.Dashboard.Composition.Kubernetes;
using TrivyOperator.Dashboard.Composition.ScanOnDemand;
using TrivyOperator.Dashboard.Composition.Shared;
using TrivyOperator.Dashboard.Composition.Trivy;
using TrivyOperator.Dashboard.Composition.VulnerabilityOverview;
using TrivyOperator.Dashboard.Composition.WatcherStates;

namespace TrivyOperator.Dashboard.Composition.TrivyOperatorDashboard;

public static class TrivyOperatorDashboardServiceRegistrationExtensions
{
    public static void AddTrivyOperatorDashboardServices(this IServiceCollection services, IConfiguration configuration)
    {
        // the clock of the timed jobs
        services.TryAddSingleton(TimeProvider.System);

        services.AddJobStatusServices();
        services.AddAlertsRelatedServices();
        services.AddBackendSettingsRelatedServices(configuration);
        services.AddGitHubRelatedServices(configuration);
        services.AddEndOfLifeRelatedServices(configuration);
        services.AddImageUpdatesRelatedServices(configuration);
        services.AddCveSubjectsRelatedServices(configuration);
        services.AddCveEnrichmentRelatedServices(configuration);
        services.AddCveDetailsRelatedServices(configuration);
        services.AddAdvisoryDetailsRelatedServices(configuration);
        services.AddKubernetesRelatedServices(configuration);
        services.AddNamespaceRelatedServices(configuration);
        services.AddTrivyReportRelatedServices(configuration);
        services.AddImageOverviewRelatedServices(configuration);
        services.AddVulnerabilityOverviewRelatedServices(configuration);
        services.AddWatcherStateRelatedServices(configuration);
        services.AddHistoryRelatedServices(configuration);
        services.AddScanOnDemandRelatedServices(configuration);
        services.AddDigestLifetimeRelatedServices(configuration);
        services.AddHomeRelatedServices(configuration);
        // last: the null persistence migrations runner when no feature registered the real one
        services.AddPersistenceMigrationNullRunner();
    }
}
