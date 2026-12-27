using TrivyOperator.Dashboard.Application.Shared.Queries.Identity;
using TrivyOperator.Dashboard.Application.Shared.Queries.Mappers;
using TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Sboms;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.SecurityAssessments;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Vulnerabilities;

namespace TrivyOperator.Dashboard.Application.Trivy.Queries.Trivy.Mappers;

public static class TrivyReportMappings
{
    // one row per CVE and package (see PackageKey), with the number of times it is in the report
    // (the same package found on several targets, or in several versions, is in the report several times)
    // - the versions and the targets of the repeats are merged
    // - the score is the highest one, the severity is the most severe one
    internal static IEnumerable<VulnerabilityReportDetailDto> ToDetailDtos(
        this IEnumerable<Vulnerability> vulnerabilities
    ) => vulnerabilities.GroupBy(static x => new PackageVulnerabilityKey(x.Id, PackageKey.From(x.ScannedPackage)))
        .Select(static group => ToDetailDto([.. group,], group.Key));

    private static VulnerabilityReportDetailDto ToDetailDto(
        IReadOnlyList<Vulnerability> repeats,
        PackageVulnerabilityKey key
    )
    {
        Vulnerability first = repeats[0];

        Uid id = new(DeterministicId.Create(key.VulnerabilityId.Value, key.PackageKey.Value));

        // the compare matches on the package without its distro: two scans of an image (or of two tags of it) can be
        // on different point releases of the distro (debian-12.11 / debian-12.13), still the same finding
        Uid matchKey = new(DeterministicId.Create(key.VulnerabilityId.Value, key.PackageKey.WithoutDistro().Value));

        // a package without a purl has no usable package key (name|target): show its own purl value
        string packageUrl = first.ScannedPackage.Purl.IsValid ? key.PackageKey.Value : first.ScannedPackage.Purl.Value;

        return new VulnerabilityReportDetailDto(
            id.Value,
            matchKey.Value,
            MergeValues(repeats.Select(static x => x.FixedVersion?.Value), true),
            MergeValues(repeats.Select(static x => x.ScannedPackage.InstalledVersion.Value), true),
            first.Modified?.Value,
            packageUrl,
            first.PrimaryLink.InitialValue,
            first.Published?.Value,
            first.ScannedPackage.Name.Value,
            repeats.Max(static x => x.Score.Value),
            // the lowest rank is the most severe
            repeats.Min(static x => x.Severity.Rank),
            MergeValues(repeats.Select(static x => x.ScannedPackage.Target.Value), false),
            first.Title.Value,
            first.Id.Value,
            repeats.Count
        );
    }

    // distinct and ordered, comma-joined; a value that is already a list (i.e. "8.0.8, 9.0.4") is split first
    private static string MergeValues(IEnumerable<string?> values, bool split)
    {
        IEnumerable<string> parts = split
            ? values.SelectMany(static x => (x ?? string.Empty).Split(
                    ',',
                    StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
                )
            ) : values.Select(static x => (x ?? string.Empty).Trim());

        return string.Join(
            ", ",
            parts.Where(static x => x.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
        );
    }

    internal static SbomReportDetailDto ToDto(
        this Component component,
        SeverityCounters? severityCounters,
        IReadOnlyList<ImageLayer> layers,
        bool isRoot
    )
    {
        string id = DeterministicId.Create(component.Purl?.Value ?? component.Name.Value, component.Version.Value)
            .ToString();

        // the compare matches on the package without its version (and its distro, as for the vulnerabilities): an upgraded
        // package is one row with the versions of each side, not one row per version
        PackageKey? packageKey = component.Purl is { } purl ? PackageKey.FromPurl(purl) : null;
        string matchKey = DeterministicId.Create(packageKey?.WithoutDistro().Value ?? component.Name.Value).ToString();

        return new SbomReportDetailDto(
            id,
            matchKey,
            component.Name.Value,
            component.Purl?.Value ?? string.Empty,
            component.Version.Value,
            [
                .. component.GetAllProperties(layers, isRoot)
                    .Select(static x => new SbomReportDetailPropertyDto(x.Name, x.Value)),
            ],
            component.Licenses.ToLabels(),
            severityCounters?.CriticalCount,
            severityCounters?.HighCount,
            severityCounters?.MediumCount,
            severityCounters?.LowCount,
            severityCounters?.UnknownCount,
            component.Id.ToDtoBomRef(),
            [.. component.DependsOnIds.Select(ToDtoBomRef),]
        );
    }

    // Re-expands the layer table into Trivy's original properties: the root gets one DiffID per image layer,
    // a component gets the LayerDiffID/LayerDigest of its layer.
    internal static IEnumerable<ComponentProperty> GetAllProperties(
        this Component component,
        IReadOnlyList<ImageLayer> layers,
        bool isRoot
    )
    {
        if (isRoot)
        {
            foreach (ImageLayer layer in layers)
            {
                yield return new ComponentProperty(LayerPropertyNames.DiffId, layer.DiffId.Value);
            }
        }

        if (component.LayerIndex is { } layerIndex && layerIndex >= 0 && layerIndex < layers.Count)
        {
            ImageLayer layer = layers[layerIndex];
            yield return new ComponentProperty(LayerPropertyNames.LayerDiffId, layer.DiffId.Value);

            if (layer.Digest.IsValid)
            {
                yield return new ComponentProperty(LayerPropertyNames.LayerDigest, layer.Digest.Value);
            }
        }

        foreach (ComponentProperty property in component.Properties)
        {
            yield return property;
        }
    }

    internal static string ToDtoBomRef(this ComponentId value) => Guid.TryParse(value.Value, out _) ? value.Value
        : DeterministicId.Create(value.Value).ToString();

    // one row per check, with the number of times it is in the report
    // (a check failing for several containers is in the report several times)
    internal static IEnumerable<SecurityAssessmentReportDetailDto> ToDetailDtos(this IEnumerable<Check> checks) =>
        checks.GroupBy(static x => x.CheckId).Select(static x => x.First().ToDto(x.Count()));

    private static SecurityAssessmentReportDetailDto ToDto(this Check check, int count) => new(
        check.CheckId.Value,
        $"{check.Severity.Rank}:{check.CheckId.Value}",
        check.Category.Value,
        check.CheckId.Value,
        check.Description.Value,
        check.Remediation.Value,
        check.Severity.Rank,
        check.Title.Value,
        count
    );

    internal static ResourceName GetResourceName(this ReportMetadata metadata)
    {
        IReadOnlyList<OwnerReference>? ownerReferences = metadata.OwnerReferences;

        if (ownerReferences is not null && ownerReferences.Count > 0)
        {
            return ownerReferences[0].Name;
        }

        return metadata.Name;
    }

    internal static Kind GetResourceKind(this ReportMetadata metadata)
    {
        IReadOnlyList<OwnerReference>? ownerReferences = metadata.OwnerReferences;

        if (ownerReferences is not null && ownerReferences.Count > 0)
        {
            return ownerReferences[0].Kind;
        }

        return new Kind();
    }

    internal static TrivyReportImageInfoDto ToImageInfoDto(this ReportImageOccurrence occurrence) => new(
        $"{occurrence.ImageMeta.Repo.Value}:{occurrence.ImageMeta.Tag.Value}",
        occurrence.ImageMeta.Registry.Value
    );

    internal static TrivyReportResourceInfoDto ToResourceInfoDto(this ReportImageOccurrence occurrence) => new(
        occurrence.Metadata.GetResourceName().Value,
        occurrence.Metadata.NamespaceName.Value,
        occurrence.Metadata.GetResourceKind().Value,
        occurrence.Container.Value ?? string.Empty
    );
}
