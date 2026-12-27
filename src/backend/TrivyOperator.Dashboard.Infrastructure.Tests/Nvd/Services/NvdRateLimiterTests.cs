using TrivyOperator.Dashboard.Infrastructure.Nvd.Services;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.Nvd.Services;

public sealed class NvdRateLimiterTests
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    private readonly NvdRateLimiter limiter = new();

    [Fact]
    public void Request_over_the_limit_is_refused_until_the_oldest_one_expires()
    {
        Assert.True(limiter.TryAcquire(2, Hour, out TimeSpan none));
        Assert.True(limiter.TryAcquire(2, Hour, out _));

        Assert.False(limiter.TryAcquire(2, Hour, out TimeSpan retryAfter));

        Assert.Equal(TimeSpan.Zero, none);
        Assert.InRange(retryAfter, Hour - TimeSpan.FromMinutes(1), Hour);
    }

    // the user added a key, or removed it
    [Fact]
    public void Limit_may_change()
    {
        Assert.True(limiter.TryAcquire(1, Hour, out _));
        Assert.False(limiter.TryAcquire(1, Hour, out _));

        Assert.True(limiter.TryAcquire(3, Hour, out _));
        Assert.False(limiter.TryAcquire(1, Hour, out _));
    }

    [Fact]
    public void Expired_request_frees_its_place()
    {
        Assert.True(limiter.TryAcquire(1, Hour, out _));

        // the first request is older than such a short time
        Assert.True(limiter.TryAcquire(1, TimeSpan.Zero, out _));
    }
}