using TrivyOperator.Dashboard.Application.History.Queries.History.Models;

namespace TrivyOperator.Dashboard.Application.ImageOverview.Queries.Models;

// everything the image overview dialog shows for one image digest
// units: the severities are counts of Trivy findings (a vulnerability in a package is one finding)
public sealed record ImageOverviewDto
{
    public required string ImageDigest { get; init; }
    public required string ImageRegistry { get; init; }
    public required string ImageName { get; init; }
    public required string ImageTag { get; init; }

    // null: no vulnerability report (the OS comes from it)
    public ImageOsDto? Os { get; init; }

    // null: the report is missing (or its kind is disabled)
    public ImageVulnerabilityReportDto? VulnerabilityReport { get; init; }
    public ImageSeveritiesDto? ExposedSecretReport { get; init; }
    public ImageSbomReportDto? SbomReport { get; init; }

    // null: the digest lifetimes are disabled, or the digest was not seen in the cluster by them
    public ImageRunningDto? Running { get; init; }

    public required ImageWorkloadDto[] Workloads { get; init; }

    // null: the history is disabled or has no entries for the digest
    public ImageVrHistoryDto? VrHistory { get; init; }
}

// counts of Trivy findings per severity
public sealed record ImageSeveritiesDto
{
    public required int Critical { get; init; }
    public required int High { get; init; }
    public required int Medium { get; init; }
    public required int Low { get; init; }
    public required int Unknown { get; init; }
}

// the vulnerability report of the image, from its hydrated details (the severities of the stores, not the stored counters)
public sealed record ImageVulnerabilityReportDto
{
    public required ImageSeveritiesDto Total { get; init; }

    // the findings with a fixed version
    public required ImageSeveritiesDto Fixable { get; init; }

    // the findings whose CVE is listed as known exploited (KEV or EUVD); null: the CVE enrichment is disabled
    public int? KnownExploited { get; init; }
}

// the SBOM of the image, reduced to a few numbers (units: components)
// (Trivy's dependenciesCount is one entry per component, not the edges, so it is not used)
public sealed record ImageSbomReportDto
{
    public required int Components { get; init; }

    // the components per ecosystem (the type of their purl), the largest first; a component without a purl is in "none"
    public required ImageSbomEcosystemDto[] Ecosystems { get; init; }

    // the components without any license
    public required int WithoutLicense { get; init; }

    // the component the most other components depend on (directly); null: no component is depended on
    public ImageSbomHubDto? MostDependedOn { get; init; }
}

public sealed record ImageSbomEcosystemDto
{
    public required string Name { get; init; }
    public required int Components { get; init; }
}

public sealed record ImageSbomHubDto
{
    public required string Name { get; init; }
    public string? Version { get; init; }

    // the components that depend on it directly
    public required int UsedBy { get; init; }
}

// Trivy's end of service life flag and the end of life data, side by side: they may disagree, the user judges
public sealed record ImageOsDto
{
    public string? Family { get; init; }
    public string? Name { get; init; }

    // null: Trivy did not say
    public bool? IsTrivyEosl { get; init; }

    // null: the end of life is disabled, or it has no release data for this OS (yet)
    public ImageOsEolDto? Eol { get; init; }
}

public sealed record ImageOsEolDto
{
    public DateOnly? EolFrom { get; init; }
    public DateOnly? EoasFrom { get; init; }
}

public sealed record ImageRunningDto
{
    // the first moment the digest was seen in the cluster
    public required DateTime FirstSeenAt { get; init; }

    // the digest was first seen within a day of the start of the recording: it may run since before it
    public required bool IsLowerBound { get; init; }
}

// a workload referred to by the reports of the image (an occurrence of theirs names it as owner); it may not run anymore
// (e.g. an old ReplicaSet of a Deployment, scaled to 0, whose reports Trivy kept)
public sealed record ImageWorkloadDto
{
    public required string NamespaceName { get; init; }
    public required string Kind { get; init; }
    public required string Name { get; init; }

    // the reports of the image that refer to it
    public required bool InVulnerabilityReport { get; init; }
    public required bool InExposedSecretReport { get; init; }
    public required bool InSbomReport { get; init; }

    // null: the workload has no config audit report
    public ImageConfigAuditDto? ConfigAudit { get; init; }
}

public sealed record ImageConfigAuditDto
{
    public required string Uid { get; init; }

    // Unknown is always 0
    public required ImageSeveritiesDto Severities { get; init; }
}

// the vulnerability report history of the digest: its snapshots (the deltas, unfiltered), the oldest first; the counts of the
// entries, the first seen moment and the drifts are inferred from them (a drift is a snapshot that added or dropped findings;
// the first snapshot has no deltas)
public sealed record ImageVrHistoryDto
{
    // the findings of the latest snapshot
    public required ImageSeveritiesDto Latest { get; init; }

    // the same shape as the vulnerability reports history page (the mini bar chart uses it as is)
    public required VulnerabilityReportsHistoryDetailDto[] Details { get; init; }
}
