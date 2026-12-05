using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Models;

namespace TrivyOperator.Dashboard.Application.ImageOverview.Queries.Services.Abstractions;

public interface IImageOverviewService
{
    // the overview of the digest; null when no image report (vulnerability, exposed secret, SBOM) exists for it
    Task<ImageOverviewDto?> GetImageOverview(
        string imageDigest,
        string? namespaceName = null,
        CancellationToken ctx = default);

    // true when any image report exists for the digest
    Task<bool> ImageOverviewExists(
        string imageDigest,
        CancellationToken ctx = default);
}
