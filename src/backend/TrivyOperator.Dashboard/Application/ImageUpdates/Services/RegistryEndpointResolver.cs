using Microsoft.Extensions.Options;
using System.Diagnostics.CodeAnalysis;
using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Services;

// RegistryMappings: exact source registry (case insensitive; index.docker.io is read as docker.io) -> "host[/prefix]"
// the mappings are read on every call, so reloads apply; an empty or unusable target means no mapping
// the Docker Hub registry is served by registry-1.docker.io
public sealed class RegistryEndpointResolver(IOptionsMonitor<ImageUpdatesOptions> options) : IRegistryEndpointResolver
{
    private const string DockerHubApiHost = "registry-1.docker.io";

    public RegistryEndpoint Resolve(ImageRepositoryKey repository)
    {
        string registry = repository.Registry.Value;
        string repositoryPath = repository.Repo.Value;

        if (TryGetMapping(registry, out string? target))
        {
            int slash = target.IndexOf('/');

            if (slash < 0)
            {
                registry = target;
            }
            else
            {
                registry = target[..slash];
                repositoryPath = $"{target[(slash + 1)..].Trim('/')}/{repositoryPath}";
            }
        }

        string apiHost = registry == ImageReference.DefaultRegistry ? DockerHubApiHost : registry;

        return new RegistryEndpoint(registry, apiHost, repositoryPath);
    }

    private bool TryGetMapping(string registry, [NotNullWhen(true)] out string? target)
    {
        target = null;

        foreach ((string source, string value) in options.CurrentValue.RegistryMappings)
        {
            string normalizedSource = source.Trim().ToLowerInvariant();

            if (normalizedSource == ImageReference.DefaultRegistryAlias)
            {
                normalizedSource = ImageReference.DefaultRegistry;
            }

            if (normalizedSource != registry)
            {
                continue;
            }

            string normalizedTarget = value.Trim().TrimEnd('/').ToLowerInvariant();

            if (normalizedTarget.Length == 0 || normalizedTarget.StartsWith('/'))
            {
                return false;
            }

            target = normalizedTarget == ImageReference.DefaultRegistryAlias
                ? ImageReference.DefaultRegistry
                : normalizedTarget;

            return true;
        }

        return false;
    }
}
