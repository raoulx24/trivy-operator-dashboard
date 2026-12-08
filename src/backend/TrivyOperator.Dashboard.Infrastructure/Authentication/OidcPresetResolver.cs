using TrivyOperator.Dashboard.Application.Authentication.Options;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// the claims differ per provider, the flow does not
// - Entra: app roles in "roles"; "groups" becomes an overage reference beyond ~200 groups; userinfo adds nothing
// - ADFS: only what the issuance rules emit; its userinfo endpoint returns almost nothing (sub only)
// - Keycloak: roles and groups need mappers ("roles" flat, multivalued; by default they are nested in realm_access)
public static class OidcPresetResolver
{
    public static OidcClaimSettings Resolve(OidcOptions options)
    {
        OidcClaimSettings defaults = GetPresetDefaults(options.Preset);

        return new OidcClaimSettings(
            NullIfBlank(options.NameClaimType) ?? defaults.NameClaimType,
            NullIfBlank(options.RoleClaimType) ?? defaults.RoleClaimType,
            NullIfBlank(options.GroupsClaimType) ?? defaults.GroupsClaimType,
            options.GetClaimsFromUserInfoEndpoint ?? defaults.GetClaimsFromUserInfoEndpoint
        );
    }

    // scopes the preset always adds to Oidc:Scopes
    // - ADFS: allatclaims - the claims of the issuance transform rules (upn, role, ...) go into the id token too;
    //   without it the id token carries almost nothing (to verify at the first ADFS test)
    public static IReadOnlyList<string> GetPresetScopes(string? preset) =>
        IsPreset(PresetName(preset), OidcPresets.Adfs) ? ["allatclaims",] : [];

    private static string PresetName(string? preset) =>
        string.IsNullOrWhiteSpace(preset) ? OidcPresets.Generic : preset.Trim();

    private static OidcClaimSettings GetPresetDefaults(string? preset)
    {
        string name = PresetName(preset);

        if (IsPreset(name, OidcPresets.Generic))
        {
            return new OidcClaimSettings("preferred_username", "roles", "groups", true);
        }

        if (IsPreset(name, OidcPresets.Entra))
        {
            return new OidcClaimSettings("preferred_username", "roles", "groups", false);
        }

        if (IsPreset(name, OidcPresets.Adfs))
        {
            return new OidcClaimSettings("upn", "role", "group", false);
        }

        if (IsPreset(name, OidcPresets.Keycloak))
        {
            return new OidcClaimSettings("preferred_username", "roles", "groups", true);
        }

        throw new InvalidOperationException(
            $"Authentication:Oidc:Preset '{name}' is unknown; use {OidcPresets.Generic}, {OidcPresets.Entra}, " +
            $"{OidcPresets.Adfs} or {OidcPresets.Keycloak}"
        );
    }

    private static bool IsPreset(string name, string preset) =>
        string.Equals(name, preset, StringComparison.OrdinalIgnoreCase);

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
