namespace TrivyOperator.Dashboard.Infrastructure.WebSecurity;

// PublicBaseUrl, parsed once at startup; all null/empty when it is not set (everything then comes from the request)
// BaseUrl - origin + path, no trailing slash (OIDC redirect URIs)
// Origin - normalized scheme://host:port (same-origin check)
// PathBase - the ingress path, e.g. /my-path; empty at the root of the host
public sealed record PublicAddress(string? BaseUrl, string? Origin, PathString PathBase)
{
    public static readonly PublicAddress None = new(null, null, PathString.Empty);

    // throws for an invalid value (the composition turns it into a startup failure)
    public static PublicAddress Parse(string? publicBaseUrl, bool requireHttps)
    {
        if (string.IsNullOrWhiteSpace(publicBaseUrl))
        {
            return None;
        }

        if (!Uri.TryCreate(publicBaseUrl.Trim(), UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidOperationException(
                $"PublicBaseUrl '{publicBaseUrl}' must be an absolute http(s) URL, optionally with a path, no query " +
                "(e.g. https://trivy.example.com or https://example.com/my-path)"
            );
        }

        if (requireHttps && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException($"PublicBaseUrl '{publicBaseUrl}' must be https in production");
        }

        string path = uri.AbsolutePath.TrimEnd('/');
        string origin = AllowedOriginsPolicy.Normalize(uri.GetLeftPart(UriPartial.Authority))!;

        return new PublicAddress(
            uri.GetLeftPart(UriPartial.Authority) + path,
            origin,
            path.Length == 0 ? PathString.Empty : new PathString(path)
        );
    }
}
