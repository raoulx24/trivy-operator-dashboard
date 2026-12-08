namespace TrivyOperator.Dashboard.Infrastructure.ImageUpdates.Credentials;

// one docker config entry: "auth" (base64 user:password) or "username" / "password"; IdentityToken is an OAuth
// refresh token (sent with a POST to the token realm); RegistryToken is a bearer token used as is
// Identity is not secret (source file + key): it keys the token cache and appears in logs; ToString never prints
// the secrets
public sealed record RegistryCredential(
    string? Username,
    string? Password,
    string? IdentityToken,
    string? RegistryToken,
    string Identity
)
{
    public bool HasBasic => !string.IsNullOrEmpty(Username) && Password is not null;

    public override string ToString() => Identity;
}
