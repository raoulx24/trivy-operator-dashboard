using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;
using System.Security.Cryptography;

namespace TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Configuration;

// logs what happens to ImageUpdates:MappingsFile: loaded or not found at startup, then reloaded (or gone) when its
// configuration provider reloads it; the mappings themselves are logged by the endpoint resolver when the next run
// uses them. A reload whose content did not change (file watchers often fire twice) is logged at debug only.
// The provider is found by its full path (a relative MappingsFile is relative to the app's base directory, as for
// every json file of the configuration).
public sealed class ImageUpdatesMappingsFileWatcher(
    IConfiguration configuration,
    ILogger<ImageUpdatesMappingsFileWatcher> logger) : IHostedService, IDisposable
{
    private IDisposable? registration;
    private string? lastHash;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        string? file = configuration.GetValue<string>("ImageUpdates:MappingsFile");

        if (string.IsNullOrWhiteSpace(file))
        {
            return Task.CompletedTask;
        }

        string fullPath = Path.GetFullPath(file, AppContext.BaseDirectory);
        JsonConfigurationProvider? provider = (configuration as IConfigurationRoot)?.Providers
            .OfType<JsonConfigurationProvider>()
            .FirstOrDefault(x => PathEquals(FullPathOf(x), fullPath));

        lastHash = HashOf(fullPath);

        if (lastHash is null)
        {
            logger.LogWarning(
                "Image updates - mappings file {file} not found; it is read when it appears.",
                fullPath);
        }
        else
        {
            logger.LogInformation("Image updates - mappings file {file} loaded.", fullPath);
        }

        if (provider is null)
        {
            logger.LogWarning(
                "Image updates - mappings file {file} is not watched (not in the configuration); changes need a restart.",
                fullPath);
            return Task.CompletedTask;
        }

        registration = ChangeToken.OnChange(provider.GetReloadToken, () => OnReload(fullPath));

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void Dispose() => registration?.Dispose();

    private void OnReload(string fullPath)
    {
        string? hash = HashOf(fullPath);

        if (hash == lastHash)
        {
            logger.LogDebug("Image updates - mappings file {file} reloaded, unchanged.", fullPath);
            return;
        }

        lastHash = hash;

        if (hash is null)
        {
            logger.LogWarning(
                "Image updates - mappings file {file} is gone; its mappings no longer apply.",
                fullPath);
        }
        else
        {
            logger.LogInformation(
                "Image updates - mappings file {file} reloaded; the new mappings apply from the next run.",
                fullPath);
        }
    }

    // the file's own full path, as its provider resolved it (the physical root of its file provider + its path)
    private static string? FullPathOf(JsonConfigurationProvider provider) =>
        provider.Source is { FileProvider: PhysicalFileProvider physical, Path: { } path, }
            ? Path.GetFullPath(Path.Combine(physical.Root, path))
            : null;

    private static bool PathEquals(string? left, string right) =>
        left is not null &&
        string.Equals(
            left,
            right,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    // null when the file is missing; the previous hash when it cannot be read (e.g. while being replaced)
    private string? HashOf(string fullPath)
    {
        try
        {
            return File.Exists(fullPath) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fullPath))) : null;
        }
        catch (IOException)
        {
            return lastHash;
        }
        catch (UnauthorizedAccessException)
        {
            return lastHash;
        }
    }
}
