using Microsoft.Extensions.Options;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Abstractions;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Options;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Services;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.AdvisoryDetails.Services;
using TrivyOperator.Dashboard.Application.Metrics.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.VulnerabilitySubjects.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.VulnerabilitySubjects.Services;
using TrivyOperator.Dashboard.Composition.Shared;
using TrivyOperator.Dashboard.Composition.Trivy;
using TrivyOperator.Dashboard.Domain.AdvisoryDetails.Entities;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Details;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache.Abstractions;
using TrivyOperator.Dashboard.Infrastructure.Caching.InMemory.Details.Vulnerabilities;
using TrivyOperator.Dashboard.Infrastructure.Osv.Services;

namespace TrivyOperator.Dashboard.Composition.AdvisoryDetails;

// the public records of the vulnerability ids that are not CVEs (GHSA, GO, DLA...), from OSV.dev
public static class AdvisoryDetailsServiceRegistrationExtensions
{
    // 1st level - main entrance
    public static void AddAdvisoryDetailsRelatedServices(this IServiceCollection services, IConfiguration configuration)
    {
        AdvisoryDetailsCompositionMode mode = AdvisoryDetailsCompositionResolver.Resolve(configuration);

        services.AddOptions<AdvisoryDetailsOptions>().Bind(configuration.GetSection("AdvisoryDetails"));

        switch (mode)
        {
            case AdvisoryDetailsCompositionMode.Disabled:
                CompositionLogger.Logger?.LogInformation("Advisory Details related services are disabled");
                services.AddSingleton<IAdvisoryDetailsService, AdvisoryDetailsNullService>();
                return;

            case AdvisoryDetailsCompositionMode.NoVulnerabilityReports:
                CompositionLogger.Logger?.LogInformation(
                    "Advisory Details related services are disabled - no vulnerability reports are enabled"
                );
                services.AddSingleton<IAdvisoryDetailsService, AdvisoryDetailsNullService>();
                return;

            case AdvisoryDetailsCompositionMode.Enabled:
                CompositionLogger.Logger?.LogInformation("Adding Advisory Details related services");
                // the only consumer of the vulnerability subjects, so they are registered here
                services.AddVulnerabilitySubjects();
                services.AddAdvisoryDetailsServices(
                    configuration,
                    sp => new VulnerabilitySubjectsAdvisoryDetailsSubjects(
                        sp.GetRequiredService<IVulnerabilitySubjects>()
                    )
                );
                break;

            case AdvisoryDetailsCompositionMode.EnabledOnDemand:
                CompositionLogger.Logger?.LogInformation(
                    "Adding Advisory Details related services - the ids are looked for in the vulnerability reports of the current context"
                );
                services.AddAdvisoryDetailsServices(
                    configuration,
                    sp => new ReportEntriesAdvisoryDetailsSubjects(
                        new ReportEntriesVulnerabilityLookup(
                            sp.GetService<IResourceEntryProvider<VulnerabilityReportSlim, Digest>>(),
                            sp.GetService<IResourceEntryProvider<ClusterVulnerabilityReportSlim, Uid>>()
                        )
                    )
                );
                break;

            case AdvisoryDetailsCompositionMode.AnyId:
                CompositionLogger.Logger?.LogWarning(
                    "Adding Advisory Details related services - any id can be looked up (AdvisoryDetails:AllowAnyId), the dashboard is a proxy to OSV.dev"
                );
                services.AddAdvisoryDetailsServices(configuration, null);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }
    }

    // 2nd level - services registration
    // all singletons - the service holds the in-flight calls
    // not gated (AdvisoryDetails:AllowAnyId, no subjects factory) - the service gets no subjects and looks up any id
    private static void AddAdvisoryDetailsServices(
        this IServiceCollection services,
        IConfiguration configuration,
        Func<IServiceProvider, IAdvisoryDetailsSubjects>? subjectsFactory
    )
    {
        // only Ok results, until the whole cache expires (InMemoryCache:AdvisoryDetails - idle or max age)
        services.AddSingleton<ICache<VulnerabilityId, VulnerabilitySourceResult<AdvisoryDetailsInfo>>>(sp =>
            new ExpiringCache<VulnerabilityId, VulnerabilitySourceResult<AdvisoryDetailsInfo>>(
                sp.GetRequiredService<IMetricsClient>(),
                sp.GetRequiredService<IOptions<InMemoryCacheOptions>>().Value.AdvisoryDetails
            )
        );

        services.AddOptions<OsvOptions>().Bind(configuration.GetSection("AdvisoryDetails:Osv"));
        services.AddHttpClient(
            OsvClient.HttpClientName,
            client =>
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd(Constants.UserAgentName);
            }
        );
        services.AddSingleton<IAdvisoryDetailsProvider, OsvClient>();

        services.AddSingleton<IAdvisoryDetailsService>(sp => new AdvisoryDetailsService(
                subjectsFactory?.Invoke(sp),
                sp.GetRequiredService<ICache<VulnerabilityId, VulnerabilitySourceResult<AdvisoryDetailsInfo>>>(),
                sp.GetRequiredService<IAdvisoryDetailsProvider>()
            )
        );
    }

    // read from the vulnerability definitions store of the vulnerability reports (collected and swept there); the store
    // exists only when the vulnerability reports keep slim reports (default context, watched)
    private static void AddVulnerabilitySubjects(this IServiceCollection services) =>
        services.AddSingleton<IVulnerabilitySubjects>(sp => new InMemoryVulnerabilitySubjects(
                sp.GetKeyedService<IResourceDictionaryCache<VulnerabilityId, DetailEntry<VulnerabilityDefinition>>>(
                    DetailFamilies.Vulnerability
                )
            )
        );
}
