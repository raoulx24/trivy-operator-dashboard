using TrivyOperator.Dashboard.Application.CveEnrichment.Queries.Models;
using TrivyOperator.Dashboard.Application.CveEnrichment.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Models;
using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.History.Queries.History.Shared;
using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Mappers;
using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Models;
using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Shared;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Entities;
using TrivyOperator.Dashboard.Domain.DigestLifetimes.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Entities;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.Stores.Abstractions;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.Entities.Abstracts;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageOverview.Queries.Services;

public sealed class ImageOverviewService(
    IResourceProvider<VulnerabilityReport, Digest> vulnerabilityReportProvider,
    IResourceProvider<ExposedSecretReport, Digest> exposedSecretReportProvider,
    IResourceProvider<SbomReport, Digest> sbomReportProvider,
    IResourceProvider<ConfigAuditReport, Uid> configAuditReportProvider,
    IVulnerabilityReportsHistoryStore vrHistoryStore,
    ICveEnrichmentService cveEnrichmentService,
    IEndOfLifeService endOfLifeService,
    IDigestLifetimeStore digestLifetimeStore
) : IImageOverviewService
{
    // a digest first seen this close to the start of the recording may run since before it
    private static readonly TimeSpan LowerBoundWindow = TimeSpan.FromDays(1);

    public async Task<ImageOverviewDto?> GetImageOverview(
        string imageDigest,
        string? namespaceName = null,
        CancellationToken ctx = default
    )
    {
        Digest digest = new(imageDigest);

        // the vulnerability report hydrated (its details), the SBOM decoded (its components: one image, reduced to a few
        // numbers, nothing kept), the exposed secret report as a summary
        VulnerabilityReport? vulnerabilityReport = InNamespace(
            await vulnerabilityReportProvider.GetResource(digest, ctx),
            namespaceName
        );
        ExposedSecretReport? exposedSecretReport = InNamespace(
            await exposedSecretReportProvider.GetResourceSummary(digest, ctx),
            namespaceName
        );
        SbomReport? sbomReport = InNamespace(await sbomReportProvider.GetResource(digest, ctx), namespaceName);

        IImageReport[] reports =
        [
            .. new IImageReport?[]
            {
                vulnerabilityReport, exposedSecretReport, sbomReport,
            }.OfType<IImageReport>(),
        ];

        // the newest workload names the image, as in the vulnerability reports; only the ones of the namespace asked
        ReportImageOccurrence? occurrence = reports.OrderByDescending(static x => x.LastSeenAt.Value)
            .Select(x => x.Occurrences
                .Where(o => namespaceName is null || o.Metadata.NamespaceName == new NamespaceName(namespaceName))
                .Newest()
            )
            .FirstOrDefault(static x => x is not null);

        if (occurrence is null)
        {
            return null;
        }

        ConfigAuditReport[] configAuditReports =
        [
            .. await TrivyQuerySupport.GetResources(configAuditReportProvider, namespaceName, ctx),
        ];

        IReadOnlyList<SnapshotIndexEntry> snapshots =
            await HistoryQuerySupport.GetResourceIndexes(vrHistoryStore, digest, namespaceName, ctx);

        return new ImageOverviewDto
        {
            ImageDigest = digest.Value,
            ImageRegistry = occurrence.ImageMeta.Registry.Value,
            ImageName = occurrence.ImageMeta.Repo.Value,
            ImageTag = occurrence.ImageMeta.Tag.Value,
            Os = vulnerabilityReport is null ? null : vulnerabilityReport.Os.ToImageOsDto(await GetOsEolInfos(ctx)),
            VulnerabilityReport =
                vulnerabilityReport?.ToImageVulnerabilityReportDto(
                    vulnerabilityReport is null ? null : await GetCveInfos(ctx)
                ),
            ExposedSecretReport = exposedSecretReport?.SeverityCounters.ToImageSeveritiesDto(),
            SbomReport = sbomReport?.ToImageSbomReportDto(),
            Running = await GetRunning(digest, ctx),
            Workloads = reports.ToImageWorkloadDtos(configAuditReports, namespaceName),
            VrHistory = snapshots.ToImageVrHistoryDto(),
        };
    }

    public async Task<bool> ImageOverviewExists(string imageDigest, CancellationToken ctx = default)
    {
        Digest digest = new(imageDigest);

        // these reports are digest aggregates, so namespace filtering is not applicable at the provider level
        if (await vulnerabilityReportProvider.GetResourceSummary(digest, ctx) is not null)
        {
            return true;
        }

        if (await exposedSecretReportProvider.GetResourceSummary(digest, ctx) is not null)
        {
            return true;
        }

        return await sbomReportProvider.GetResourceSummary(digest, ctx) is not null;
    }

    private static TReport? InNamespace<TReport>(TReport? report, string? namespaceName)
        where TReport : class, IImageReport =>
        namespaceName is null || report?.HasNamespaceName(new NamespaceName(namespaceName)) == true ? report : null;

    // by upper case CVE id; null when the CVE enrichment is disabled
    private async Task<IReadOnlyDictionary<string, CveInfoDto>?> GetCveInfos(CancellationToken ctx)
    {
        if (!cveEnrichmentService.IsEnabled)
        {
            return null;
        }

        return (await cveEnrichmentService.GetAll(ctx)).GroupBy(static x => x.CveId.ToUpperInvariant())
            .ToDictionary(static x => x.Key, static x => x.First());
    }

    // by (family, version), as the home base OS widget; null when the end of life is disabled
    private async Task<IReadOnlyDictionary<(string Family, string Version), EolInfoDto>?> GetOsEolInfos(
        CancellationToken ctx
    )
    {
        if (!endOfLifeService.IsEnabled)
        {
            return null;
        }

        return (await endOfLifeService.GetAll(EolSubjectKindModel.Os, ctx)).GroupBy(static x => (x.Name, x.Version))
            .ToDictionary(static x => x.Key, static x => x.First());
    }

    // the history start is the earliest first seen in the cluster of any digest, as the oldest running images widget
    private async Task<ImageRunningDto?> GetRunning(Digest digest, CancellationToken ctx)
    {
        if (!digestLifetimeStore.IsEnabled)
        {
            return null;
        }

        IReadOnlyDictionary<Digest, DigestLifetime> lifetimes = await digestLifetimeStore.GetAllAsync(ctx);

        if (!lifetimes.TryGetValue(digest, out DigestLifetime? lifetime) ||
            lifetime.ClusterFirstSeenAt is not { } firstSeenAt)
        {
            return null;
        }

        DateTime historyStartedAt = lifetimes.Values.Select(static x => x.ClusterFirstSeenAt)
            .OfType<Timestamp>()
            .Min(static x => x.Value);

        return new ImageRunningDto
        {
            FirstSeenAt = firstSeenAt.Value,
            IsLowerBound = firstSeenAt.Value - historyStartedAt < LowerBoundWindow,
        };
    }
}
