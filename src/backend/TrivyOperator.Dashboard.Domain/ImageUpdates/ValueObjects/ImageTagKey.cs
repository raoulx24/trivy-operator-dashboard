using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

// (registry, repository, tag), normalized; the key of a tag digest fetch (check A) and of the newer tags (check B)
public readonly record struct ImageTagKey(ImageRepositoryKey Repository, ImageTag Tag)
{
    public override string ToString() => $"{Repository}:{Tag.Value}";
}
