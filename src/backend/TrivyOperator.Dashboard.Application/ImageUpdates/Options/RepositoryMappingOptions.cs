namespace TrivyOperator.Dashboard.Application.ImageUpdates.Options;

// one entry of ImageUpdates:RepositoryMappings: the repositories of Source are queried at Target (a mirror, a pull
// through cache or a vendor registry whose images are also on another registry, with the same digests)
// - Source: "registry/path"; each path segment is literal or * (exactly one segment); a last ** matches the rest (one
//   or more segments). The registry is literal (index.docker.io and registry-1.docker.io are docker.io; a single Docker Hub name gets library/)
// - Target: "registry/path"; {1}, {2}... are the wildcards of Source, in order
// e.g. docker.elastic.co/*/* -> docker.io/elastic/{2}; myacr.azurecr.io/rabbitmq -> docker.io/library/rabbitmq
public class RepositoryMappingOptions
{
    public string Source { get; init; } = string.Empty;
    public string Target { get; init; } = string.Empty;
}
