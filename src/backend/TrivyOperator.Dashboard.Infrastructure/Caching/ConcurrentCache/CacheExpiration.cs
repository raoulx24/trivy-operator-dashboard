namespace TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;

// expiration of a whole cache (no per entry expiration), cleared by a timer when either:
// - idle: not accessed for ExpireInMinutes (sliding)
// - max age: MaxAgeInMinutes passed since the first access after a clear (absolute; 0 = off), so data in use still reloads
//   (the first access, not the first write: a clear between a writer's access and its write would leave the data with no
//   age clock; this way the next access starts it. it starts a bit early - a load follows its first read - never late)
// checked every min(idle, max age) / 10; the timer runs only while the cache is in use: started on access, stopped on clear
// clear is the cache's Clear, which calls back OnClear - Lock is reentrant, so this is safe from the timer
// readers must not assume a key stays after they checked it: a max age clear does not wait for the readers
internal sealed class CacheExpiration : IDisposable
{
    private readonly TimeSpan checkInterval;
    private readonly Action clear;
    private readonly TimeSpan expireAfter;
    private readonly Lock expirationLock = new();
    private readonly TimeSpan? maxAge;
    private readonly TimeProvider timeProvider;

    private ITimer? expirationTimer;
    private DateTimeOffset lastAccess;
    private DateTimeOffset? firstAccess;

    public CacheExpiration(CacheExpirationSettings settings, Action clear, TimeProvider timeProvider)
    {
        expireAfter = TimeSpan.FromMinutes(settings.ExpireInMinutes);
        maxAge = settings.MaxAgeInMinutes > 0 ? TimeSpan.FromMinutes(settings.MaxAgeInMinutes) : null;
        this.clear = clear;
        this.timeProvider = timeProvider;
        lastAccess = timeProvider.GetUtcNow();

        TimeSpan shortest = maxAge is { } age && age < expireAfter ? age : expireAfter;
        checkInterval = TimeSpan.FromTicks(shortest.Ticks / 10);
    }

    public void Dispose()
    {
        lock (expirationLock)
        {
            StopExpirationTimer();
        }
    }

    public void OnAccess()
    {
        lock (expirationLock)
        {
            Touch();
        }
    }

    public void OnClear()
    {
        lock (expirationLock)
        {
            StopExpirationTimer();
            firstAccess = null;
        }
    }

    private void Touch()
    {
        lastAccess = timeProvider.GetUtcNow();
        firstAccess ??= lastAccess;

        EnsureExpirationTimer();
    }

    private void EnsureExpirationTimer()
    {
        if (expirationTimer is not null)
        {
            return;
        }

        expirationTimer = timeProvider.CreateTimer(_ => CheckExpiration(), null, checkInterval, checkInterval);
    }

    private void CheckExpiration()
    {
        lock (expirationLock)
        {
            DateTimeOffset now = timeProvider.GetUtcNow();
            bool isIdle = now - lastAccess >= expireAfter;
            bool isTooOld = maxAge is { } age && firstAccess is { } first && now - first >= age;

            if (!isIdle && !isTooOld)
            {
                return;
            }

            clear();
        }
    }

    private void StopExpirationTimer()
    {
        expirationTimer?.Dispose();
        expirationTimer = null;
    }
}
