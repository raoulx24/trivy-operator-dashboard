namespace TrivyOperator.Dashboard.Application.Authentication.Options;

// the identity provider (one only); authorization code + PKCE, confidential client
// Preset - Generic (default), Entra, Adfs, Keycloak: the defaults of the claim settings below
// Authority - the issuer; the discovery document is read from {Authority}/.well-known/openid-configuration
// Scopes - space delimited; openid is always added
// NameClaimType, RoleClaimType, GroupsClaimType, GetClaimsFromUserInfoEndpoint - empty/null: from the preset
// RequireHttpsMetadata - the discovery document must be HTTPS (concerns the provider, not the dashboard)
public class OidcOptions
{
    public string Preset { get; init; } = OidcPresets.Generic;
    public string Authority { get; init; } = string.Empty;
    public string ClientId { get; init; } = string.Empty;
    public string ClientSecret { get; init; } = string.Empty;
    public string Scopes { get; init; } = "openid profile email";
    public string? NameClaimType { get; init; }
    public string? RoleClaimType { get; init; }
    public string? GroupsClaimType { get; init; }
    public bool? GetClaimsFromUserInfoEndpoint { get; init; }
    public bool RequireHttpsMetadata { get; init; } = true;
}

public static class OidcPresets
{
    public const string Generic = "Generic";
    public const string Entra = "Entra";
    public const string Adfs = "Adfs";
    public const string Keycloak = "Keycloak";
}
