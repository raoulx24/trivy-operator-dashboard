using System.Security.Claims;
using TrivyOperator.Dashboard.Application.Authentication.Abstractions;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// scoped: the user of the current request, read from the claims with the resolved claim settings (raw claim names,
// MapInboundClaims = false). Outside a request (background services): not authenticated
public class HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor, OidcClaimSettings claimSettings)
    : ICurrentUser
{
    private ClaimsPrincipal? Principal =>
        httpContextAccessor.HttpContext?.User is { Identity.IsAuthenticated: true, } user ? user : null;

    public bool IsAuthenticationEnabled => true;

    public bool IsAuthenticated => Principal is not null;

    public string? Id => Principal is { } principal ? AuthenticatedUserDescriber.GetUserId(principal) : null;

    public string? Name => Principal?.Identity?.Name;

    public string? DisplayName => Principal?.FindFirst("name")?.Value;

    public IReadOnlyList<string> Roles => GetValues(claimSettings.RoleClaimType);

    public IReadOnlyList<string> Groups => GetValues(claimSettings.GroupsClaimType);

    private IReadOnlyList<string> GetValues(string? claimType) =>
        Principal is null || string.IsNullOrEmpty(claimType) ? [] : Principal.FindAll(claimType)
            .Select(claim => claim.Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
}
