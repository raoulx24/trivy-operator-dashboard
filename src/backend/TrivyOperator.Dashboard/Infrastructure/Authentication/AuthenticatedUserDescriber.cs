using System.Security.Claims;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// the user in the audit lines and the log context: the name claim (per preset) + the stable id.
// Claim names are raw (MapInboundClaims = false)
public static class AuthenticatedUserDescriber
{
    // the one rule for the stable user id, shared by the audit lines and ICurrentUser (the future authorization), so
    // they always agree on who the user is: oid for Entra (sub is per application there), sub otherwise
    public static string? GetUserId(ClaimsPrincipal user) =>
        user.FindFirst("oid")?.Value ?? user.FindFirst("sub")?.Value;

    public static string? Describe(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        string? id = GetUserId(user);
        string name = user.Identity.Name ?? "(no name)";

        return id is null ? name : $"{name} ({id})";
    }
}
