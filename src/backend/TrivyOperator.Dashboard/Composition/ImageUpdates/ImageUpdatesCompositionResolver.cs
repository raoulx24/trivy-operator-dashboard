using TrivyOperator.Dashboard.Composition.Configuration;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;

namespace TrivyOperator.Dashboard.Composition.ImageUpdates;

internal static class ImageUpdatesCompositionResolver
{
    // the subjects come only from the namespaced vulnerability reports, read from their in-memory slim cache, which
    // exists only when they are watched (default context, no file repository)
    internal static ImageUpdatesCompositionMode Resolve(IConfiguration configuration)
    {
        if (!configuration.LoadUseImageUpdates())
        {
            return ImageUpdatesCompositionMode.Disabled;
        }

        if (!configuration.LoadEnabledTrivyReports().GetValueOrDefault(nameof(VulnerabilityReport)))
        {
            return ImageUpdatesCompositionMode.NoVulnerabilityReports;
        }

        return configuration.LoadWatchVulnerabilityReports()
            ? ImageUpdatesCompositionMode.Enabled
            : ImageUpdatesCompositionMode.NoDefaultContext;
    }
}

internal enum ImageUpdatesCompositionMode
{
    Disabled,
    NoVulnerabilityReports,
    NoDefaultContext,
    Enabled,
}
