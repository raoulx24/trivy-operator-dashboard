using System.Security.Claims;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// the user in the audit lines and the log context: the name claim (per preset) + the stable id - oid for Entra
// (sub is per application there), sub otherwise. Claim names are raw (MapInboundClaims = false)
public static class AuthenticatedUserDescriber
{
    public static string? Describe(ClaimsPrincipal? user)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        string? id = user.FindFirst("oid")?.Value ?? user.FindFirst("sub")?.Value;
        string name = user.Identity.Name ?? "(no name)";

        return id is null ? name : $"{name} ({id})";
    }
}
