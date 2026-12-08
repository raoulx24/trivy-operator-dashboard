using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Globalization;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// the cookie events (resolved from DI through CookieAuthenticationOptions.EventsType): audit lines, sign-in time;
// status codes instead of login/access denied pages. The session timeouts (idle and absolute) are enforced, and their
// expiry audited, by InMemoryTicketStore
public class SessionCookieEvents(ILogger<SessionCookieEvents> logger) : CookieAuthenticationEvents
{
    // before the ticket is stored, so the sign-in time goes into the session (the absolute timeout counts from it)
    public override Task SigningIn(CookieSigningInContext context)
    {
        context.Properties.Items[InMemoryTicketStore.SignInTimeKey] =
            DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

        logger.LogInformation(
            "Audit: signed in - {AuthenticatedUser}",
            AuthenticatedUserDescriber.Describe(context.Principal)
        );

        return Task.CompletedTask;
    }

    public override Task SigningOut(CookieSigningOutContext context)
    {
        logger.LogInformation(
            "Audit: signed out - {AuthenticatedUser}",
            AuthenticatedUserDescriber.Describe(context.HttpContext.User)
        );

        return Task.CompletedTask;
    }

    // the challenge goes to OIDC, so this is not expected
    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;

        return Task.CompletedTask;
    }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;

        return Task.CompletedTask;
    }
}
