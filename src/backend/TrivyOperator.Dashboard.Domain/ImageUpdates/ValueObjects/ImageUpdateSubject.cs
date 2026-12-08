using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

// one tag of one running digest, as seen in an occurrence of a namespaced vulnerability report; the key of a result
// Tag is null for an image referenced by digest only (nothing to compare it with)
public readonly record struct ImageUpdateSubject(ImageRepositoryKey Repository, ImageTag? Tag, Digest Digest)
{
    public ImageTagKey? TagKey => Tag is { } tag ? new ImageTagKey(Repository, tag) : null;

    // normalized through ImageReference; false when the image cannot be parsed or the digest is missing
    public static bool TryFrom(ImageMeta meta, Digest digest, out ImageUpdateSubject subject)
    {
        subject = default;

        if (!digest.IsValid || !ImageReference.TryFromImageMeta(meta, digest, out ImageReference? reference, out _))
        {
            return false;
        }

        subject = new ImageUpdateSubject(
            new ImageRepositoryKey(reference.Registry, reference.Repo),
            reference.Tag.IsValid ? reference.Tag : null,
            reference.Digest
        );

        return true;
    }

    public override string ToString() =>
        Tag is { } tag ? $"{Repository}:{tag.Value}@{Digest.Value}" : $"{Repository}@{Digest.Value}";
}
