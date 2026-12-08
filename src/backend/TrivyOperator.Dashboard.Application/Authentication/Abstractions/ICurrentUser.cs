namespace TrivyOperator.Dashboard.Application.Authentication.Abstractions;

// the signed-in user of the current request - the only thing the (future) authorization reads, never raw claims.
// Authentication off: IsAuthenticationEnabled = false, anonymous, and to be treated as allowed everything
public interface ICurrentUser
{
    bool IsAuthenticationEnabled { get; }

    bool IsAuthenticated { get; }

    // stable id: oid (Entra), sub otherwise
    string? Id { get; }

    // the name claim (per preset), e.g. preferred_username
    string? Name { get; }

    // the "name" claim: first name and surname, for display only (not unique, not stable)
    string? DisplayName { get; }

    // the RoleClaimType claims (Entra app roles; Keycloak needs the flat "roles" mapper)
    IReadOnlyList<string> Roles { get; }

    // the GroupsClaimType claims; empty when the provider does not send groups (e.g. Entra with app roles)
    IReadOnlyList<string> Groups { get; }
}
