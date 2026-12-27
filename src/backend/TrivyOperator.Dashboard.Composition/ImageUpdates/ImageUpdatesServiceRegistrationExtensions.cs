using Microsoft.Extensions.DependencyInjection.Extensions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Metrics;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Services;
using TrivyOperator.Dashboard.Application.ImageUpdates.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Services;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Details.Abstractions;
using TrivyOperator.Dashboard.Composition.Shared;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.CacheEntries;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.Details.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Configuration;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Credentials;
using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Services;

namespace TrivyOperator.Dashboard.Composition.ImageUpdates;

public static class ImageUpdatesServiceRegistrationExtensions
{
    // the registry connections are renewed, so DNS changes (CDN backed registries) are picked up although the
    // hosted service (a singleton) keeps its typed HttpClient
    private static readonly TimeSpan PooledConnectionLifetime = TimeSpan.FromMinutes(15);

    // 1st level - main entrance
    public static void AddImageUpdatesRelatedServices(this IServiceCollection services, IConfiguration configuration)
    {
        ImageUpdatesCompositionMode mode = ImageUpdatesCompositionResolver.Resolve(configuration);

        // the mappings may also come from MappingsFile, see the configuration reader
        services.AddOptions<ImageUpdatesOptions>().Bind(configuration.GetSection("ImageUpdates"));

        switch (mode)
        {
            case ImageUpdatesCompositionMode.Disabled:
                CompositionLogger.Logger?.LogInformation("Image updates related services are disabled");
                services.AddScoped<IImageUpdatesService, ImageUpdatesNullService>();
                return;

            case ImageUpdatesCompositionMode.NoVulnerabilityReports:
                CompositionLogger.Logger?.LogInformation(
                    "Image updates related services are disabled - vulnerability reports are not enabled"
                );
                services.AddScoped<IImageUpdatesService, ImageUpdatesNullService>();
                return;

            case ImageUpdatesCompositionMode.NoDefaultContext:
                CompositionLogger.Logger?.LogInformation(
                    "Image updates related services are disabled - vulnerability reports are not watched " +
                    "(file repository or not the default context)"
                );
                services.AddScoped<IImageUpdatesService, ImageUpdatesNullService>();
                return;

            case ImageUpdatesCompositionMode.Enabled:
                CompositionLogger.Logger?.LogInformation("Adding Image updates related services");
                services.AddImageUpdatesServices(configuration);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }
    }

    // 2nd level - services registration
    private static void AddImageUpdatesServices(this IServiceCollection services, IConfiguration configuration)
    {
        CheckRegistryList(configuration, "ImageUpdates:RegistryAllowList");
        CheckRegistryList(configuration, "ImageUpdates:RegistryDenyList");

        // the subjects per context, with their last seen moment (grace period) - read by the query service
        services
            .AddSingleton<ICache<ContextName, ImageUpdateContextSubjects>,
                Cache<ContextName, ImageUpdateContextSubjects>>();
        // internal - registry data
        services.AddSingleton<ICache<ImageTagKey, TagDigestFetch>, Cache<ImageTagKey, TagDigestFetch>>();
        services.AddSingleton<ICache<Digest, IndexChildrenFetch>, Cache<Digest, IndexChildrenFetch>>();
        services.AddSingleton<ICache<ImageRepositoryKey, TagListFetch>, Cache<ImageRepositoryKey, TagListFetch>>();
        services.AddSingleton<ICache<ImageTagKey, NewerTagsFetch>, Cache<ImageTagKey, NewerTagsFetch>>();
        // public - the results, consumed by the query service
        services
            .AddSingleton<ICache<ImageUpdateSubject, ImageUpdateInfo>, Cache<ImageUpdateSubject, ImageUpdateInfo>>();
        // the outputs of each tick: the results above, the metrics; the digest lifetimes add theirs (when persisted)
        services.AddSingleton<IImageUpdateResultsProcessor, ImageUpdateResultsCacheProcessor>();
        services.AddSingleton<ImageUpdatesMetrics>();
        services.AddSingleton<IImageUpdateResultsProcessor, ImageUpdatesMetricsProcessor>();

        services.AddScoped<IImageUpdatesService, ImageUpdatesService>();

        services.AddSingleton<IImageUpdatesRefreshTrigger, ImageUpdatesRefreshTrigger>();
        services.AddSingleton<IRegistryEndpointResolver, RegistryEndpointResolver>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IRegistryCredentialProvider, DockerConfigFolderCredentialProvider>();
        services.AddSingleton<RegistryTokenCache>();

        // the subjects: every occurrence of the namespaced vulnerability reports in the slim report cache
        services.AddSingleton<IDetailReferenceProvider<ImageUpdateSubject>>(sp =>
            new InMemoryImageUpdateSubjectReferenceProvider(
                sp.GetRequiredService<IResourceDictionaryCache<Digest, CacheEntry<VulnerabilityReportSlim, Digest>>>()
            )
        );

        services.AddHttpClient<IRegistryClient, RegistryClient>(client =>
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd(Constants.UserAgentName);
                }
            )
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                {
                    PooledConnectionLifetime = PooledConnectionLifetime,
                }
            );

        services.AddHostedService<ImageUpdatesTimedHostedService>();
        // logs the loads and reloads of MappingsFile (the configuration root built by the configuration reader)
        services.AddHostedService(sp => new ImageUpdatesMappingsFileWatcher(
                configuration,
                sp.GetRequiredService<ILogger<ImageUpdatesMappingsFileWatcher>>()
            )
        );
    }

    // an invalid pattern stops the app at startup: it would match nothing, so a denied registry would be asked
    private static void CheckRegistryList(IConfiguration configuration, string key)
    {
        if (!RegistryPatternList.TryParse(configuration[key], out _, out string? error))
        {
            throw new InvalidOperationException($"{key}: {error}");
        }
    }
}
