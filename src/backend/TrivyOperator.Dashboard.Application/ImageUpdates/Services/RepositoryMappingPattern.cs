using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Services;

// a parsed RepositoryMappingOptions entry (see there for the syntax)
// matching: the registry exactly, then the path segment by segment (* one segment, a last ** the rest)
// the result is normalized as the repositories in the reports are (docker.io, library/ for a single Docker Hub name)
internal sealed partial class RepositoryMappingPattern
{
    private const string AnySegment = "*";
    private const string AnyRest = "**";
    private const string OfficialImagesPrefix = "library/";

    private readonly string sourceRegistry;
    private readonly string[] sourceSegments;
    private readonly string targetPath;
    private readonly string targetRegistry;

    private RepositoryMappingPattern(
        string name,
        string sourceRegistry,
        string[] sourceSegments,
        string targetRegistry,
        string targetPath
    )
    {
        Name = name;
        this.sourceRegistry = sourceRegistry;
        this.sourceSegments = sourceSegments;
        this.targetRegistry = targetRegistry;
        this.targetPath = targetPath;

        int literals = sourceSegments.Count(static x => x is not AnySegment and not AnyRest);
        Specificity = (literals * 20000) +
                      (sourceSegments[^1] == AnyRest ? 0 : 10000) +
                      Math.Min(9999, string.Join('/', sourceSegments).Length);
    }

    public string Name { get; }

    // the precedence when several entries match: the most literal segments, then the ones without **, then the longest
    // Source
    public int Specificity { get; }

    // false when Source or Target is unusable (error says why); the entry is then skipped
    public static bool TryParse(
        string name,
        RepositoryMappingOptions options,
        [NotNullWhen(true)] out RepositoryMappingPattern? pattern,
        [NotNullWhen(false)] out string? error
    )
    {
        pattern = null;

        if (!TrySplit(options.Source, out string? sourceRegistry, out string? sourcePath))
        {
            error = $"the source '{options.Source}' is not 'registry/path'";
            return false;
        }

        if (!TrySplit(options.Target, out string? targetRegistry, out string? targetPath))
        {
            error = $"the target '{options.Target}' is not 'registry/path'";
            return false;
        }

        if (sourceRegistry.Contains('*') || targetRegistry.Contains('*') || targetPath.Contains('*'))
        {
            error = "wildcards are allowed only in the path of the source";
            return false;
        }

        sourcePath = NormalizeDockerHubPath(sourceRegistry, sourcePath);
        string[] segments = sourcePath.Split('/');

        for (int i = 0; i < segments.Length; i++)
        {
            string segment = segments[i];

            if (segment.Length == 0 ||
                (segment.Contains('*') && segment is not AnySegment and not AnyRest) ||
                (segment == AnyRest && i != segments.Length - 1))
            {
                error = $"the source path '{sourcePath}' is not valid (* is one whole segment, ** only the last one)";
                return false;
            }
        }

        int wildcards = segments.Count(static x => x is AnySegment or AnyRest);

        foreach (Match match in PlaceholderRegex().Matches(targetPath))
        {
            int index = int.Parse(match.Groups[1].Value);

            if (index < 1 || index > wildcards)
            {
                error = $"the target uses {{{index}}}, but the source has {wildcards} wildcards";
                return false;
            }
        }

        pattern = new RepositoryMappingPattern(name, sourceRegistry, segments, targetRegistry, targetPath);
        error = null;
        return true;
    }

    // the target registry and repository path, when the repository matches Source
    public bool TryMap(
        ImageRepositoryKey repository,
        [NotNullWhen(true)] out string? registry,
        [NotNullWhen(true)] out string? repositoryPath
    )
    {
        registry = null;
        repositoryPath = null;

        if (repository.Registry.Value != sourceRegistry)
        {
            return false;
        }

        string[] segments = repository.Repo.Value.Split('/');
        List<string> captures = [];

        for (int i = 0; i < sourceSegments.Length; i++)
        {
            string pattern = sourceSegments[i];

            if (pattern == AnyRest)
            {
                if (i >= segments.Length)
                {
                    return false;
                }

                captures.Add(string.Join('/', segments[i..]));
                return Build(captures, out registry, out repositoryPath);
            }

            if (i >= segments.Length || (pattern != AnySegment && pattern != segments[i]))
            {
                return false;
            }

            if (pattern == AnySegment)
            {
                captures.Add(segments[i]);
            }
        }

        return segments.Length == sourceSegments.Length && Build(captures, out registry, out repositoryPath);
    }

    public override string ToString() =>
        $"{Name}: {sourceRegistry}/{string.Join('/', sourceSegments)} -> {targetRegistry}/{targetPath}";

    private bool Build(List<string> captures, out string registry, out string repositoryPath)
    {
        string path = PlaceholderRegex().Replace(targetPath, match => captures[int.Parse(match.Groups[1].Value) - 1]);

        registry = targetRegistry;
        repositoryPath = NormalizeDockerHubPath(targetRegistry, path);

        return true;
    }

    // "registry/path", lowercased, without the slashes around; every address of Docker Hub is docker.io
    private static bool TrySplit(
        string? value,
        [NotNullWhen(true)] out string? registry,
        [NotNullWhen(true)] out string? path
    )
    {
        registry = null;
        path = null;

        string text = (value ?? string.Empty).Trim().Trim('/').ToLowerInvariant();
        int slash = text.IndexOf('/');

        if (slash <= 0 || slash == text.Length - 1)
        {
            return false;
        }

        registry = ImageReference.NormalizeRegistry(text[..slash]);
        path = text[(slash + 1)..].Trim('/');

        return path.Length > 0;
    }

    private static string NormalizeDockerHubPath(string registry, string path) =>
        registry == ImageReference.DefaultRegistry && !path.Contains('/') ? OfficialImagesPrefix + path : path;

    [GeneratedRegex(@"\{(\d{1,3})\}")]
    private static partial Regex PlaceholderRegex();
}
