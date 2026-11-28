namespace TrivyOperator.Dashboard.Application.Authentication.Options;

// the Authentication section; read at startup for the composition
// Enabled - off (default): everything is anonymous, as before. On: everything needs a signed-in user, except the
// health endpoints, metrics and swagger (dev). Enabled but misconfigured stops the app at startup (fail closed)
// the redirect URIs use the top-level PublicBaseUrl (PublicAddressOptions) when set
public class AuthenticationOptions
{
    public bool Enabled { get; init; }
    public OidcOptions Oidc { get; init; } = new();
    public SessionOptions Session { get; init; } = new();
    public DataProtectionOptions DataProtection { get; init; } = new();
}
