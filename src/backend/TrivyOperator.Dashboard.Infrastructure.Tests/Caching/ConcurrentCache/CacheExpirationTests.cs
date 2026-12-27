using Microsoft.Extensions.Time.Testing;
using TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Caching.ConcurrentCache;

// the caches that are filled on demand (another cluster, a file repository) must give the memory back
public sealed class CacheExpirationTests : IDisposable
{
    private readonly FakeTimeProvider clock = new();
    private readonly CacheExpiration expiration;
    private int cleared;

    public CacheExpirationTests()
    {
        expiration = Create(10, 30);
    }

    public void Dispose() => expiration.Dispose();

    [Fact]
    public void Unused_cache_is_cleared_once()
    {
        expiration.OnAccess();

        Advance(9);
        Assert.Equal(0, cleared);

        Advance(1);
        Assert.Equal(1, cleared);

        Advance(100);
        Assert.Equal(1, cleared);
    }

    [Fact]
    public void Use_postpones_the_end()
    {
        for (int i = 0; i < 3; i++)
        {
            expiration.OnAccess();
            Advance(9);
        }

        Assert.Equal(0, cleared);
        Advance(1);
        Assert.Equal(1, cleared);
    }

    // a page that stays open must not show the same old data forever
    [Fact]
    public void Used_cache_is_cleared_at_the_maximum_age()
    {
        UseEveryMinute(29);
        Assert.Equal(0, cleared);

        UseEveryMinute(1);
        Assert.Equal(1, cleared);
    }

    [Fact]
    public void Age_starts_again_after_a_clear()
    {
        UseEveryMinute(20);
        expiration.OnClear();

        UseEveryMinute(29);
        Assert.Equal(0, cleared);

        UseEveryMinute(1);
        Assert.Equal(1, cleared);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Without_a_maximum_age_a_used_cache_stays(int maxAge)
    {
        using CacheExpiration noLimit = Create(10, maxAge);

        for (int i = 0; i < 200; i++)
        {
            noLimit.OnAccess();
            Advance(1);
        }

        Assert.Equal(0, cleared);
    }

    [Fact]
    public void Cleared_or_disposed_cache_is_left_alone()
    {
        expiration.OnAccess();
        expiration.OnClear();
        Advance(100);
        Assert.Equal(0, cleared);

        expiration.OnAccess();
        expiration.Dispose();
        Advance(100);
        Assert.Equal(0, cleared);
    }

    // as the caches do it: the clear calls back
    private CacheExpiration Create(int expire, int maxAge)
    {
        CacheExpiration? created = null;
        created = new CacheExpiration(
            new CacheExpirationSettings { ExpireInMinutes = expire, MaxAgeInMinutes = maxAge, },
            () =>
            {
                cleared++;
                created!.OnClear();
            },
            clock
        );

        return created;
    }

    private void Advance(int minutes) => clock.Advance(TimeSpan.FromMinutes(minutes));

    private void UseEveryMinute(int minutes)
    {
        for (int i = 0; i < minutes; i++)
        {
            expiration.OnAccess();
            Advance(1);
        }
    }
}