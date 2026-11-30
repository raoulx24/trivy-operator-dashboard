namespace TrivyOperator.Dashboard.Application.ImageUpdates.Models;

// where a repository is actually queried, after RegistryMappings
// - Registry: the logical target registry (docker.io, or the mapped host); the credentials are matched on it
// - ApiHost: the host the requests go to (docker.io -> registry-1.docker.io, otherwise Registry)
// - RepositoryPath: the mapping's path prefix (if any) + the repository
public readonly record struct RegistryEndpoint(string Registry, string ApiHost, string RepositoryPath)
{
    public override string ToString() => $"{Registry}/{RepositoryPath}";
}
