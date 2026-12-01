namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

// a list of registry patterns, parsed from a comma delimited option
// a pattern is exact (myregistry.io, also with a port) or has a leading wildcard (*.azurecr.io, matches subdomains
// only); compared to the normalized registry of an image (docker.io for Docker Hub, see ImageReference)
public sealed class RegistryPatternList
{
    private readonly string[] patterns;

    private RegistryPatternList(string[] patterns)
    {
        this.patterns = patterns;
    }

    public bool IsEmpty => patterns.Length == 0;

    public static RegistryPatternList Parse(string? value)
        => new(
            string.IsNullOrWhiteSpace(value)
                ? []
                : [.. value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                      .Select(NormalizePattern),]);

    public bool Matches(ImageRegistry registry) => patterns.Any(x => Matches(x, registry.Value));

    // exact patterns match the registry with or without its port; wildcards match the host only
    private static bool Matches(string pattern, string registry)
    {
        string host = registry.Split(':', 2)[0];

        return pattern.StartsWith("*.", StringComparison.Ordinal)
            ? host.EndsWith(pattern[1..], StringComparison.Ordinal)
            : pattern == registry || pattern == host;
    }

    private static string NormalizePattern(string pattern)
    {
        string normalized = pattern.ToLowerInvariant();

        return normalized == ImageReference.DefaultRegistryAlias ? ImageReference.DefaultRegistry : normalized;
    }
}
