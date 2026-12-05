using TrivyOperator.Dashboard.Composition.Configuration;
using TrivyOperator.Dashboard.Composition.DistributedCache;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;

namespace TrivyOperator.Dashboard.Composition.DigestLifetimes;

internal static class DigestLifetimeCompositionResolver
{
    // the vulnerability reports watched (default context, no file repository) and a distributed cache configured (by
    // any feature that persists); it does not require one by itself
    internal static DigestLifetimeCompositionMode Resolve(IConfiguration configuration)
    {
        bool isVulnerabilityReportEnabled =
            configuration.LoadEnabledTrivyReports().GetValueOrDefault(nameof(VulnerabilityReport));

        return isVulnerabilityReportEnabled
               && configuration.LoadWatchVulnerabilityReports()
               && DistributedCacheCompositionResolver.IsRequired(configuration)
            ? DigestLifetimeCompositionMode.DistributedCache
            : DigestLifetimeCompositionMode.Disabled;
    }
}

internal enum DigestLifetimeCompositionMode
{
    Disabled,
    DistributedCache,
}
