using TrivyOperator.Dashboard.Application.DigestLifetimes.KubernetesEventProcessors;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Options;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Services;
using TrivyOperator.Dashboard.Application.DigestLifetimes.Services.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.Kubernetes.EventPipeline.EventProcessors.Abstractions;
using TrivyOperator.Dashboard.Composition.DistributedCache;
using TrivyOperator.Dashboard.Composition.Shared;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Migrations;
using TrivyOperator.Dashboard.Infrastructure.DigestLifetimes.Stores;
using TrivyOperator.Dashboard.Infrastructure.History.Migrations.Migrator.Abstractions;

namespace TrivyOperator.Dashboard.Composition.DigestLifetimes;

public static class DigestLifetimeServiceRegistrationExtensions
{
    // 1st level - main entrance
    public static void AddDigestLifetimeRelatedServices(this IServiceCollection services, IConfiguration configuration)
    {
        DigestLifetimeCompositionMode mode = DigestLifetimeCompositionResolver.Resolve(configuration);

        switch (mode)
        {
            case DigestLifetimeCompositionMode.Disabled:
                CompositionLogger.Logger?.LogInformation("Digest lifetime related services are disabled");
                services.AddSingleton<IDigestLifetimeStore, DistributedCacheDigestLifetimeNullStore>();
                break;

            case DigestLifetimeCompositionMode.DistributedCache:
                CompositionLogger.Logger?.LogInformation("Adding Digest lifetime related services");
                services.AddDistributedCacheDigestLifetimeServices(configuration);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }

        // the readers of the timelines (Home, image updates); with the null store it reads nothing
        services.AddSingleton<ITagTimelineReader, TagTimelineReader>();
    }

    // 2nd level - services registration
    private static void AddDistributedCacheDigestLifetimeServices(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        services.AddDistributedCacheServices(configuration);

        services.Configure<DigestLifetimeOptions>(configuration.GetSection("DigestLifetimes"));

        services.AddSingleton<IDigestLifetimeStore, DistributedCacheDigestLifetimeStore>();

        // the cluster source: every vulnerability report seen (the resolver requires them watched)
        services.AddSingleton<IKubernetesEventProcessor<VulnerabilityReport, Digest>, DigestLifetimeCollector>();

        services.AddHostedService<DigestLifetimeRetentionTimedHostedService>();

        // the registry source: check A of the image updates (used only when image updates run)
        services.AddSingleton<IImageUpdateResultsProcessor, DigestLifetimeRegistryProcessor>();

        services.AddPersistenceMigrationRunner();
        services.AddSingleton<IPersistenceMigration, DigestLifetimeV1Migration>();
    }
}
