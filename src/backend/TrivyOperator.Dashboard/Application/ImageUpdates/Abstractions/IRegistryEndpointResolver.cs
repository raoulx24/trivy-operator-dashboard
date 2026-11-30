using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;

// applies the (reloadable) RegistryMappings and the Docker Hub API host to a repository
public interface IRegistryEndpointResolver
{
    RegistryEndpoint Resolve(ImageRepositoryKey repository);
}
