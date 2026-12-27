using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

// a list of registry patterns, parsed from a comma delimited option
// a pattern is exact (myregistry.io) or has a leading wildcard (*.azurecr.io, matches subdomains only); without a port
// it matches every port. Compared to the normalized registry of an image (docker.io for Docker Hub, see ImageReference)
// anything else (a scheme, a path, a wildcard elsewhere) is an error: it would match nothing, and a deny list that
// denies nothing must not go unnoticed
public sealed partial class RegistryPatternList
{
    private const string HttpsPort = "443";
    private const string WildcardPrefix = "*.";

    private readonly Pattern[] patterns;

    private RegistryPatternList(Pattern[] patterns)
    {
        this.patterns = patterns;
    }

    public bool IsEmpty => patterns.Length == 0;

    // throws FormatException for an invalid pattern
    public static RegistryPatternList Parse(string? value) =>
        TryParse(value, out RegistryPatternList? list, out string? error) ? list : throw new FormatException(error);

    public static bool TryParse(
        string? value,
        [NotNullWhen(true)] out RegistryPatternList? list,
        [NotNullWhen(false)] out string? error
    )
    {
        list = null;
        List<Pattern> patterns = [];

        foreach (string part in (value ?? string.Empty).Split(
                     ',',
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                 ))
        {
            string pattern = part.ToLowerInvariant();

            if (!PatternRegex().IsMatch(pattern))
            {
                error = $"'{part}' is not a registry pattern (host[:port] or *.host[:port], no scheme and no path)";
                return false;
            }

            if (!pattern.StartsWith(WildcardPrefix, StringComparison.Ordinal))
            {
                (string exactHost, string? exactPort) = Split(ImageReference.NormalizeRegistry(pattern));
                patterns.Add(new Pattern(exactHost, exactPort, false));
                continue;
            }

            (string host, string? port) = Split(pattern[WildcardPrefix.Length..]);
            Pattern wildcard = new(host, port, true);
            patterns.Add(wildcard);

            // *.docker.io stands for registry-1.docker.io too, which is read as docker.io
            if (ImageReference.DockerHubAliases.Any(x => wildcard.Matches(x, HttpsPort)))
            {
                patterns.Add(new Pattern(ImageReference.DefaultRegistry, null, false));
            }
        }

        list = new RegistryPatternList([.. patterns,]);
        error = null;
        return true;
    }

    public bool Matches(ImageRegistry registry)
    {
        (string host, string? port) = Split(ImageReference.NormalizeRegistry(registry.Value));

        return patterns.Any(x => x.Matches(host, port));
    }

    private static (string Host, string? Port) Split(string registry)
    {
        string[] parts = registry.Split(':', 2);

        return (parts[0], parts.Length == 2 ? parts[1] : null);
    }

    // host or IP, optional leading wildcard, optional port
    [GeneratedRegex(
        @"^(?:\*\.)?[a-z0-9](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)*(?::[0-9]{1,5})?$"
    )]
    private static partial Regex PatternRegex();

    private sealed record Pattern(string Host, string? Port, bool IsWildcard)
    {
        public bool Matches(string host, string? port) =>
            (Port is null || Port == port) &&
            (IsWildcard ? host.EndsWith($".{Host}", StringComparison.Ordinal) : host == Host);
    }
}
