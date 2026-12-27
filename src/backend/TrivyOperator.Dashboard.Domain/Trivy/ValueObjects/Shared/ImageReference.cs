using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

// a parsed, normalized image reference: [registry/]repository[:tag][@digest]
// defaults as the container runtimes apply them: docker.io registry, library/ for docker.io single-name
// repositories, latest when neither a tag nor a digest is given
public sealed partial record ImageReference
{
    public const string DefaultRegistry = "docker.io";
    private const string DefaultTag = "latest";
    private const string OfficialImagesPrefix = "library/";
    private const int MaxLength = 1024;
    private const string HttpsPort = ":443";

    // the other addresses of Docker Hub: the same images, so for every rule about registries they are docker.io
    internal static readonly IReadOnlyList<string> DockerHubAliases =
        ["index.docker.io", "registry-1.docker.io", "registry.hub.docker.com",];

    private ImageReference(ImageRegistry registry, ImageRepository repo, ImageTag tag, Digest digest)
    {
        Registry = registry;
        Repo = repo;
        Tag = tag;
        Digest = digest;
    }

    public ImageRegistry Registry { get; }

    public ImageRepository Repo { get; }

    // invalid when the reference was given by digest only
    public ImageTag Tag { get; }

    // invalid when the reference was given by tag only
    public Digest Digest { get; }

    // what goes into the pod spec
    public string FullName
    {
        get
        {
            string name = $"{Registry.Value}/{Repo.Value}";

            if (Tag.IsValid)
            {
                name += $":{Tag.Value}";
            }

            if (Digest.IsValid)
            {
                name += $"@{Digest.Value}";
            }

            return name;
        }
    }

    public static bool TryParse(
        string? input,
        [NotNullWhen(true)] out ImageReference? reference,
        [NotNullWhen(false)] out string? error
    )
    {
        reference = null;

        if (string.IsNullOrWhiteSpace(input))
        {
            error = "The image reference is empty.";
            return false;
        }

        string value = input.Trim();

        if (value.Length > MaxLength)
        {
            error = $"The image reference is longer than {MaxLength} characters.";
            return false;
        }

        if (value.Any(char.IsWhiteSpace))
        {
            error = "The image reference must not contain whitespace.";
            return false;
        }

        string? digest = null;
        int at = value.IndexOf('@');

        if (at >= 0)
        {
            digest = value[(at + 1)..];
            value = value[..at];
        }

        // a ':' after the last '/' starts the tag; one before it belongs to the registry port
        string? tag = null;
        int colon = value.LastIndexOf(':');

        if (colon > value.LastIndexOf('/'))
        {
            tag = value[(colon + 1)..];
            value = value[..colon];
        }

        // the first component is a registry only when it looks like a host: a '.', a port or localhost
        string registry = DefaultRegistry;
        string repo = value;
        int firstSlash = value.IndexOf('/');

        if (firstSlash > 0)
        {
            string first = value[..firstSlash];

            if (first.Contains('.') || first.Contains(':') || first == "localhost")
            {
                registry = first.ToLowerInvariant();
                repo = value[(firstSlash + 1)..];
            }
        }

        if (tag is null && digest is null)
        {
            tag = DefaultTag;
        }

        return TryCreate(registry, repo, tag, digest, out reference, out error);
    }

    // the image of a report occurrence (registry, repository and tag as Trivy splits them) and its digest; the
    // registry is taken as is (no host heuristic), then normalized like a parsed reference
    // false when the registry or the repository is missing, or when there is neither a tag nor a digest
    public static bool TryFromImageMeta(
        ImageMeta meta,
        Digest digest,
        [NotNullWhen(true)] out ImageReference? reference,
        [NotNullWhen(false)] out string? error
    )
    {
        reference = null;

        if (!meta.Registry.IsValid || !meta.Repo.IsValid)
        {
            error = "The image has no registry or no repository.";
            return false;
        }

        if (!meta.Tag.IsValid && !digest.IsValid)
        {
            error = "The image has neither a tag nor a digest.";
            return false;
        }

        return TryCreate(
            meta.Registry.Value,
            meta.Repo.Value,
            meta.Tag.IsValid ? meta.Tag.Value : null,
            digest.IsValid ? digest.Value : null,
            out reference,
            out error
        );
    }

    // docker.io for every address of Docker Hub, also with its default port; any other registry as it is
    // expects lower case
    public static string NormalizeRegistry(string registry)
    {
        string host = registry.EndsWith(HttpsPort, StringComparison.Ordinal) ? registry[..^HttpsPort.Length] : registry;

        return host == DefaultRegistry || DockerHubAliases.Contains(host) ? DefaultRegistry : registry;
    }

    public override string ToString() => FullName;

    // validates the parts and applies the Docker Hub normalization (its aliases -> docker.io, library/ prefix)
    private static bool TryCreate(
        string registry,
        string repo,
        string? tag,
        string? digest,
        [NotNullWhen(true)] out ImageReference? reference,
        [NotNullWhen(false)] out string? error
    )
    {
        reference = null;

        // a stand-in id (Digest.StandInFor) looks like a digest, but names no build
        if (digest is not null && (!DigestRegex().IsMatch(digest) || !new Digest(digest).IsValid))
        {
            error = $"'{digest}' is not a valid digest.";
            return false;
        }

        if (tag is not null && !TagRegex().IsMatch(tag))
        {
            error = $"'{tag}' is not a valid tag.";
            return false;
        }

        if (!RegistryRegex().IsMatch(registry))
        {
            error = $"'{registry}' is not a valid registry.";
            return false;
        }

        // the repository is not lowercased: an uppercase one is rejected by the runtimes, so it is rejected here
        if (!RepositoryRegex().IsMatch(repo))
        {
            error = $"'{repo}' is not a valid repository (lowercase letters, digits and separators only).";
            return false;
        }

        registry = NormalizeRegistry(registry);

        if (registry == DefaultRegistry && !repo.Contains('/'))
        {
            repo = OfficialImagesPrefix + repo;
        }

        reference = new ImageReference(
            new ImageRegistry(registry),
            new ImageRepository(repo),
            new ImageTag(tag),
            new Digest(digest)
        );
        error = null;
        return true;
    }

    // host or IP, optional port
    [GeneratedRegex(@"^[a-z0-9](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)*(?::[0-9]{1,5})?$")]
    private static partial Regex RegistryRegex();

    // OCI distribution spec path components separated by '/'
    [GeneratedRegex(@"^[a-z0-9]+(?:(?:[._]|__|-+)[a-z0-9]+)*(?:/[a-z0-9]+(?:(?:[._]|__|-+)[a-z0-9]+)*)*$")]
    private static partial Regex RepositoryRegex();

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"^[a-z0-9]+(?:[.+_-][a-z0-9]+)*:[a-f0-9]{32,}$", RegexOptions.IgnoreCase)]
    private static partial Regex DigestRegex();
}
