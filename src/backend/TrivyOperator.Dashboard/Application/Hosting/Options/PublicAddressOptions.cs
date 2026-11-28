namespace TrivyOperator.Dashboard.Application.Hosting.Options;

// top-level settings (no section); read at startup for the composition
// PublicBaseUrl - the address the browser uses, e.g. https://trivy.example.com or, under an ingress path,
// https://example.com/my-path. Used for the OIDC redirect URIs, the app's own origin (same-origin check) and, when it
// has a path, the request path base. Empty: from the request (forwarded headers, including X-Forwarded-Prefix).
// An invalid value stops the app at startup; https only in production
public class PublicAddressOptions
{
    public string? PublicBaseUrl { get; init; }
}
