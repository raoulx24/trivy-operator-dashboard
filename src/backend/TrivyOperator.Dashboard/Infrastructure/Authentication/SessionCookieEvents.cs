using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using AuthenticationOptions = TrivyOperator.Dashboard.Application.Authentication.Options.AuthenticationOptions;

namespace TrivyOperator.Dashboard.Infrastructure.Authentication;

// the cookie events (resolved from DI through CookieAuthenticationOptions.EventsType): audit lines, sign-in time,
// absolute timeout; status codes instead of login/access denied pages
public class SessionCookieEvents(IOptions<AuthenticationOptions> options, ILogger<SessionCookieEvents> logger)
    : CookieAuthenticationEvents
{
    // set when the absolute timeout signs the user out, so SigningOut does not log a user sign-out too
    private const string SessionExpiredItemKey = "tod.session_expired";

    private readonly TimeSpan absoluteTimeout = TimeSpan.FromHours(options.Value.Session.AbsoluteTimeoutHours);

    // before the ticket is stored, so the sign-in time goes into the session
    public override Task SigningIn(CookieSigningInContext context)
    {
        context.Properties.Items[InMemoryTicketStore.SignInTimeKey] =
            DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

        logger.LogInformation(
            "Audit: signed in - {AuthenticatedUser}",
            AuthenticatedUserDescriber.Describe(context.Principal));

        return Task.CompletedTask;
    }

    // the store expires the session at the same moment; this is the check on the request path (defense in depth),
    // and it rejects tickets without a sign-in time
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        DateTimeOffset? signIn = InMemoryTicketStore.GetSignInTime(context.Properties);

        if (signIn is not null && DateTimeOffset.UtcNow < signIn.Value.Add(absoluteTimeout))
        {
            return;
        }

        logger.LogInformation(
            "Audit: session expired (absolute timeout) - {AuthenticatedUser}",
            AuthenticatedUserDescriber.Describe(context.Principal));

        context.HttpContext.Items[SessionExpiredItemKey] = true;
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    public override Task SigningOut(CookieSigningOutContext context)
    {
        if (!context.HttpContext.Items.ContainsKey(SessionExpiredItemKey))
        {
            logger.LogInformation(
                "Audit: signed out - {AuthenticatedUser}",
                AuthenticatedUserDescriber.Describe(context.HttpContext.User));
        }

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
