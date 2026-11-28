namespace TrivyOperator.Dashboard.Infrastructure.WebSecurity;

// the one origin rule used by CORS and by SameOriginRequestMiddleware. Origins are compared normalized:
// scheme://host:port, lower case, explicit port
public class AllowedOriginsPolicy
{
    private readonly HashSet<string> origins = new(StringComparer.Ordinal);
    private readonly bool allowLocalhost;

    // a configured entry that is not an http(s) origin (path, query, ...) stops the app at startup
    public AllowedOriginsPolicy(IEnumerable<string> configuredOrigins, bool allowLocalhost)
    {
        this.allowLocalhost = allowLocalhost;

        foreach (string configuredOrigin in configuredOrigins)
        {
            string normalized = Normalize(configuredOrigin) ??
                                throw new InvalidOperationException(
                                    $"Cors:AllowedOrigins: '{configuredOrigin}' is not an http(s) origin " +
                                    "(scheme://host[:port], no path)");
            origins.Add(normalized);
        }
    }

    public bool IsAllowed(string? origin)
    {
        string? normalized = Normalize(origin);

        if (normalized is null)
        {
            return false;
        }

        return origins.Contains(normalized) ||
               (allowLocalhost && new Uri(normalized).IsLoopback);
    }

    // null for anything that is not an http(s) origin, e.g. the "null" origin of sandboxed frames and file://
    public static string? Normalize(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin) ||
            !Uri.TryCreate(origin.Trim(), UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            uri.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            return null;
        }

        return $"{uri.Scheme}://{uri.IdnHost}:{uri.Port}".ToLowerInvariant();
    }
}
