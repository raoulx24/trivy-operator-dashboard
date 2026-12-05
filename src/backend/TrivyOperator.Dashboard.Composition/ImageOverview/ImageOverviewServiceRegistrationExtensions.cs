using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Services;
using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Composition.Shared;

namespace TrivyOperator.Dashboard.Composition.ImageOverview;

public static class ImageOverviewServiceRegistrationExtensions
{
    // the providers of the disabled reports are empty ones, registered by the Trivy reports composition; the CVE
    // enrichment, end of life and digest lifetimes services say themselves when they are disabled
    public static void AddImageOverviewRelatedServices(this IServiceCollection services, IConfiguration configuration)
    {
        CompositionLogger.Logger?.LogInformation("Adding Image Overview related services");

        services.AddScoped<IImageOverviewService, ImageOverviewService>();
    }
}
