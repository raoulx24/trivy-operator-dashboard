using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

// (registry, repository), normalized as ImageReference does (docker.io, library/); the key of a tag list fetch
public readonly record struct ImageRepositoryKey(ImageRegistry Registry, ImageRepository Repo)
{
    public override string ToString() => $"{Registry.Value}/{Repo.Value}";
}
