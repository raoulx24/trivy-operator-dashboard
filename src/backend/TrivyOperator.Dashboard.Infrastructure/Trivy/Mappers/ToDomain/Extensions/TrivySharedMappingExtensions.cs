using k8s;
using k8s.Models;
using TrivyOperator.Dashboard.Domain.Kubernetes.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.Entities.Abstracts;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.Kubernetes.Mappers.Extensions;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.Abstracts;
using TrivyOperator.Dashboard.Infrastructure.Trivy.Schema.ReportSchemas.Shared;

namespace TrivyOperator.Dashboard.Infrastructure.Trivy.Mappers.ToDomain.Extensions;

public static class TrivySharedMappingExtensions
{
    public static Uid ToUidKey(this IKubernetesObject<V1ObjectMeta> cr) => (cr.Metadata ??= new V1ObjectMeta()).ToUid();

    public static Digest ToDigestKey(this IHasArtifact cr) =>
        cr.Artifact.ToDigest(cr.Artifact.ToImageMeta(cr.Registry));

    public static ReportMetadata ToReportMetadata(this V1ObjectMeta metadata) => new(
        new ResourceName(metadata.Name),
        new NamespaceName(metadata.NamespaceProperty),
        new Timestamp(metadata.CreationTimestamp ?? DateTime.MinValue),
        metadata.ToUid(),
        metadata.ToOwnerReferences()
    );

    public static ContainerName ToContainerName(this V1ObjectMeta metadata)
    {
        IDictionary<string, string>? labels = metadata.Labels;

        return new ContainerName(Get("trivy-operator.container.name"));

        string Get(string key)
        {
            return labels != null && labels.TryGetValue(key, out string? v) ? v : string.Empty;
        }
    }

    public static ImageMeta ToImageMeta(this ArtifactCr artifact, RegistryCr? registry) => new(
        new ImageRegistry(registry?.Server),
        new ImageRepository(artifact.Repository),
        new ImageTag(artifact.Tag)
    );

    // the digest is optional in the CRDs; without it, the image gets a stand-in id
    public static Digest ToDigest(this ArtifactCr artifact, ImageMeta imageMeta)
    {
        Digest digest = new(artifact.Digest);

        return digest.IsValid ? digest : Digest.StandInFor(imageMeta);
    }

    public static Scanner ToScanner(this ScannerCr? scanner) => new(
        new ScannerName(scanner?.Name),
        new ScannerVendor(scanner?.Vendor),
        new ScannerVersion(scanner?.Version)
    );

    internal static SeverityCounters ToSeverityCounters(this SummaryCr? cr) => new(
        cr?.CriticalCount ?? 0,
        cr?.HighCount ?? 0,
        cr?.MediumCount ?? 0,
        cr?.LowCount ?? 0,
        cr?.UnknownCount ?? 0,
        cr?.NoneCount ?? 0
    );

    public static Timestamp ResolveTimestamp(params string?[] values)
    {
        foreach (string? value in values)
        {
            if (DateTime.TryParse(value, out DateTime timestamp))
            {
                return new Timestamp(timestamp);
            }
        }

        throw new InvalidOperationException("None of the provided timestamps could be parsed.");
    }

    public static Timestamp ResolveTimestamp(params DateTime?[] values)
    {
        foreach (DateTime? value in values)
        {
            if (value is { } timestamp)
            {
                return new Timestamp(timestamp);
            }
        }

        throw new InvalidOperationException("None of the provided timestamps were set.");
    }

    // DateTime.MinValue is how a missing date is read (an empty text in the report) and stored
    internal static Timestamp? ToOptionalTimestamp(this DateTime value) =>
        value == DateTime.MinValue ? null : new Timestamp(value);

    internal static Timestamp? ToOptionalTimestamp(this DateTime? value) => value?.ToOptionalTimestamp();

    public static bool IsOtherNewer<TSelf, TId>(ITrivyReport<TSelf, TId>? other, Timestamp currentLastSeen)
        where TSelf : ITrivyReport<TSelf, TId> => other?.LastSeenAt > currentLastSeen;

    private static IReadOnlyList<OwnerReference> ToOwnerReferences(this V1ObjectMeta metadata)
    {
        if (metadata.OwnerReferences is null)
        {
            return [];
        }

        return
        [
            .. metadata.OwnerReferences.Select(x => new OwnerReference(
                    x.ToUid(),
                    new Kind(x.Kind),
                    new ResourceName(x.Name)
                )
            ),
        ];
    }
}
