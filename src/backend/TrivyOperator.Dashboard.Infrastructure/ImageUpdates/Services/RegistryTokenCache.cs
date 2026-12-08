using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Services;

// the bearer tokens of the registries, in memory only, until shortly before they expire
// the key is per API host, repository and credential identity (anonymous: null): a token is scoped to a repository
// expired entries are removed when they are looked up, and swept when the cache grows past SweepThreshold
public sealed class RegistryTokenCache
{
    private const int SweepThreshold = 1024;

    // a token is not used in its last seconds, so it does not expire in flight
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromSeconds(10);

    // the token spec's default when expires_in is missing
    private static readonly TimeSpan DefaultLifetime = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<RegistryTokenKey, (string Token, DateTime ExpiresAt)> tokens = new();

    public bool TryGet(RegistryTokenKey key, [NotNullWhen(true)] out string? token)
    {
        token = null;

        if (!tokens.TryGetValue(key, out (string Token, DateTime ExpiresAt) entry))
        {
            return false;
        }

        if (entry.ExpiresAt <= DateTime.UtcNow)
        {
            tokens.TryRemove(key, out _);
            return false;
        }

        token = entry.Token;

        return true;
    }

    public void Set(RegistryTokenKey key, string token, TimeSpan? expiresIn)
    {
        TimeSpan lifetime = (expiresIn is { } value && value > TimeSpan.Zero ? value : DefaultLifetime) - ExpiryMargin;

        if (lifetime <= TimeSpan.Zero)
        {
            return;
        }

        if (tokens.Count >= SweepThreshold)
        {
            DateTime now = DateTime.UtcNow;

            foreach (KeyValuePair<RegistryTokenKey, (string Token, DateTime ExpiresAt)> expired in tokens.Where(x =>
                         x.Value.ExpiresAt <= now
                     ))
            {
                tokens.TryRemove(expired.Key, out _);
            }
        }

        tokens[key] = (token, DateTime.UtcNow + lifetime);
    }

    public void Remove(RegistryTokenKey key) => tokens.TryRemove(key, out _);
}

public readonly record struct RegistryTokenKey(string ApiHost, string RepositoryPath, string? CredentialIdentity);
