namespace TrivyOperator.Dashboard.Infrastructure.WebSecurity;

// the one origin rule used by CORS and by SameOriginRequestMiddleware. Origins are compared normalized:
// scheme://host:port, lower case, explicit port. Only the configured origins, in every environment (dev goes through
// the ng serve proxy, so it is same-origin too)
public class AllowedOriginsPolicy
{
    private readonly HashSet<string> origins = new(StringComparer.Ordinal);

    // a configured entry that is not an http(s) origin (path, query, ...) stops the app at startup
    public AllowedOriginsPolicy(IEnumerable<string> configuredOrigins)
    {
        foreach (string configuredOrigin in configuredOrigins)
        {
            string normalized = Normalize(configuredOrigin) ??
                                throw new InvalidOperationException(
                                    $"Cors:AllowedOrigins: '{configuredOrigin}' is not an http(s) origin " +
                                    "(scheme://host[:port], no path)"
                                );
            origins.Add(normalized);
        }
    }

    public bool IsAllowed(string? origin)
    {
        string? normalized = Normalize(origin);

        return normalized is not null && origins.Contains(normalized);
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
