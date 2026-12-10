namespace TrivyOperator.Dashboard.Infrastructure.Caching.ConcurrentCache;

// the expiry of one cache slice (InMemoryCache:<slice>) - see CacheExpiration
// ExpireInMinutes - cleared when not accessed for this long (frees the memory of unused data)
// MaxAgeInMinutes - cleared this long after the first access after a clear, even while in use (bounds how old the data can get); 0 = off
public class CacheExpirationSettings
{
    public int ExpireInMinutes { get; set; } = 10;
    public int MaxAgeInMinutes { get; set; } = 30;
}
