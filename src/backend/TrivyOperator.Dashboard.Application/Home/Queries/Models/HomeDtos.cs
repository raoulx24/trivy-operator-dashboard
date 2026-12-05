using TrivyOperator.Dashboard.Application.DigestLifetimes.Queries.Models;
namespace TrivyOperator.Dashboard.Application.Home.Queries.Models;

// the DTOs of the home page, one per widget; each one tells whether its data sources are available
// (UnavailableReason is set when IsAvailable is false)
// units, everywhere: VulnerabilityIds = distinct vulnerability ids (risk), ActiveVulnerabilities = distinct
// (vulnerability id, package) rows (fix work), Images / Namespaces / Workloads = reach
// severities are severity ids (0 critical ... 4 unknown); dates are UTC

public sealed record HomeTotalsDto(
    int VulnerabilityIds,
    int ActiveVulnerabilities,
    int Images,
    int Namespaces,
    int Workloads);

public sealed record HomeActiveVulnerabilityDto(
    string VulnerabilityId,
    string PackageKey,
    string PackageName,
    string? Title,
    int SeverityId,
    string? FixedVersion,
    DateTime? Published,
    // null when the row existed before the fixed version tracking started (its age is unknown)
    DateTime? FirstSeenAt,
    // the current fix exists since (a lower bound of the waiting time)
    DateTime? FixSince,
    // the fix appeared after the row was first seen; null when the row came with its fix
    DateTime? FixAppearedAt,
    bool IsKnownExploited,
    double? EpssPercentile,
    int Images,
    int Namespaces,
    int Workloads,
    IReadOnlyList<string> NamespaceNames,
    IReadOnlyList<string> ImageNames,
    // per image (as ImageNames), its digests (several when the tag was pulled at different times), sorted; none for a
    // cluster scoped image
    IReadOnlyList<IReadOnlyList<string>> ImageDigests);

// active vulnerabilities first seen since Since
public sealed record HomeNewVulnerabilitiesDto(
    bool IsAvailable,
    string? UnavailableReason,
    DateTime Since,
    DateTime? FixTrackingStartedAt,
    HomeTotalsDto Totals,
    IReadOnlyList<HomeActiveVulnerabilityDto> Items);

// one package of a new vulnerability: the row (vulnerability id, package) first seen since Since
public sealed record HomeNewVulnerabilityPackageDto(
    string PackageKey,
    string PackageName,
    IReadOnlyList<string> InstalledVersions,
    string? FixedVersion,
    int SeverityId,
    DateTime? Published,
    DateTime FirstSeenAt,
    // the current fix exists since (a lower bound of the waiting time); null without a fix
    DateTime? FixSince,
    // the fix appeared after the row was first seen; null when the row came with its fix
    DateTime? FixAppearedAt,
    int Images,
    // the images that have it: indexes in the ImageNames of the item
    IReadOnlyList<int> ImageIndexes);

// one vulnerability id of the new ones, everything: its packages first seen since Since (only these), and the images and
// namespaces they run in (sorted, not capped)
public sealed record HomeNewVulnerabilityDetailItemDto(
    string VulnerabilityId,
    string? Title,
    // the highest severity of its new packages
    int SeverityId,
    bool IsKnownExploited,
    DateOnly? KevDateAdded,
    double? EpssPercentile,
    IReadOnlyList<HomeNewVulnerabilityPackageDto> Packages,
    int Images,
    int Namespaces,
    int Workloads,
    IReadOnlyList<string> NamespaceNames,
    IReadOnlyList<string> ImageNames,
    // per image (as ImageNames), the namespaces it runs in: indexes in NamespaceNames; with the ImageIndexes of the packages,
    // that is what a page needs to filter the three lists by each other
    IReadOnlyList<IReadOnlyList<int>> ImageNamespaceIndexes,
    // per image (as ImageNames), its digests (several when the tag was pulled at different times), sorted; none for a
    // cluster scoped image
    IReadOnlyList<IReadOnlyList<string>> ImageDigests);

// Item is null when the id has no row first seen since Since (in the severities and namespaces asked)
public sealed record HomeNewVulnerabilityDetailDto(
    bool IsAvailable,
    string? UnavailableReason,
    string VulnerabilityId,
    DateTime Since,
    string? Note,
    HomeNewVulnerabilityDetailItemDto? Item);

// active vulnerabilities whose fix appeared since Since (FixAppearedAt >= Since; the ones that came with their fix
// are not here)
public sealed record HomeNewFixesDto(
    bool IsAvailable,
    string? UnavailableReason,
    DateTime Since,
    DateTime? FixTrackingStartedAt,
    HomeTotalsDto Totals,
    IReadOnlyList<HomeActiveVulnerabilityDto> Items);

// one package of a vulnerability with a new fix: the row (vulnerability id, package) whose fix appeared since Since
public sealed record HomeNewFixPackageDto(
    string PackageKey,
    string PackageName,
    IReadOnlyList<string> InstalledVersions,
    string FixedVersion,
    int SeverityId,
    DateTime? Published,
    // null when the row existed before the fixed version tracking started (its age is unknown)
    DateTime? FirstSeenAt,
    // the fix appeared at (>= Since)
    DateTime FixAppearedAt,
    int Images,
    // the images that have it: indexes in the ImageNames of the item
    IReadOnlyList<int> ImageIndexes);

// one vulnerability id with new fixes, everything: its packages whose fix appeared since Since (only these), and the
// images and namespaces they run in (sorted, not capped)
public sealed record HomeNewFixDetailItemDto(
    string VulnerabilityId,
    string? Title,
    // the highest severity of its packages with a new fix
    int SeverityId,
    bool IsKnownExploited,
    DateOnly? KevDateAdded,
    double? EpssPercentile,
    IReadOnlyList<HomeNewFixPackageDto> Packages,
    int Images,
    int Namespaces,
    int Workloads,
    IReadOnlyList<string> NamespaceNames,
    IReadOnlyList<string> ImageNames,
    // per image (as ImageNames), the namespaces it runs in: indexes in NamespaceNames
    IReadOnlyList<IReadOnlyList<int>> ImageNamespaceIndexes,
    // per image (as ImageNames), its digests (several when the tag was pulled at different times), sorted; none for a
    // cluster scoped image
    IReadOnlyList<IReadOnlyList<string>> ImageDigests);

// Item is null when the id has no row with a fix that appeared since Since (in the severities and namespaces asked)
public sealed record HomeNewFixDetailDto(
    bool IsAvailable,
    string? UnavailableReason,
    string VulnerabilityId,
    DateTime Since,
    string? Note,
    HomeNewFixDetailItemDto? Item);

// fixable active vulnerabilities, oldest fix first
public sealed record HomeFixWaitingDto(
    bool IsAvailable,
    string? UnavailableReason,
    DateTime? FixTrackingStartedAt,
    HomeTotalsDto Totals,
    IReadOnlyList<HomeActiveVulnerabilityDto> Items);

// one package of a vulnerability waiting for its fix to be applied: the row (vulnerability id, package) with a fix
public sealed record HomeFixWaitingPackageDto(
    string PackageKey,
    string PackageName,
    IReadOnlyList<string> InstalledVersions,
    string FixedVersion,
    int SeverityId,
    DateTime? Published,
    // null when the row existed before the fixed version tracking started (its age is unknown)
    DateTime? FirstSeenAt,
    // the current fix exists since (a lower bound of the waiting time); null without history
    DateTime? FixSince,
    // the fix appeared after the row was first seen; null when the row came with its fix
    DateTime? FixAppearedAt,
    int Images,
    // the images that have it: indexes in the ImageNames of the item
    IReadOnlyList<int> ImageIndexes);

// one vulnerability id waiting for fixes, everything: all its packages with a fix, and the images and namespaces they run
// in (sorted, not capped)
public sealed record HomeFixWaitingDetailItemDto(
    string VulnerabilityId,
    string? Title,
    // the highest severity of its packages with a fix
    int SeverityId,
    bool IsKnownExploited,
    DateOnly? KevDateAdded,
    double? EpssPercentile,
    IReadOnlyList<HomeFixWaitingPackageDto> Packages,
    int Images,
    int Namespaces,
    int Workloads,
    IReadOnlyList<string> NamespaceNames,
    IReadOnlyList<string> ImageNames,
    // per image (as ImageNames), the namespaces it runs in: indexes in NamespaceNames
    IReadOnlyList<IReadOnlyList<int>> ImageNamespaceIndexes,
    // per image (as ImageNames), its digests (several when the tag was pulled at different times), sorted; none for a
    // cluster scoped image
    IReadOnlyList<IReadOnlyList<string>> ImageDigests);

// Item is null when the id has no row with a fix running now (in the severities and namespaces asked)
public sealed record HomeFixWaitingDetailDto(
    bool IsAvailable,
    string? UnavailableReason,
    string VulnerabilityId,
    string? Note,
    HomeFixWaitingDetailItemDto? Item);

// known exploited (CISA KEV or ENISA EUVD) vulnerabilities running now, one item per vulnerability id
// the list (widget): only what a row shows, the rest is in the detailed one
public sealed record HomeKnownExploitedItemDto(
    string VulnerabilityId,
    string? Title,
    // the highest severity of its packages
    int SeverityId,
    DateOnly? KevDateAdded,
    bool? KevKnownRansomwareCampaignUse,
    DateTime? EuvdExploitedSince,
    double? EpssPercentile,
    // known exploited since Since (KEV addition or EUVD exploitation moment)
    bool IsNewSince,
    int Packages,
    // the packages with a fix
    int FixablePackages,
    int Images,
    int Namespaces,
    int Workloads);

public sealed record HomeKnownExploitedDto(
    bool IsAvailable,
    string? UnavailableReason,
    DateTime Since,
    int NewSinceCount,
    HomeTotalsDto Totals,
    IReadOnlyList<HomeKnownExploitedItemDto> Items);

// one package of a known exploited vulnerability
public sealed record HomeKnownExploitedPackageDto(
    string PackageKey,
    string PackageName,
    IReadOnlyList<string> InstalledVersions,
    string? FixedVersion,
    int SeverityId,
    int Images,
    // the images that have it: indexes in the ImageNames of the item
    IReadOnlyList<int> ImageIndexes);

// one known exploited vulnerability id, everything: the KEV and EUVD data, its packages, and all the images and namespaces
// (sorted, not capped)
public sealed record HomeKnownExploitedDetailItemDto(
    string VulnerabilityId,
    string? Title,
    int SeverityId,
    // the earliest of the KEV addition and the EUVD exploitation moment
    DateTime? ExploitedSince,
    bool IsNewSince,
    DateOnly? KevDateAdded,
    DateOnly? KevDueDate,
    bool? KevKnownRansomwareCampaignUse,
    string? KevRequiredAction,
    string? EuvdId,
    DateTime? EuvdExploitedSince,
    double? EpssPercentile,
    IReadOnlyList<HomeKnownExploitedPackageDto> Packages,
    int Images,
    int Namespaces,
    int Workloads,
    IReadOnlyList<string> NamespaceNames,
    IReadOnlyList<string> ImageNames,
    // per image (as ImageNames), the namespaces it runs in: indexes in NamespaceNames; with the ImageIndexes of the packages,
    // that is what a page needs to filter the three lists by each other
    IReadOnlyList<IReadOnlyList<int>> ImageNamespaceIndexes,
    // per image (as ImageNames), its digests (several when the tag was pulled at different times), sorted; none for a
    // cluster scoped image
    IReadOnlyList<IReadOnlyList<string>> ImageDigests);

// Item is null when the id (exact, case-insensitive) is not known exploited and running now (in the namespaces asked)
public sealed record HomeKnownExploitedDetailDto(
    bool IsAvailable,
    string? UnavailableReason,
    string VulnerabilityId,
    DateTime Since,
    string? Note,
    HomeKnownExploitedDetailItemDto? Item);

// the "Show all" table of the new vulnerabilities, the new fixes and the known exploited: one row per (vulnerability id,
// package, image), denormalized (what the widgets show of the id and of the package next to the image)
// the image is as the table of the images knows it (one digest); NamespaceNames: where it runs (empty for a cluster scoped
// image); InstalledVersions: the versions of the package in this image; the dates and the known exploited data are null when
// the widget does not have them or they are unknown
public sealed record HomeVulnerabilityRowDto(
    string VulnerabilityId,
    string? Title,
    int SeverityId,
    bool IsKnownExploited,
    double? EpssPercentile,
    string PackageName,
    IReadOnlyList<string> InstalledVersions,
    string? FixedVersion,
    DateTime? FirstSeenAt,
    DateTime? FixSince,
    DateTime? FixAppearedAt,
    // known exploited since (KEV addition or EUVD exploitation moment)
    DateTime? ExploitedSince,
    DateOnly? KevDateAdded,
    string ImageRegistry,
    // repo:tag
    string ImageName,
    // empty for a cluster scoped image
    string ImageDigest,
    IReadOnlyList<string> NamespaceNames);

public sealed record HomeVulnerabilityRowsDto(
    bool IsAvailable,
    string? UnavailableReason,
    DateTime Since,
    // by severity, vulnerability id, package and image; not capped
    IReadOnlyList<HomeVulnerabilityRowDto> Items);
// one image (one digest) running on an OS cycle; the digest is empty for a cluster scoped image
public sealed record HomeBaseOsImageDto(
    string ImageNameAndTag,
    string ImageDigest,
    string ImageRegistry);

// one OS cycle (family + cycle, e.g. alpine 3.19 for the 3.19.0 and 3.19.1 images) with its end of life status
// Version is the cycle; for an OS without end of life data it is the version as Trivy reports it
// ImageDetails and NamespaceNames: sorted and capped by the limit query param (the counts are not)
public sealed record HomeBaseOsItemDto(
    string Family,
    string Version,
    // Pending, Ok, NotApplicable, Error (see EolStatus)
    string Status,
    string? NotApplicableReason,
    string? ProductLabel,
    string? Cycle,
    bool? IsEol,
    DateOnly? EolFrom,
    bool? IsEoas,
    DateOnly? EoasFrom,
    string? LatestVersion,
    int Images,
    int Namespaces,
    int Workloads,
    IReadOnlyList<HomeBaseOsImageDto> ImageDetails,
    IReadOnlyList<string> NamespaceNames);

public sealed record HomeBaseOsDto(
    bool IsAvailable,
    string? UnavailableReason,
    IReadOnlyList<HomeBaseOsItemDto> Items);

// one row per running image and namespace, denormalized (OS family, OS cycle and its end of life date next to the image)
// OsVersion is the version as Trivy reports it (e.g. 3.19.1); OsEolFrom comes from its end of life cycle (3.19)
// NamespaceName is null for a cluster scoped image; OsEolFrom is null when unknown; not sorted
public sealed record HomeBaseOsImageRowDto(
    string OsName,
    string OsVersion,
    DateOnly? OsEolFrom,
    DateOnly? OsEoasFrom,
    string? NamespaceName,
    string ImageRegistry,
    string ImageName,
    string ImageTag,
    // empty for a cluster scoped image
    string ImageDigest);

public sealed record HomeBaseOsImagesDto(
    bool IsAvailable,
    string? UnavailableReason,
    IReadOnlyList<HomeBaseOsImageRowDto> Items);

// failing checks grouped by check id; Resources = distinct reports (one per resource)
// Evaluated = the reports of the same family (in the scope) whose resource kind is in a bin of a failing one: trivy keeps
// only the failing checks, so the resources a check evaluated are told by their kind; all the workload kinds (Pod,
// ReplicaSet, Job...) are one bin, Role and ClusterRole one, RoleBinding and ClusterRoleBinding one, any other kind its own
public sealed record HomeFailingCheckDto(
    // ConfigAudit, RbacAssessment, InfraAssessment
    string Family,
    string CheckId,
    string Title,
    string Category,
    int SeverityId,
    int Resources,
    int Evaluated,
    int Namespaces,
    bool HasClusterScopedResources);

public sealed record HomeFailingChecksDto(
    bool IsAvailable,
    string? UnavailableReason,
    int TotalChecks,
    IReadOnlyList<HomeFailingCheckDto> Items);

// one failing check (a family and an id, exact), everything: the description, the remediation and one row per failing
// resource (sorted, not capped); the rows are the ones of "where is... check"
public sealed record HomeFailingCheckDetailItemDto(
    string Family,
    string CheckId,
    string Title,
    int SeverityId,
    string Category,
    string Description,
    string Remediation,
    int Resources,
    int Evaluated,
    int Namespaces,
    bool HasClusterScopedResources,
    // the namespaces with a failing resource, the most failing first (the cluster scoped ones, null, last)
    IReadOnlyList<HomeFailingCheckNamespaceDto> ByNamespace,
    // by namespace (cluster scoped ones last), resource kind, resource name
    IReadOnlyList<HomeWhereIsCheckResourceDto> Rows);

// the failing and the evaluated resources of a check in one namespace (null = the cluster scoped ones); Evaluated as in
// HomeFailingCheckDto, within the namespace
public sealed record HomeFailingCheckNamespaceDto(string? NamespaceName, int Resources, int Evaluated);

// Item is null when the check (exact) does not fail now (in the namespaces asked)
public sealed record HomeFailingCheckDetailDto(
    bool IsAvailable,
    string? UnavailableReason,
    string Family,
    string CheckId,
    string? Note,
    HomeFailingCheckDetailItemDto? Item);

// running images by the moment their digest was first seen by the history (based on history)
public sealed record HomeOldestImageDto(
    string Digest,
    string Registry,
    string Repository,
    string Tag,
    DateTime FirstSeenAt,
    int Workloads,
    int Namespaces,
    IReadOnlyList<string> NamespaceNames,
    // the base OS of the image, as the report says; null when it has none
    string? OsFamily,
    string? OsName,
    // null when unknown
    bool? IsOsEndOfLife,
    // the next three count distinct vulnerability ids of the requested severities, over the whole image (not only the
    // requested namespaces)
    int VulnerabilityIds,
    // with a fix for at least one package of the image
    int FixableVulnerabilityIds,
    int KnownExploitedVulnerabilityIds,
    // the highest severity among those ids; null when the image has none
    int? HighestSeverityId);

public sealed record HomeOldestImagesDto(
    bool IsAvailable,
    string? UnavailableReason,
    DateTime? HistoryStartedAt,
    IReadOnlyList<HomeOldestImageDto> Items);

// distinct vulnerability ids of one severity with a published fix (a fixed version is listed) in the whole image; it
// does not say that the newer tag carries the fix
public sealed record HomeImageUpdateSeverityCountDto(int SeverityId, int VulnerabilityIds);

// one running image: one tag of one digest (the image updates subject), in the requested namespaces
// Status / ExclusionReason / TagState / NewerTagState: the names of ImageUpdateStatus, ImageExclusionReason,
// TagDigestState and NewerTagState; FixPublished: the requested severities only, most severe first, zeros left out
// Workloads / Namespaces / NamespaceNames: the reach of the digest in the requested namespaces (as for the other image
// widgets: two tags of one digest show the same reach)
// AwaitingRescan: rebuilt upstream, but a later build of the tag already runs here and the reports of this digest are
// older than it (see ImageUpdateInfoDto; "running" is cluster wide)
public sealed record HomeImageUpdateItemDto(
    string Registry,
    string Repository,
    string Tag,
    string Digest,
    string Status,
    string? ExclusionReason,
    string TagState,
    string? UpstreamDigest,
    string NewerTagState,
    string? NewerPatch,
    string? NewerMinor,
    string? NewerMajor,
    DateTime? CheckedAt,
    IReadOnlyList<HomeImageUpdateSeverityCountDto> FixPublished,
    int Workloads,
    int Namespaces,
    IReadOnlyList<string> NamespaceNames,
    bool AwaitingRescan);

// the images (tags of digests) of the current context in the requested namespaces, with their image update results
// the counts are over all of them; Items: the ones with a newer patch, minor or major tag or rebuilt upstream, most published
// fixes first (by severity), then most workloads, then by name; capped by limit (the counts are not)
// - WithNewerPatch: a newer patch tag; WithNewerPatchAndFix: of them, the ones with a published fix of the requested
//   severities; WithNewerMinor: a newer minor tag; RebuiltUpstream: the tag points to another digest now (the ones
//   awaiting a rescan not counted: whether they still run is not known yet)
// - Total = Checked + NotChecked (excluded: floating tag, digest only, registry lists) + Failed + Pending
public sealed record HomeImageUpdatesDto(
    bool IsAvailable,
    string? UnavailableReason,
    int WithNewerPatch,
    int WithNewerPatchAndFix,
    int WithNewerMinor,
    int RebuiltUpstream,
    int Total,
    int Checked,
    int NotChecked,
    int Failed,
    int Pending,
    IReadOnlyList<HomeImageUpdateItemDto> Items);

// one tag alias over time (a runway lane), with all its known builds (oldest first, as far as retention keeps them)
// - DriftsInRange / LastDriftAt: its drifts first seen in the range (from From) / its latest drift (any time)
// - UpstreamAhead / UpstreamDigest: the build the registry saw last does not run here (a rebuild not picked up)
// - MixedRunning: 2+ of its builds run now (the ones awaiting a rescan not counted)
// - AwaitingRescan: one of its builds awaits a rescan
// - Workloads / Namespaces / NamespaceNames: the reach of its running digests in the requested namespaces
public sealed record HomeTagDriftLaneDto(
    string Registry,
    string Repository,
    string Tag,
    bool IsFloating,
    int DriftsInRange,
    DateTime? LastDriftAt,
    bool UpstreamAhead,
    string? UpstreamDigest,
    bool MixedRunning,
    bool AwaitingRescan,
    IReadOnlyList<TagBuildDto> Builds,
    int Workloads,
    int Namespaces,
    IReadOnlyList<string> NamespaceNames);

// the drifts of one UTC day (the drift events first seen that day, in the requested namespaces)
public sealed record HomeTagDriftDayDto(
    DateOnly Day,
    int Drifts,
    int FloatingDrifts,
    int FoundByRegistry);

// the tags running in the requested namespaces with a drift in the range, or upstream ahead, or mixed, or awaiting a
// rescan (current states); mixed first, then upstream ahead, then awaiting a rescan, then the latest drift first; not
// limited (one item per tag)
// - From: the first day of the range, the later of the recording start and today minus the digest lifetimes retention
//   (before it the inactive digests are removed, so drifts there cannot be known); the range ends today
// - Days: the days with a drift (the others are 0)
// - Drifts / FloatingDrifts / FoundByRegistry: the drift events in the range (a build new to its tag), the ones of a
//   floating tag, the ones the registry saw before the cluster
// - RecordingStartedAt: the earliest digest first seen in the cluster
public sealed record HomeTagDriftDto(
    bool IsAvailable,
    string? UnavailableReason,
    DateOnly From,
    IReadOnlyList<HomeTagDriftDayDto> Days,
    int Lanes,
    int Drifts,
    int FloatingDrifts,
    int FoundByRegistry,
    int UpstreamAhead,
    int MixedRunning,
    int AwaitingRescan,
    DateTime? RecordingStartedAt,
    IReadOnlyList<HomeTagDriftLaneDto> Items);

// secrets of one type (the title of the rule that matched, e.g. "AWS Access Key ID") with the severity of the rule
public sealed record HomeExposedSecretTypeCountDto(string Type, int SeverityId, int Count);

// one running image (one digest) with exposed secrets; the secret values and files are never sent, only counts
// ByType: most severe first, then most secrets, then by name
public sealed record HomeExposedSecretImageDto(
    string Digest,
    string Registry,
    string Repository,
    string Tag,
    int SecretCount,
    // the highest severity of its secrets
    int SeverityId,
    int Workloads,
    int Namespaces,
    IReadOnlyList<string> NamespaceNames,
    IReadOnlyList<HomeExposedSecretTypeCountDto> ByType);

// running images with exposed secrets, the worst first
// ImagesScanned / LastScanAt: what the exposed secret reports cover (to tell "no secrets" from "no data"), in the
// namespaces asked; TotalSecrets / TotalImages are not capped by the limit (Items is)
public sealed record HomeExposedSecretsDto(
    bool IsAvailable,
    string? UnavailableReason,
    int ImagesScanned,
    DateTime? LastScanAt,
    int TotalSecrets,
    int TotalImages,
    IReadOnlyList<HomeExposedSecretImageDto> Items);

// active vulnerabilities grouped by package (PackageKey, i.e. purl without version)
public sealed record HomePackageHotspotDto(
    string PackageKey,
    string PackageName,
    int VulnerabilityIds,
    int FixableVulnerabilityIds,
    int Images,
    int Namespaces);

public sealed record HomePackageHotspotsDto(
    bool IsAvailable,
    string? UnavailableReason,
    IReadOnlyList<HomePackageHotspotDto> Items);

// per vulnerability id with an EPSS score: reach against the EPSS percentile
public sealed record HomeReachEpssItemDto(
    string VulnerabilityId,
    int SeverityId,
    double EpssPercentile,
    bool IsKnownExploited,
    int Images,
    int Namespaces);

public sealed record HomeReachEpssDto(
    bool IsAvailable,
    string? UnavailableReason,
    IReadOnlyList<HomeReachEpssItemDto> Items);

// data health
public sealed record HomeWatcherIssueDto(
    string KubernetesObjectType,
    string? NamespaceName,
    string Status,
    string MitigationMessage);

public sealed record HomeReportFreshnessDto(
    // the report kind, e.g. VulnerabilityReport
    string Kind,
    int Count,
    DateTime? OldestScanAt,
    DateTime? NewestScanAt);

public sealed record HomeSourceStatusDto(
    // KEV, EPSS, EUVD, EOL
    string Source,
    bool IsEnabled,
    // the newest fetch seen in the entries (feed level status is not kept)
    DateTime? LastFetchedAt,
    int ErrorCount);

// a background (timed) job, as it last reported (in memory: after a restart every job is NotRun until its first run)
// - State: NotRun, Running, Ok, Failed, Skipped (switched off by its options; not a failure)
// - the jobs of a group (e.g. the details housekeeping of every report family) are one row: Members says how many, the
//   state is the worst one, the times are the latest ones (LastSuccessAt: the oldest of the members, null when one has never
//   succeeded), NextRunAt the earliest
// - Summary: what the last run did ("12 removed", "1,234 CVEs") or why it was skipped; LastError the message of the last
//   failed run
public sealed record HomeJobStatusDto(
    string Name,
    string State,
    int Members,
    int IntervalSeconds,
    DateTime? LastStartedAt,
    DateTime? LastFinishedAt,
    DateTime? LastSuccessAt,
    DateTime? NextRunAt,
    string? Summary,
    string? LastError,
    int ConsecutiveFailures);

public sealed record HomeDataHealthDto(
    int WatchersTotal,
    int WatchersOk,
    IReadOnlyList<HomeWatcherIssueDto> WatcherIssues,
    IReadOnlyList<HomeReportFreshnessDto> Reports,
    IReadOnlyList<HomeSourceStatusDto> Sources,
    IReadOnlyList<HomeJobStatusDto> Jobs,
    bool IsVrHistoryEnabled,
    DateTime? HistoryStartedAt,
    DateTime? FixTrackingStartedAt,
    DateTime GeneratedAt);
// compliance: one row per cluster compliance report (CIS, NSA, PSS...)
// PassCount / FailCount: the controls that pass / fail, as the report summary counts them; PassPercent = pass / (pass +
// fail) * 100, null when the report has no controls
public sealed record HomeComplianceReportDto(
    string Uid,
    // the resource name, e.g. nsa
    string Name,
    string Title,
    string Version,
    int PassCount,
    int FailCount,
    double? PassPercent,
    DateTime LastScanAt);

// the reports sorted by name
public sealed record HomeComplianceDto(
    bool IsAvailable,
    string? UnavailableReason,
    IReadOnlyList<HomeComplianceReportDto> Items);

// a control that fails, TotalFail = the failing checks of the control as the report counts them
public sealed record HomeComplianceControlDto(
    string ControlId,
    string Name,
    int SeverityId,
    int TotalFail);

// the worst failing controls of one report: the most failing checks first, then the most severe, then by control id;
// only controls with failing checks; Items is capped by the limit, TotalFailingControls is not
// IsAvailable is false when the report (ReportUid) is not found
public sealed record HomeComplianceWorstControlsDto(
    bool IsAvailable,
    string? UnavailableReason,
    string ReportUid,
    string Title,
    string Version,
    int TotalFailingControls,
    IReadOnlyList<HomeComplianceControlDto> Items);
