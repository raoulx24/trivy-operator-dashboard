namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// the claim settings after merging the preset defaults with the explicit overrides
public record OidcClaimSettings(
    string NameClaimType,
    string RoleClaimType,
    string? GroupsClaimType,
    bool GetClaimsFromUserInfoEndpoint
);
