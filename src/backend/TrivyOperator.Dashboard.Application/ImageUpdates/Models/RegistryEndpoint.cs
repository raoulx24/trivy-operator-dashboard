namespace TrivyOperator.Dashboard.Application.ImageUpdates.Models;

// where a repository is actually queried, after RepositoryMappings and RegistryMappings
// - Registry: the logical target registry (docker.io, or the mapped host); the credentials are matched on it
// - ApiHost: the host the requests go to (docker.io -> registry-1.docker.io, otherwise Registry)
// - RepositoryPath: the mapped repository, or the mapping's path prefix (if any) + the repository
// - IsRepositoryMapped: a RepositoryMappings entry matched (the registry lists then apply to Registry)
public readonly record struct RegistryEndpoint(
    string Registry,
    string ApiHost,
    string RepositoryPath,
    bool IsRepositoryMapped = false
)
{
    public override string ToString() => $"{Registry}/{RepositoryPath}";
}
