using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;

// applies the (reloadable) RepositoryMappings, RegistryMappings and the Docker Hub API host to a repository
public interface IRegistryEndpointResolver
{
    // changes when the mappings change (their content, not any reload): the registry data fetched before came from
    // other endpoints
    string MappingsFingerprint { get; }

    RegistryEndpoint Resolve(ImageRepositoryKey repository);
}
