using TrivyOperator.Dashboard.Composition.Configuration;

namespace TrivyOperator.Dashboard.Composition.AdvisoryDetails;

internal static class AdvisoryDetailsCompositionResolver
{
    // only the ids of the vulnerability reports can be looked up (unless AdvisoryDetails:AllowAnyId)
    // - watched reports (default context): the vulnerability definitions store
    // - reports read on demand (multi-context, file repository): the slim reports of the current context
    internal static AdvisoryDetailsCompositionMode Resolve(IConfiguration configuration)
    {
        if (!configuration.LoadUseAdvisoryDetails())
        {
            return AdvisoryDetailsCompositionMode.Disabled;
        }

        // not gated - needs no subjects, so no vulnerability reports either
        if (configuration.LoadAdvisoryDetailsAllowAnyId())
        {
            return AdvisoryDetailsCompositionMode.AnyId;
        }

        if (!configuration.LoadUseAnyVulnerabilityReport())
        {
            return AdvisoryDetailsCompositionMode.NoVulnerabilityReports;
        }

        return configuration.LoadWatchVulnerabilityReports() ? AdvisoryDetailsCompositionMode.Enabled
            : AdvisoryDetailsCompositionMode.EnabledOnDemand;
    }
}

internal enum AdvisoryDetailsCompositionMode
{
    Disabled,
    NoVulnerabilityReports,
    Enabled,
    EnabledOnDemand,
    AnyId,
}
