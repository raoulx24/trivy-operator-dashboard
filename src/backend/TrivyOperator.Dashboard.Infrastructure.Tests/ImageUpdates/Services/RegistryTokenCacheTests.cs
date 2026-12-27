using TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Services;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.ImageUpdates.Services;

public sealed class RegistryTokenCacheTests
{
    private static readonly RegistryTokenKey Key = new("registry.example.com", "team/app", "robot");

    // a token is not used in its last 10 seconds
    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(10);

    private readonly RegistryTokenCache cache = new();

    // a token of one repository or user must never be sent for another one
    [Fact]
    public void Token_is_only_for_its_host_repository_and_user()
    {
        cache.Set(Key, "token", TimeSpan.FromMinutes(5));

        Assert.Equal("token", Get(Key));
        Assert.Null(Get(Key with { ApiHost = "other.example.com", }));
        Assert.Null(Get(Key with { RepositoryPath = "team/other", }));
        Assert.Null(Get(Key with { CredentialIdentity = "other", }));
        Assert.Null(Get(Key with { CredentialIdentity = null, }));
    }

    [Fact]
    public void Newer_token_replaces_the_old_one_and_a_removed_one_is_gone()
    {
        cache.Set(Key, "old", TimeSpan.FromMinutes(5));
        cache.Set(Key, "new", TimeSpan.FromMinutes(5));
        Assert.Equal("new", Get(Key));

        cache.Remove(Key);

        Assert.Null(Get(Key));
    }

    // the specification: 60 seconds when the registry does not say
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-5)]
    public void Token_without_a_lifetime_is_kept(int? seconds)
    {
        cache.Set(Key, "token", seconds is { } value ? TimeSpan.FromSeconds(value) : null);

        Assert.Equal("token", Get(Key));
    }

    [Fact]
    public void Token_that_ends_too_soon_is_not_kept()
    {
        cache.Set(Key, "token", Margin);

        Assert.Null(Get(Key));
    }

    // its life in the cache is one tick
    [Fact]
    public void Expired_token_is_not_given()
    {
        cache.Set(Key, "token", Margin + TimeSpan.FromTicks(1));
        DateTime start = DateTime.UtcNow;
        SpinWait.SpinUntil(() => DateTime.UtcNow > start.AddTicks(1));

        Assert.Null(Get(Key));
    }

    // over the limit the expired ones are removed, never the good ones
    [Fact]
    public void Full_cache_keeps_the_good_tokens()
    {
        for (int i = 0; i < 1500; i++)
        {
            cache.Set(Key with { RepositoryPath = $"team/{i}", }, $"token-{i}", TimeSpan.FromMinutes(5));
        }

        Assert.All(
            Enumerable.Range(0, 1500),
            i => Assert.Equal($"token-{i}", Get(Key with { RepositoryPath = $"team/{i}", }))
        );
    }

    private string? Get(RegistryTokenKey key)
    {
        bool found = cache.TryGet(key, out string? token);
        Assert.Equal(found, token is not null);

        return token;
    }
}