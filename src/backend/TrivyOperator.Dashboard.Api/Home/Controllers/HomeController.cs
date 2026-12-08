using Microsoft.AspNetCore.Mvc;
using TrivyOperator.Dashboard.Application.Home.Queries.Models;
using TrivyOperator.Dashboard.Application.Home.Queries.Services.Abstractions;

namespace TrivyOperator.Dashboard.Api.Home.Controllers;

// the home page, one endpoint per widget
// since: start of the "since last visit" window (UTC, default: 24 hours ago); used only by the endpoints about changes
// severities: severity ids (0 critical ... 4 unknown, default: critical and high), e.g. ?severities=0&severities=1
// namespaces: only what runs in these namespaces (cluster scoped ones are then out), e.g. ?namespaces=a&namespaces=b
// limit: maximum number of items of a list
[ApiController]
[Route("api/home")]
public class HomeController(
    IHomeService homeService,
    IHomeSearchService homeSearchService,
    IHomeTimelineService homeTimelineService
) : ControllerBase
{
    private const int DefaultLimit = 20;
    private const int MaxLimit = 500;

    [HttpGet("data-health", Name = "GetHomeDataHealth")]
    [ProducesResponseType(typeof(HomeDataHealthDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetDataHealth(CancellationToken ctx) =>
        Ok(await homeService.GetDataHealth(ctx));

    [HttpGet("namespaces", Name = "GetHomeNamespaces")]
    [ProducesResponseType(typeof(IReadOnlyList<string>), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNamespaces(CancellationToken ctx) =>
        Ok(await homeService.GetNamespaces(ctx));

    [HttpGet("new-vulnerabilities", Name = "GetHomeNewVulnerabilities")]
    [ProducesResponseType(typeof(HomeNewVulnerabilitiesDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNewVulnerabilities(
        [FromQuery] DateTime? since,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetNewVulnerabilities(ToFilter(since, severities, namespaces, limit), ctx));

    // the new vulnerabilities per UTC day (all of them, not limited), days: the range ending today (UTC), at most 366;
    // default: the history retention
    [HttpGet("new-vulnerabilities/summary", Name = "GetHomeNewVulnerabilitiesSummary")]
    [ProducesResponseType(typeof(HomeNewVulnerabilitiesSummaryDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNewVulnerabilitiesSummary(
        [FromQuery] int? days,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(
            await homeTimelineService.GetNewVulnerabilitiesSummary(
                days,
                ToFilter(null, severities, namespaces, null),
                ctx
            )
        );

    // the known exploited ids per UTC day they became known exploited (as the "new" of the known exploited widget); the
    // severities do not apply
    [HttpGet("known-exploited/summary", Name = "GetHomeKnownExploitedSummary")]
    [ProducesResponseType(typeof(HomeKnownExploitedSummaryDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetKnownExploitedSummary(
        [FromQuery] int? days,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(await homeTimelineService.GetKnownExploitedSummary(days, ToFilter(null, null, namespaces, null), ctx));

    // the new fixes per UTC day (all of them, not limited), days as for the new vulnerabilities summary
    [HttpGet("new-fixes/summary", Name = "GetHomeNewFixesSummary")]
    [ProducesResponseType(typeof(HomeNewFixesSummaryDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNewFixesSummary(
        [FromQuery] int? days,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(await homeTimelineService.GetNewFixesSummary(days, ToFilter(null, severities, namespaces, null), ctx));

    // one id (exact match) of the new ones with everything: its new packages, all images and namespaces; the limit does not
    // apply
    [HttpGet("new-vulnerabilities/detailed", Name = "GetHomeNewVulnerabilityDetailed")]
    [ProducesResponseType(typeof(HomeNewVulnerabilityDetailDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNewVulnerabilityDetailed(
        [FromQuery] string? vulnerabilityId,
        [FromQuery] DateTime? since,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(
            await homeService.GetNewVulnerabilityDetailed(
                vulnerabilityId ?? string.Empty,
                ToFilter(since, severities, namespaces, null),
                ctx
            )
        );

    [HttpGet("new-fixes", Name = "GetHomeNewFixes")]
    [ProducesResponseType(typeof(HomeNewFixesDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNewFixes(
        [FromQuery] DateTime? since,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetNewFixes(ToFilter(since, severities, namespaces, limit), ctx));

    // one id (exact match) with new fixes, with everything: its packages whose fix is new, all images and namespaces; the
    // limit does not apply
    [HttpGet("new-fixes/detailed", Name = "GetHomeNewFixDetailed")]
    [ProducesResponseType(typeof(HomeNewFixDetailDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNewFixDetailed(
        [FromQuery] string? vulnerabilityId,
        [FromQuery] DateTime? since,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(
            await homeService.GetNewFixDetailed(
                vulnerabilityId ?? string.Empty,
                ToFilter(since, severities, namespaces, null),
                ctx
            )
        );

    [HttpGet("known-exploited", Name = "GetHomeKnownExploited")]
    [ProducesResponseType(typeof(HomeKnownExploitedDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetKnownExploited(
        [FromQuery] DateTime? since,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetKnownExploited(ToFilter(since, null, namespaces, limit), ctx));

    // one id (exact match) of the known exploited ones with everything: KEV / EUVD data, packages, all images and
    // namespaces; the limit does not apply
    [HttpGet("known-exploited/detailed", Name = "GetHomeKnownExploitedDetailed")]
    [ProducesResponseType(typeof(HomeKnownExploitedDetailDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetKnownExploitedDetailed(
        [FromQuery] string? vulnerabilityId,
        [FromQuery] DateTime? since,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(
            await homeService.GetKnownExploitedDetailed(
                vulnerabilityId ?? string.Empty,
                ToFilter(since, null, namespaces, null),
                ctx
            )
        );

    // the same data as new-vulnerabilities, flat: one row per (vulnerability id, package, image); the limit does not apply
    [HttpGet("new-vulnerabilities/denormalized", Name = "GetHomeNewVulnerabilitiesDenormalized")]
    [ProducesResponseType(typeof(HomeVulnerabilityRowsDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNewVulnerabilitiesDenormalized(
        [FromQuery] DateTime? since,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetNewVulnerabilitiesDenormalized(ToFilter(since, severities, namespaces, null), ctx));

    // the same data as new-fixes, flat; the limit does not apply
    [HttpGet("new-fixes/denormalized", Name = "GetHomeNewFixesDenormalized")]
    [ProducesResponseType(typeof(HomeVulnerabilityRowsDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNewFixesDenormalized(
        [FromQuery] DateTime? since,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetNewFixesDenormalized(ToFilter(since, severities, namespaces, null), ctx));

    // the same data as known-exploited, flat; the limit and the severities do not apply
    [HttpGet("known-exploited/denormalized", Name = "GetHomeKnownExploitedDenormalized")]
    [ProducesResponseType(typeof(HomeVulnerabilityRowsDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetKnownExploitedDenormalized(
        [FromQuery] DateTime? since,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetKnownExploitedDenormalized(ToFilter(since, null, namespaces, null), ctx));

    // days: the range ending today (UTC), at most 366; default: the history retention
    // activeImagesOnly: true (default) = only the images running now; false = also the history of the stale ones
    [HttpGet("history-drift", Name = "GetHomeHistoryDrift")]
    [ProducesResponseType(typeof(HomeHistoryDriftDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetHistoryDrift(
        [FromQuery] int? days,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        [FromQuery] bool? activeImagesOnly,
        CancellationToken ctx
    ) =>
        Ok(
            await homeTimelineService.GetHistoryDrift(
                days,
                ToFilter(null, severities, namespaces, null, activeImagesOnly ?? true),
                ctx
            )
        );

    // the same data as history-drift, normalized (lists and indexes): what the boxes and the graph are made of
    [HttpGet("history-drift/normalized", Name = "GetHomeHistoryDriftNormalized")]
    [ProducesResponseType(typeof(HomeHistoryDriftNormalizedDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetHistoryDriftNormalized(
        [FromQuery] int? days,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        [FromQuery] bool? activeImagesOnly,
        CancellationToken ctx
    ) =>
        Ok(
            await homeTimelineService.GetHistoryDriftNormalized(
                days,
                ToFilter(null, severities, namespaces, null, activeImagesOnly ?? true),
                ctx
            )
        );

    // days: the range ending today (UTC), at most 366; default: the history retention
    [HttpGet("new-images", Name = "GetHomeNewImages")]
    [ProducesResponseType(typeof(HomeNewImagesDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNewImages(
        [FromQuery] int? days,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(await homeTimelineService.GetNewImages(days, ToFilter(null, severities, namespaces, null), ctx));

    // the same data as new-images, normalized (lists and indexes): what the boxes and the graph are made of
    [HttpGet("new-images/normalized", Name = "GetHomeNewImagesNormalized")]
    [ProducesResponseType(typeof(HomeNewImagesNormalizedDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetNewImagesNormalized(
        [FromQuery] int? days,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(await homeTimelineService.GetNewImagesNormalized(days, ToFilter(null, severities, namespaces, null), ctx));

    [HttpGet("base-os", Name = "GetHomeBaseOs")]
    [ProducesResponseType(typeof(HomeBaseOsDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetBaseOs(
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetBaseOs(ToFilter(null, null, namespaces, limit), ctx));

    // every running image per namespace with its OS, no filters
    [HttpGet("base-os/images", Name = "GetHomeBaseOsImages")]
    [ProducesResponseType(typeof(HomeBaseOsImagesDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetBaseOsImages(CancellationToken ctx) =>
        Ok(await homeService.GetBaseOsImages(ctx));

    [HttpGet("fix-waiting", Name = "GetHomeFixWaiting")]
    [ProducesResponseType(typeof(HomeFixWaitingDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetFixWaiting(
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetFixWaiting(ToFilter(null, severities, namespaces, limit), ctx));

    // one id (exact match) with fixes waiting, with everything: all its packages with a fix, all images and namespaces; the
    // limit does not apply
    [HttpGet("fix-waiting/detailed", Name = "GetHomeFixWaitingDetailed")]
    [ProducesResponseType(typeof(HomeFixWaitingDetailDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetFixWaitingDetailed(
        [FromQuery] string? vulnerabilityId,
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(
            await homeService.GetFixWaitingDetailed(
                vulnerabilityId ?? string.Empty,
                ToFilter(null, severities, namespaces, null),
                ctx
            )
        );

    [HttpGet("failing-checks", Name = "GetHomeFailingChecks")]
    [ProducesResponseType(typeof(HomeFailingChecksDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetFailingChecks(
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetFailingChecks(ToFilter(null, severities, namespaces, limit), ctx));

    // one check (family and id, exact match) with everything: description, remediation, one row per failing resource;
    // the severities and the limit do not apply (a check has one severity)
    [HttpGet("failing-checks/detailed", Name = "GetHomeFailingCheckDetailed")]
    [ProducesResponseType(typeof(HomeFailingCheckDetailDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetFailingCheckDetailed(
        [FromQuery] string? family,
        [FromQuery] string? checkId,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(
            await homeService.GetFailingCheckDetailed(
                family ?? string.Empty,
                checkId ?? string.Empty,
                ToFilter(null, null, namespaces, null),
                ctx
            )
        );

    [HttpGet("oldest-images", Name = "GetHomeOldestImages")]
    [ProducesResponseType(typeof(HomeOldestImagesDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetOldestImages(
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetOldestImages(ToFilter(null, severities, namespaces, limit), ctx));

    [HttpGet("image-updates", Name = "GetHomeImageUpdates")]
    [ProducesResponseType(typeof(HomeImageUpdatesDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetImageUpdates(
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetImageUpdates(ToFilter(null, severities, namespaces, limit), ctx));

    // the severities do not apply; the whole kept range (see HomeTagDriftDto.From), every tag (not limited)
    [HttpGet("tag-drift", Name = "GetHomeTagDrift")]
    [ProducesResponseType(typeof(HomeTagDriftDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetTagDrift([FromQuery] string[]? namespaces, CancellationToken ctx) =>
        Ok(await homeService.GetTagDrift(ToFilter(null, null, namespaces, null), ctx));

    // the severities do not apply: an exposed secret matters whatever the severity; the limit is the number of images
    [HttpGet("exposed-secrets", Name = "GetHomeExposedSecrets")]
    [ProducesResponseType(typeof(HomeExposedSecretsDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetExposedSecrets(
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetExposedSecrets(ToFilter(null, null, namespaces, limit), ctx));

    [HttpGet("package-hotspots", Name = "GetHomePackageHotspots")]
    [ProducesResponseType(typeof(HomePackageHotspotsDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetPackageHotspots(
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeService.GetPackageHotspots(ToFilter(null, severities, namespaces, limit), ctx));

    [HttpGet("reach-epss", Name = "GetHomeReachEpss")]
    [ProducesResponseType(typeof(HomeReachEpssDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetReachEpss(
        [FromQuery] int[]? severities,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        [FromQuery] double? minEpss,
        CancellationToken ctx
    ) =>
        Ok(
            await homeService.GetReachEpss(
                ToFilter(null, severities, namespaces, limit),
                minEpss is null ? null : Math.Clamp(minEpss.Value, 0, 1),
                ctx
            )
        );

    // the cluster compliance reports with the controls passing, no filters
    [HttpGet("compliance", Name = "GetHomeCompliance")]
    [ProducesResponseType(typeof(HomeComplianceDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetCompliance(CancellationToken ctx) =>
        Ok(await homeService.GetCompliance(ctx));

    // the worst failing controls of one report (reportUid), the most failing first; the limit caps them (default 5)
    [HttpGet("compliance/worst-controls", Name = "GetHomeComplianceWorstControls")]
    [ProducesResponseType(typeof(HomeComplianceWorstControlsDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> GetComplianceWorstControls(
        [FromQuery] string? reportUid,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(
            await homeService.GetComplianceWorstControls(
                reportUid ?? string.Empty,
                ToFilter(null, null, null, limit ?? 5),
                ctx
            )
        );

    // "where is" searches: query = what is searched (see HomeSearchDtos for the matching rules)

    [HttpGet("where-is/vulnerability", Name = "GetHomeWhereIsVulnerability")]
    [ProducesResponseType(typeof(HomeWhereIsVulnerabilityDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> FindVulnerability(
        [FromQuery] string? query,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(
            await homeSearchService.FindVulnerability(
                query ?? string.Empty,
                ToFilter(null, null, namespaces, limit),
                ctx
            )
        );

    // one id (exact match) with everything: all images and namespaces, packages, KEV / EPSS; the limit does not apply
    [HttpGet("where-is/vulnerability/detailed", Name = "GetHomeWhereIsVulnerabilityDetailed")]
    [ProducesResponseType(typeof(HomeWhereIsVulnerabilityDetailDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> FindVulnerabilityDetailed(
        [FromQuery] string? vulnerabilityId,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(
            await homeSearchService.FindVulnerabilityDetailed(
                vulnerabilityId ?? string.Empty,
                ToFilter(null, null, namespaces, null),
                ctx
            )
        );

    [HttpGet("where-is/package", Name = "GetHomeWhereIsPackage")]
    [ProducesResponseType(typeof(HomeWhereIsPackageDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> FindPackage(
        [FromQuery] string? query,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeSearchService.FindPackage(query ?? string.Empty, ToFilter(null, null, namespaces, limit), ctx));

    // one version of a package (exact match) with everything: all images and namespaces, licenses, vulnerabilities; the
    // limit does not apply
    [HttpGet("where-is/package/detailed", Name = "GetHomeWhereIsPackageDetailed")]
    [ProducesResponseType(typeof(HomeWhereIsPackageDetailDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> FindPackageDetailed(
        [FromQuery] string? packageKey,
        [FromQuery] string? version,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(
            await homeSearchService.FindPackageDetailed(
                packageKey ?? string.Empty,
                version ?? string.Empty,
                ToFilter(null, null, namespaces, null),
                ctx
            )
        );

    [HttpGet("where-is/license", Name = "GetHomeWhereIsLicense")]
    [ProducesResponseType(typeof(HomeWhereIsLicenseDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> FindLicense(
        [FromQuery] string? query,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeSearchService.FindLicense(query ?? string.Empty, ToFilter(null, null, namespaces, limit), ctx));

    // one license (exact match) with everything: all the package versions, images and namespaces; the limit does not apply
    [HttpGet("where-is/license/detailed", Name = "GetHomeWhereIsLicenseDetailed")]
    [ProducesResponseType(typeof(HomeWhereIsLicenseDetailDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> FindLicenseDetailed(
        [FromQuery] string? license,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(
            await homeSearchService.FindLicenseDetailed(
                license ?? string.Empty,
                ToFilter(null, null, namespaces, null),
                ctx
            )
        );

    [HttpGet("where-is/check", Name = "GetHomeWhereIsCheck")]
    [ProducesResponseType(typeof(HomeWhereIsCheckDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> FindCheck(
        [FromQuery] string? query,
        [FromQuery] string[]? namespaces,
        [FromQuery] int? limit,
        CancellationToken ctx
    ) =>
        Ok(await homeSearchService.FindCheck(query ?? string.Empty, ToFilter(null, null, namespaces, limit), ctx));

    // one check (family and id, exact match) with everything: one row per failing resource; the limit does not apply
    [HttpGet("where-is/check/detailed", Name = "GetHomeWhereIsCheckDetailed")]
    [ProducesResponseType(typeof(HomeWhereIsCheckDetailDto), StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> FindCheckDetailed(
        [FromQuery] string? family,
        [FromQuery] string? checkId,
        [FromQuery] string[]? namespaces,
        CancellationToken ctx
    ) =>
        Ok(
            await homeSearchService.FindCheckDetailed(
                family ?? string.Empty,
                checkId ?? string.Empty,
                ToFilter(null, null, namespaces, null),
                ctx
            )
        );

    private static HomeFilter ToFilter(
        DateTime? since,
        int[]? severities,
        string[]? namespaces,
        int? limit,
        bool activeImagesOnly = true
    ) =>
        new(
            ToSince(since),
            severities,
            namespaces is null ? null : [.. namespaces.Where(x => !string.IsNullOrWhiteSpace(x)),],
            Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit),
            activeImagesOnly
        );

    // the binder gives a local time for a "Z" value and an unspecified one when there is no offset; both mean UTC here
    private static DateTime ToSince(DateTime? since) =>
        since switch
        {
            null => DateTime.UtcNow.AddDays(-1),
            { Kind: DateTimeKind.Local, } value => value.ToUniversalTime(),
            { Kind: DateTimeKind.Unspecified, } value => DateTime.SpecifyKind(value, DateTimeKind.Utc),
            { } value => value,
        };
}
