using Microsoft.Extensions.Options;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Options;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Credentials;

// the docker config files of ImageUpdates:CredentialsFolder
// - every top-level file is read as a docker config json: {"auths": {...}} or the legacy .dockercfg form (the auths
//   map at the root); entries starting with ".." (Kubernetes' ..data / ..<timestamp>) are skipped, symlinks are
//   followed (".dockerconfigjson" starts with a single dot, so it is read)
// - re-read when the snapshot is older than ReloadInterval (polling: mounted secrets change by a symlink swap,
//   which file watchers report unreliably); a file that cannot be read or parsed keeps its previous entries
// - the merged list is rebuilt (and its warnings logged) only when a file changed, so warnings are not repeated
// matching follows the kubelet: the key's scheme and a trailing /v1/ or /v2/ are removed, index.docker.io and
// registry-1.docker.io are read as docker.io; the host matches exactly or with '*' globs per label (*.azurecr.io),
// the port must be the same, the key's path must be a prefix (whole segments) of the repository path
// the most specific key wins (longest path, then no wildcard); between equal ones, the later file (ordinal by name)
public sealed partial class DockerConfigFolderCredentialProvider(
    IOptionsMonitor<ImageUpdatesOptions> options,
    ILogger<DockerConfigFolderCredentialProvider> logger
) : IRegistryCredentialProvider
{
    private static readonly TimeSpan ReloadInterval = TimeSpan.FromSeconds(60);
    private readonly Dictionary<string, FileState> files = new(StringComparer.Ordinal);

    private readonly Lock syncRoot = new();
    private CredentialEntry[] entries = [];
    private string? lastFolderWarning;
    private DateTime loadedAt = DateTime.MinValue;
    private string? loadedFolder;

    public RegistryCredential? Find(string registry, string repositoryPath)
    {
        CredentialEntry[] current = GetEntries();

        if (current.Length == 0)
        {
            return null;
        }

        (string host, string? port) = SplitHostPort(registry.ToLowerInvariant());
        CredentialEntry? best = null;

        // later entries come from later files, so ">=" lets them win between equally specific keys
        foreach (CredentialEntry entry in current)
        {
            if (!entry.Matches(host, port, repositoryPath))
            {
                continue;
            }

            if (best is null || entry.CompareSpecificity(best) >= 0)
            {
                best = entry;
            }
        }

        return best?.Credential;
    }

    private CredentialEntry[] GetEntries()
    {
        string folder = options.CurrentValue.CredentialsFolder.Trim();

        lock (syncRoot)
        {
            if (folder == loadedFolder && DateTime.UtcNow - loadedAt < ReloadInterval)
            {
                return entries;
            }

            if (folder != loadedFolder)
            {
                files.Clear();
                entries = [];
                loadedFolder = folder;
            }

            loadedAt = DateTime.UtcNow;

            if (folder.Length == 0)
            {
                return entries;
            }

            if (Reload(folder))
            {
                entries = Merge();
                logger.LogInformation(
                    "Image updates credentials loaded from {folder}: {count} entries from {files} files",
                    folder,
                    entries.Length,
                    files.Count
                );
            }

            return entries;
        }
    }

    // true when the set of files or the content of one of them changed
    private bool Reload(string folder)
    {
        string[] paths;

        try
        {
            paths =
            [
                .. Directory.EnumerateFileSystemEntries(folder)
                    .Where(static x => !Path.GetFileName(x).StartsWith("..", StringComparison.Ordinal))
                    .Where(File.Exists)
                    .Order(StringComparer.Ordinal),
            ];
            lastFolderWarning = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            string warning = ex.Message;

            if (warning != lastFolderWarning)
            {
                logger.LogWarning(
                    "Image updates credentials folder {folder} cannot be read - {message}. The previous credentials are kept.",
                    folder,
                    warning
                );
                lastFolderWarning = warning;
            }

            return false;
        }

        bool changed = false;

        foreach (string removed in files.Keys.Except(paths, StringComparer.Ordinal).ToArray())
        {
            files.Remove(removed);
            changed = true;
        }

        foreach (string path in paths)
        {
            files.TryGetValue(path, out FileState? previous);
            FileState state = ReadFile(path, previous);

            if (!ReferenceEquals(state, previous))
            {
                files[path] = state;
                changed = true;
            }
        }

        return changed;
    }

    // returns previous (same instance) when nothing changed, so the caller can tell
    private FileState ReadFile(string path, FileState? previous)
    {
        string content;

        try
        {
            content = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return KeepPrevious(path, previous, $"cannot be read - {ex.Message}");
        }

        if (previous is not null && previous.Content == content)
        {
            return previous;
        }

        try
        {
            return new FileState(content, Parse(path, content), null);
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            // the content is kept so the same broken content is not reported again
            return KeepPrevious(path, previous, $"is not a valid docker config json - {ex.Message}", content);
        }
    }

    private FileState KeepPrevious(string path, FileState? previous, string problem, string? content = null)
    {
        if (previous?.Problem == problem)
        {
            return previous;
        }

        logger.LogWarning(
            "Image updates credentials file {file} {problem}. Its previous entries (if any) are kept.",
            path,
            problem
        );

        return new FileState(content ?? previous?.Content, previous?.Entries ?? [], problem);
    }

    private CredentialEntry[] Merge()
    {
        List<CredentialEntry> merged = [];
        Dictionary<string, string> keySources = new(StringComparer.Ordinal);

        foreach ((string path, FileState state) in files.OrderBy(static x => x.Key, StringComparer.Ordinal))
        {
            foreach (CredentialEntry entry in state.Entries)
            {
                if (keySources.TryGetValue(entry.NormalizedKey, out string? earlier))
                {
                    logger.LogWarning(
                        "Image updates credentials: {key} is in {earlierFile} and {laterFile}; the later file wins.",
                        entry.NormalizedKey,
                        earlier,
                        path
                    );
                }

                keySources[entry.NormalizedKey] = path;
                merged.Add(entry);
            }
        }

        return [.. merged,];
    }

    private CredentialEntry[] Parse(string path, string content)
    {
        using JsonDocument document = JsonDocument.Parse(content);

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new FormatException("the root is not an object");
        }

        JsonElement auths = document.RootElement.TryGetProperty("auths", out JsonElement value) &&
                            value.ValueKind == JsonValueKind.Object ? value : document.RootElement;

        List<CredentialEntry> result = [];
        string fileName = Path.GetFileName(path);

        foreach (JsonProperty property in auths.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Object || !TryParseKey(property.Name, out CredentialKey key))
            {
                logger.LogWarning(
                    "Image updates credentials file {file}: entry {key} is skipped.",
                    path,
                    property.Name
                );
                continue;
            }

            string? username = GetString(property.Value, "username");
            string? password = GetString(property.Value, "password");

            if (GetString(property.Value, "auth") is { Length: > 0, } auth)
            {
                byte[] buffer = new byte[auth.Length];

                if (!Convert.TryFromBase64String(auth, buffer, out int written))
                {
                    logger.LogWarning(
                        "Image updates credentials file {file}: entry {key} has an invalid auth value and is skipped.",
                        path,
                        property.Name
                    );
                    continue;
                }

                string decoded = Encoding.UTF8.GetString(buffer, 0, written);
                int colon = decoded.IndexOf(':');

                if (colon > 0)
                {
                    username = decoded[..colon];
                    password = decoded[(colon + 1)..];
                }
            }

            RegistryCredential credential = new(
                username,
                password,
                GetString(property.Value, "identitytoken"),
                GetString(property.Value, "registrytoken"),
                $"{fileName}:{key}"
            );

            if (!credential.HasBasic && credential.IdentityToken is null && credential.RegistryToken is null)
            {
                logger.LogWarning(
                    "Image updates credentials file {file}: entry {key} has no usable credential and is skipped.",
                    path,
                    property.Name
                );
                continue;
            }

            result.Add(new CredentialEntry(key, credential));
        }

        return [.. result,];
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static bool TryParseKey(string raw, out CredentialKey key)
    {
        key = default;
        string value = raw.Trim().ToLowerInvariant();

        foreach (string scheme in (string[])["https://", "http://",])
        {
            if (value.StartsWith(scheme, StringComparison.Ordinal))
            {
                value = value[scheme.Length..];
                break;
            }
        }

        value = value.TrimEnd('/');

        foreach (string apiVersion in (string[])["/v1", "/v2",])
        {
            if (value.EndsWith(apiVersion, StringComparison.Ordinal))
            {
                value = value[..^apiVersion.Length];
                break;
            }
        }

        int slash = value.IndexOf('/');
        string hostPort = slash < 0 ? value : value[..slash];
        string path = slash < 0 ? string.Empty : value[(slash + 1)..].Trim('/');
        (string host, string? port) = SplitHostPort(hostPort);

        if (host.Length == 0 || !HostPatternRegex().IsMatch(host))
        {
            return false;
        }

        if (host is ImageReference.DefaultRegistryAlias or "registry-1.docker.io")
        {
            host = ImageReference.DefaultRegistry;
        }

        key = new CredentialKey(host, port, path);

        return true;
    }

    private static (string Host, string? Port) SplitHostPort(string value)
    {
        int colon = value.LastIndexOf(':');

        return colon < 0 ? (value, null) : (value[..colon], value[(colon + 1)..]);
    }

    // labels of letters, digits, '-' and '*'
    [GeneratedRegex(@"^[a-z0-9*](?:[a-z0-9*-]*[a-z0-9*])?(?:\.[a-z0-9*](?:[a-z0-9*-]*[a-z0-9*])?)*$")]
    private static partial Regex HostPatternRegex();

    private sealed record FileState(string? Content, CredentialEntry[] Entries, string? Problem);

    private readonly record struct CredentialKey(string Host, string? Port, string Path)
    {
        public override string ToString() =>
            $"{Host}{(Port is null ? string.Empty : $":{Port}")}{(Path.Length == 0 ? string.Empty : $"/{Path}")}";
    }

    private sealed class CredentialEntry(CredentialKey key, RegistryCredential credential)
    {
        private readonly bool hasWildcard = key.Host.Contains('*');
        private readonly string[] hostLabels = key.Host.Split('.');

        public RegistryCredential Credential { get; } = credential;
        public string NormalizedKey { get; } = key.ToString();

        private int KeyPathLength => key.Path.Length;

        public bool Matches(string host, string? port, string repositoryPath)
        {
            if (key.Port != port)
            {
                return false;
            }

            string[] labels = host.Split('.');

            if (labels.Length != hostLabels.Length)
            {
                return false;
            }

            for (int i = 0; i < labels.Length; i++)
            {
                if (!LabelMatches(hostLabels[i], labels[i]))
                {
                    return false;
                }
            }

            return key.Path.Length == 0 ||
                   repositoryPath == key.Path ||
                   repositoryPath.StartsWith(key.Path + "/", StringComparison.Ordinal);
        }

        // > 0 when this entry is more specific than the other
        public int CompareSpecificity(CredentialEntry other)
        {
            int byPath = key.Path.Length.CompareTo(other.KeyPathLength);

            return byPath != 0 ? byPath : (!hasWildcard).CompareTo(!other.hasWildcard);
        }

        private static bool LabelMatches(string pattern, string label)
        {
            if (!pattern.Contains('*'))
            {
                return pattern == label;
            }

            string regex = "^" + Regex.Escape(pattern).Replace("\\*", "[a-z0-9-]*") + "$";

            return Regex.IsMatch(label, regex);
        }
    }
}
