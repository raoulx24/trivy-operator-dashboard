using Microsoft.Extensions.Options;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Services;

// 1. RepositoryMappings: the most specific entry whose Source matches the repository gives the registry and the
//    repository actually queried (RepositoryMappingOptions); a mapped repository is not mapped again
// 2. otherwise RegistryMappings: exact source registry (case insensitive; index.docker.io is read as docker.io) ->
//    "host[/prefix]"; an empty or unusable target means no mapping
// the Docker Hub registry is served by registry-1.docker.io
// the mappings are read on every call, so reloads apply; the repository mappings are parsed again (and an unusable
// entry is logged, once) only when the options change
public sealed class RegistryEndpointResolver(
    IOptionsMonitor<ImageUpdatesOptions> options,
    ILogger<RegistryEndpointResolver> logger
) : IRegistryEndpointResolver
{
    private const string DockerHubApiHost = "registry-1.docker.io";

    private ParsedMappings? parsed;

    public string MappingsFingerprint => GetParsed().Fingerprint;

    public RegistryEndpoint Resolve(ImageRepositoryKey repository)
    {
        foreach (RepositoryMappingPattern pattern in GetParsed().Patterns)
        {
            if (pattern.TryMap(repository, out string? mappedRegistry, out string? mappedPath))
            {
                return new RegistryEndpoint(mappedRegistry, ApiHostOf(mappedRegistry), mappedPath, true);
            }
        }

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

        return new RegistryEndpoint(registry, ApiHostOf(registry), repositoryPath);
    }

    private static string ApiHostOf(string registry) =>
        registry == ImageReference.DefaultRegistry ? DockerHubApiHost : registry;

    // parsed once per options instance (a reload gives a new one); the most specific patterns first
    private ParsedMappings GetParsed()
    {
        ImageUpdatesOptions current = options.CurrentValue;
        ParsedMappings? cached = Volatile.Read(ref parsed);

        if (cached is not null && ReferenceEquals(cached.Options, current))
        {
            return cached;
        }

        List<RepositoryMappingPattern> patterns = [];

        foreach ((string name, RepositoryMappingOptions entry) in current.RepositoryMappings)
        {
            if (entry is null || (string.IsNullOrWhiteSpace(entry.Source) && string.IsNullOrWhiteSpace(entry.Target)))
            {
                // an entry emptied by an override (e.g. a mounted file turning a default off)
                continue;
            }

            if (RepositoryMappingPattern.TryParse(
                    name,
                    entry,
                    out RepositoryMappingPattern? pattern,
                    out string? error
                ))
            {
                patterns.Add(pattern);
            }
            else if (cached is null || !cached.Errors.Contains(name))
            {
                logger.LogWarning("Image updates - the repository mapping {name} is ignored: {error}", name, error);
            }
        }

        ParsedMappings result = new(
            current,
            [
                .. patterns.OrderByDescending(static x => x.Specificity)
                    .ThenBy(static x => x.Name, StringComparer.Ordinal),
            ],
            BuildFingerprint(current),
            new HashSet<string>(
                current.RepositoryMappings.Keys.Where(name => patterns.All(x => x.Name != name)),
                StringComparer.OrdinalIgnoreCase
            )
        );

        if (cached is null || cached.Fingerprint != result.Fingerprint)
        {
            foreach (RepositoryMappingPattern pattern in result.Patterns)
            {
                logger.LogInformation("Image updates - repository mapping {mapping}", pattern);
            }
        }

        Volatile.Write(ref parsed, result);

        return result;
    }

    // the content of both mapping sections, in a stable order
    private static string BuildFingerprint(ImageUpdatesOptions current)
    {
        StringBuilder builder = new();

        foreach ((string source, string target) in current.RegistryMappings.OrderBy(
                     static x => x.Key,
                     StringComparer.OrdinalIgnoreCase
                 ))
        {
            builder.Append("r|")
                .Append(source.Trim().ToLowerInvariant())
                .Append('|')
                .Append(target.Trim().ToLowerInvariant())
                .Append('\n');
        }

        foreach ((string name, RepositoryMappingOptions entry) in current.RepositoryMappings.OrderBy(
                     static x => x.Key,
                     StringComparer.OrdinalIgnoreCase
                 ))
        {
            builder.Append("p|")
                .Append(name.ToLowerInvariant())
                .Append('|')
                .Append((entry?.Source ?? string.Empty).Trim().ToLowerInvariant())
                .Append('|')
                .Append((entry?.Target ?? string.Empty).Trim().ToLowerInvariant())
                .Append('\n');
        }

        return builder.ToString();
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

            target = normalizedTarget == ImageReference.DefaultRegistryAlias ? ImageReference.DefaultRegistry
                : normalizedTarget;

            return true;
        }

        return false;
    }

    private sealed record ParsedMappings(
        ImageUpdatesOptions Options,
        IReadOnlyList<RepositoryMappingPattern> Patterns,
        string Fingerprint,
        IReadOnlySet<string> Errors
    );
}
