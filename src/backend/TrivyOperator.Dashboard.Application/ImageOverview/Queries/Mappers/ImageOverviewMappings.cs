using TrivyOperator.Dashboard.Application.CveEnrichment.Queries.Models;
using TrivyOperator.Dashboard.Application.EndOfLife.Queries.Models;
using TrivyOperator.Dashboard.Application.History.Queries.History.Models;
using TrivyOperator.Dashboard.Application.ImageOverview.Queries.Models;
using TrivyOperator.Dashboard.Domain.History.VulnerabilityReportsHistory.Entities;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities;
using TrivyOperator.Dashboard.Domain.Trivy.Entities.Abstracts;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Application.ImageOverview.Queries.Mappers;

public static class ImageOverviewMappings
{
    public static ImageSeveritiesDto ToImageSeveritiesDto(this SeverityCounters counters) =>
        new()
        {
            Critical = counters.CriticalCount,
            High = counters.HighCount,
            Medium = counters.MediumCount,
            Low = counters.LowCount,
            Unknown = counters.UnknownCount,
        };

    // cveInfoById: by upper case CVE id; null when the CVE enrichment is disabled
    public static ImageVulnerabilityReportDto ToImageVulnerabilityReportDto(
        this VulnerabilityReport report,
        IReadOnlyDictionary<string, CveInfoDto>? cveInfoById
    ) =>
        new()
        {
            Total = new SeverityCounters(report.Vulnerabilities.Select(static x => x.Severity)).ToImageSeveritiesDto(),
            Fixable = new SeverityCounters(
                report.Vulnerabilities.Where(static x => x.FixedVersion is { IsValid: true, })
                    .Select(static x => x.Severity)
            ).ToImageSeveritiesDto(),
            KnownExploited = cveInfoById is null ? null
                : report.Vulnerabilities.Count(x => IsKnownExploited(cveInfoById.GetValueOrDefault(x.Id.Value))),
        };

    // the full report (its components): the counts are of the decoded components, so they add up
    public static ImageSbomReportDto ToImageSbomReportDto(this SbomReport report)
    {
        IReadOnlyList<Component> components = report.Components;

        // the direct dependents of each component (distinct: a component listing a dependency twice counts once)
        Dictionary<ComponentId, int> usedBy = [];
        foreach (Component component in components)
        {
            foreach (ComponentId dependencyId in component.DependsOnIds.Distinct())
            {
                usedBy[dependencyId] = usedBy.GetValueOrDefault(dependencyId) + 1;
            }
        }

        Component? hub = null;
        int hubUsedBy = 0;
        foreach (Component component in components)
        {
            int count = usedBy.GetValueOrDefault(component.Id);
            if (count > hubUsedBy ||
                (count == hubUsedBy &&
                 count > 0 &&
                 hub is not null &&
                 string.CompareOrdinal(component.Name.Value, hub.Name.Value) < 0))
            {
                hub = component;
                hubUsedBy = count;
            }
        }

        return new ImageSbomReportDto
        {
            Components = components.Count,
            Ecosystems =
            [
                .. components
                    .GroupBy(static x => x.Purl is { IsValid: true, } purl && !string.IsNullOrWhiteSpace(purl.Type)
                        ? purl.Type!.ToLowerInvariant() : "none"
                    )
                    .Select(static x => new ImageSbomEcosystemDto
                        {
                            Name = x.Key,
                            Components = x.Count(),
                        }
                    )
                    .OrderByDescending(static x => x.Components)
                    .ThenBy(static x => x.Name, StringComparer.Ordinal),
            ],
            WithoutLicense = components.Count(static x => x.Licenses.Count == 0),
            MostDependedOn = hub is null ? null : new ImageSbomHubDto
            {
                Name = hub.Name.Value,
                Version = hub.Version.IsValid ? hub.Version.Value : null,
                UsedBy = hubUsedBy,
            },
        };
    }

    // eolInfos: the OS end of life infos by (family, version), normalized as EolSubject (family trimmed and lower case,
    // version trimmed); null when the end of life is disabled
    public static ImageOsDto ToImageOsDto(
        this Os os,
        IReadOnlyDictionary<(string Family, string Version), EolInfoDto>? eolInfos
    )
    {
        EolReleaseDto? release = eolInfos is not null && os.Family.IsValid && os.Name.IsValid
            ? eolInfos.GetValueOrDefault((os.Family.Value.Trim().ToLowerInvariant(), os.Name.Value.Trim()))?.Release
            : null;

        return new ImageOsDto
        {
            Family = os.Family.IsValid ? os.Family.Value : null,
            Name = os.Name.IsValid ? os.Name.Value : null,
            IsTrivyEosl = os.IsEndOfLife,
            Eol = release is null ? null : new ImageOsEolDto
            {
                EolFrom = release.EolFrom,
                EoasFrom = release.EoasFrom,
            },
        };
    }

    // one row per workload (namespace, kind, name) an occurrence of any of the reports names as owner, with the reports
    // that refer to it; the containers of a workload are one row
    public static ImageWorkloadDto[] ToImageWorkloadDtos(
        this IEnumerable<IImageReport> reports,
        IReadOnlyList<ConfigAuditReport> configAuditReports,
        string? namespaceName
    )
    {
        NamespaceName namespaceValue = new(namespaceName);

        return
        [
            .. reports
                .SelectMany(static report =>
                    report.Occurrences.Select(occurrence => (Report: report, Occurrence: occurrence))
                )
                .Where(x => namespaceName is null || x.Occurrence.Metadata.NamespaceName == namespaceValue)
                .GroupBy(static x =>
                    {
                        OwnerReference? owner = FindWorkloadOwner(x.Occurrence);

                        return (Namespace: x.Occurrence.Metadata.NamespaceName.Value, Kind: owner?.Kind.Value ?? "N/A",
                            Name: owner?.Name.Value ?? "N/A");
                    }
                )
                .Select(group =>
                    {
                        OwnerReference? owner = FindWorkloadOwner(group.First().Occurrence);

                        ConfigAuditReport? configAudit = owner is null ? null : configAuditReports.FirstOrDefault(x =>
                            x.Metadata.OwnerReferences.Any(reference => reference.Uid == owner.Value.Uid)
                        );

                        return new ImageWorkloadDto
                        {
                            NamespaceName = group.Key.Namespace,
                            Kind = group.Key.Kind,
                            Name = group.Key.Name,
                            InVulnerabilityReport = group.Any(static x => x.Report is VulnerabilityReport),
                            InExposedSecretReport = group.Any(static x => x.Report is ExposedSecretReport),
                            InSbomReport = group.Any(static x => x.Report is SbomReport),
                            ConfigAudit = configAudit is null ? null : new ImageConfigAuditDto
                            {
                                Uid = configAudit.Metadata.Uid.Value,
                                Severities = configAudit.SeverityCounters.ToImageSeveritiesDto() with
                                {
                                    Unknown = 0,
                                },
                            },
                        };
                    }
                )
                .OrderBy(static x => x.NamespaceName, StringComparer.Ordinal)
                .ThenBy(static x => x.Kind, StringComparer.Ordinal)
                .ThenBy(static x => x.Name, StringComparer.Ordinal),
        ];
    }

    // null when there are no snapshots
    public static ImageVrHistoryDto? ToImageVrHistoryDto(this IEnumerable<SnapshotIndexEntry> snapshots)
    {
        SnapshotIndexEntry[] ordered = [.. snapshots.OrderBy(static x => x.FirstSeenAt.Value),];

        if (ordered.Length == 0)
        {
            return null;
        }

        return new ImageVrHistoryDto
        {
            Latest = ordered[^1].HistoryMetadata.Current.ToImageSeveritiesDto(),

            // as the history page (indexed by severity id), without its filter
            Details =
            [
                .. ordered.Select(static x => new VulnerabilityReportsHistoryDetailDto(
                        x.FirstSeenAt.Value.ToUniversalTime(),
                        x.LastSeenAt.Value.ToUniversalTime(),
                        [.. x.HistoryMetadata.AddedCvesDeltas.GetValuesUpTo(Severities.Unknown),],
                        [.. x.HistoryMetadata.DroppedCvesDeltas.GetValuesUpTo(Severities.Unknown),]
                    )
                ),
            ],
        };
    }

    // the same rule as the home page (ActiveVulnerability.IsKnownExploited): listed by KEV (a date added) or by EUVD
    // (an exploitation moment)
    private static bool IsKnownExploited(CveInfoDto? info) =>
        info is not null &&
        (info.Kev is { Status: "Ok", DateAdded: not null, } ||
         info.Euvd is { Status: "Ok", ExploitedSince: not null, });

    private static OwnerReference? FindWorkloadOwner(ReportImageOccurrence occurrence) =>
        // TODO: find a better way than this (carried over from the dependency tree)
        occurrence.Metadata.OwnerReferences.FirstOrDefault();
}
