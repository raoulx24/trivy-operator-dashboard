using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using TrivyOperator.Dashboard.Application.History.EventPipeline.BackgroundQueue;
using TrivyOperator.Dashboard.Application.History.EventPipeline.EventDispatchers;
using TrivyOperator.Dashboard.Application.History.EventPipeline.EventDispatchers.Abstractions;
using TrivyOperator.Dashboard.Application.History.EventPipeline.EventPipelineStarters;
using TrivyOperator.Dashboard.Application.History.EventPipeline.EventProcessors.Abstractions;
using TrivyOperator.Dashboard.Application.History.EventPipeline.EventPublisher;
using TrivyOperator.Dashboard.Application.History.EventPipeline.EventPublisher.Abstractions;
using TrivyOperator.Dashboard.Application.History.FixedVersionHistory.Housekeeping;
using TrivyOperator.Dashboard.Application.History.FixedVersionHistory.KubernetesEventProcessors;
using TrivyOperator.Dashboard.Application.History.FixedVersionHistory.Metrics;
using TrivyOperator.Dashboard.Application.History.Queries.History.Services;
using TrivyOperator.Dashboard.Application.History.Queries.History.Services.Abstractions;
using TrivyOperator.Dashboard.Application.History.VulnerabilityReportsHistory.EventProcessors;
using TrivyOperator.Dashboard.Application.History.VulnerabilityReportsHistory.KubernetesEventProcessors;
using TrivyOperator.Dashboard.Application.History.VulnerabilityReportsHistory.Metrics;
using TrivyOperator.Dashboard.Application.History.VulnerabilityReportsHistory.Retention;
using TrivyOperator.Dashboard.Application.Kubernetes.EventPipeline.EventProcessors.Abstractions;
using TrivyOperator.Dashboard.Application.Kubernetes.WatcherState.Models;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Details.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Details.Options;
using TrivyOperator.Dashboard.Application.Shared.EventPipeline.EventPipelineStarters.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Jobs.Abstractions;
using TrivyOperator.Dashboard.Composition.Configuration;
using TrivyOperator.Dashboard.Composition.DistributedCache;
using TrivyOperator.Dashboard.Composition.Shared;
using TrivyOperator.Dashboard.Composition.Trivy;
using TrivyOperator.Dashboard.Domain.History.FixedVersionHistory.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Entities;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Services;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Services.Abstractions;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.History.EventPipeline.BackgroundQueues;
using TrivyOperator.Dashboard.Infrastructure.History.Stores;

namespace TrivyOperator.Dashboard.Composition.History;

public static class HistoryServiceRegistrationExtensions
{
    // 1st level - main entrances
    public static void AddHistoryRelatedServices(this IServiceCollection services, IConfiguration configuration)
    {
        HistoryCompositionMode mode = HistoryCompositionResolver.Resolve(configuration);

        switch (mode)
        {
            case HistoryCompositionMode.Disabled:
                CompositionLogger.Logger?.LogInformation("History related services are disabled");
                services.AddTransient<IVulnerabilityReportsHistoryService, VulnerabilityReportsHistoryNullService>();

                services.AddSingleton<
                    IVulnerabilityReportsHistoryStore, DistributedCacheVulnerabilityReportsHistoryNullStore>();

                services.AddSingleton<IFixedVersionHistoryStore, DistributedCacheFixedVersionHistoryNullStore>();


                break;

            case HistoryCompositionMode.DistributedCache:
                CompositionLogger.Logger?.LogInformation("Adding History related services");
                services.AddDistributedCacheHistoryServices(configuration);
                services.AddHistoryMigrationServices();
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }

        // TODO: add this in program.cs
        // builder.Services.AddHistoryRelatedServices(builder.Configuration);
        //
        // WebApplication app = builder.Build();
        //
        // await app.RunHistoryMigrationsAsync();
    }

    // 2nd level - services registration
    private static void AddDistributedCacheHistoryServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        // registered in background settings. left here for reference
        // services.Configure<VulnerabilityReportsHistoryOptions>(configuration.GetSection("History"));
        // services.Configure<RetentionOptions>(configuration.GetSection("History").GetSection("Retention"));

        // the limits of RetentionPolicy. Not corrected silently: a KeepDays of 0 read as 1 would delete the history
        // ValidateOnStart: a bad value stops the app at startup, not the clean-up hours later
        services.AddOptions<RetentionOptions>()
            .Validate(x => x.KeepDays >= 1, "History:Retention:KeepDays must be at least 1.")
            .Validate(x => x.KeepLast >= 2, "History:Retention:KeepLast must be at least 2.")
            .ValidateOnStart();

        services.AddDistributedCacheServices(configuration);

        services.AddSingleton<IVulnerabilityReportsHistoryStore, DistributedCacheVulnerabilityReportsHistoryStore>();

        services
            .AddSingleton<IVulnerabilityReportsHistoryRetentionService, VulnerabilityReportsHistoryRetentionService>();

        services.TryAddSingleton(TimeProvider.System);
        services
            .AddSingleton<IKubernetesEventProcessor<VulnerabilityReport, Digest>,
                VulnerabilityReportsHistoryRefresher>();

        services.AddScoped<IVulnerabilityReportsHistoryService, VulnerabilityReportsHistoryService>();

        services.AddHostedService<VulnerabilityReportsHistoryRetentionTimedHostedService>();

        services.AddHistoryEventPipelineServices<Snapshot>();

        services.AddFixedVersionHistoryServices(configuration);
    }

    // fixed version history per (vulnerability id, package), fed by the namespaced and the cluster vulnerability reports
    private static void AddFixedVersionHistoryServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        // a disabled report type has no watcher to wait for
        Dictionary<string, bool> enabledReports = configuration.LoadEnabledTrivyReports();
        Type[] watchedReportTypes =
        [
            .. new[] { typeof(VulnerabilityReport), typeof(ClusterVulnerabilityReport), }
                .Where(x => enabledReports.GetValueOrDefault(x.Name)),
        ];

        services.AddSingleton<IFixedVersionHistoryStore, DistributedCacheFixedVersionHistoryStore>();
        services.AddSingleton<FixedVersionHistoryMetrics>();

        services.AddSingleton<
            IKubernetesEventProcessor<VulnerabilityReport, Digest>,
            FixedVersionHistoryCollector<VulnerabilityReport, Digest>>();
        services.AddSingleton<
            IKubernetesEventProcessor<ClusterVulnerabilityReport, Uid>,
            FixedVersionHistoryCollector<ClusterVulnerabilityReport, Uid>>();

        // the references are the ones of the vulnerability details housekeeping (both report kinds)
        services.AddHostedService(sp => new FixedVersionHistoryHousekeepingHostedService(
                sp.GetRequiredService<IOptionsMonitor<DetailsOptions>>(),
                sp.GetRequiredService<IFixedVersionHistoryStore>(),
                [
                    .. sp.GetKeyedServices<IDetailReferenceProvider<PackageVulnerabilityKey>>(
                        DetailFamilies.Vulnerability
                    ),
                ],
                watchedReportTypes,
                sp.GetRequiredService<ICache<WatcherId, WatcherStateInfo>>(),
                sp.GetRequiredService<IJobStatusRegistry>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<FixedVersionHistoryHousekeepingHostedService>>()
            )
        );
    }

    private static void AddHistoryEventPipelineServices<THistoryResource>(this IServiceCollection services)
        where THistoryResource : class
    {
        services.AddSingleton<IEventPipelineStarter, HistoryEventPipelineStarter<THistoryResource>>();

        services.AddSingleton<IHistoryEventPublisher<THistoryResource>, HistoryEventPublisher<THistoryResource>>();

        services.AddSingleton<IHistoryBackgroundQueue<THistoryResource>, HistoryBackgroundQueue<THistoryResource>>();

        services.AddSingleton<IHistoryEventDispatcher<THistoryResource>, HistoryEventDispatcher<THistoryResource>>();

        services.AddSingleton<VulnerabilityReportsHistoryMetrics>();
        services.AddSingleton<IHistoryEventProcessor<Snapshot>, VulnerabilityReportsHistoryMetricsProcessor>();
    }
}
