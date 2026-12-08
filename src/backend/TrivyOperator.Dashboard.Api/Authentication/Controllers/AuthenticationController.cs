using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using AuthenticationOptions = TrivyOperator.Dashboard.Application.Authentication.Options.AuthenticationOptions;

namespace TrivyOperator.Dashboard.Api.Authentication.Controllers;

// browser endpoints (redirects), not JSON: no [ApiController] (they are interactive, see
// AuthenticationRequestClassifier) and hidden from swagger. With authentication off they only redirect.
// Return URLs are app-relative ("~/..."), resolved with the request path base, so they stay inside the app under an
// ingress path
[Route("auth")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public class AuthenticationController(IOptions<AuthenticationOptions> options) : ControllerBase
{
    private const string AppRoot = "~/";

    // GET /auth/login?returnUrl=~/some/page - local return URLs only (no open redirect)
    [HttpGet("login")]
    public IActionResult Login(string? returnUrl)
    {
        string target = !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : AppRoot;

        if (!options.Value.Enabled || User.Identity?.IsAuthenticated == true)
        {
            return LocalRedirect(target);
        }

        // the OIDC handler redirects to RedirectUri as is, so "~/" is resolved here
        return Challenge(
            new AuthenticationProperties
            {
                RedirectUri = Url.Content(target),
            },
            OpenIdConnectDefaults.AuthenticationScheme
        );
    }

    // GET /auth/logout - GET so it can be typed; a cross-site logout (logout CSRF) is accepted as low risk.
    // Ends the local session, then the provider's (if it has an end_session_endpoint), then back to the app root
    [HttpGet("logout")]
    public IActionResult Logout()
    {
        if (!options.Value.Enabled)
        {
            return LocalRedirect(AppRoot);
        }

        return SignOut(
            new AuthenticationProperties
            {
                RedirectUri = Url.Content(AppRoot),
            },
            CookieAuthenticationDefaults.AuthenticationScheme,
            OpenIdConnectDefaults.AuthenticationScheme
        );
    }
}
