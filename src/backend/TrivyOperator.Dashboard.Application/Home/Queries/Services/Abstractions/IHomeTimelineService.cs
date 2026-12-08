using TrivyOperator.Dashboard.Application.Home.Queries.Models;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services.Abstractions;

namespace TrivyOperator.Dashboard.Application.Home.Queries.Services.Abstractions;

// the per day timelines of the home page, default context only (see HomeTimelineDtos)
// days: the range, ending today (UTC); null = the default of the timeline
public interface IHomeTimelineService : IQueryService
{
    // default range: the history retention (KeepDays), beyond it the deltas are not complete
    Task<HomeHistoryDriftDto> GetHistoryDrift(int? days, HomeFilter filter, CancellationToken ctx = default);

    // the same data as the history drift, normalized (lists and indexes): what the boxes and the graph are made of
    Task<HomeHistoryDriftNormalizedDto> GetHistoryDriftNormalized(
        int? days,
        HomeFilter filter,
        CancellationToken ctx = default
    );

    // the same data as the new images, normalized (lists and indexes): what the boxes and the graph are made of
    Task<HomeNewImagesNormalizedDto> GetNewImagesNormalized(
        int? days,
        HomeFilter filter,
        CancellationToken ctx = default
    );

    // default range: the history retention (KeepDays), as the history drift
    Task<HomeNewImagesDto> GetNewImages(int? days, HomeFilter filter, CancellationToken ctx = default);

    // default range: the history retention (KeepDays); the counts of what new-vulnerabilities / new-fixes list, per day
    Task<HomeNewVulnerabilitiesSummaryDto> GetNewVulnerabilitiesSummary(
        int? days,
        HomeFilter filter,
        CancellationToken ctx = default
    );

    Task<HomeNewFixesSummaryDto> GetNewFixesSummary(int? days, HomeFilter filter, CancellationToken ctx = default);

    // the severities do not apply: being exploited matters whatever the severity
    Task<HomeKnownExploitedSummaryDto> GetKnownExploitedSummary(
        int? days,
        HomeFilter filter,
        CancellationToken ctx = default
    );
}
