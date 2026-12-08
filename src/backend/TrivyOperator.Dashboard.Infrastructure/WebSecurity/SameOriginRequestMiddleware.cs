using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using AuthenticationOptions = TrivyOperator.Dashboard.Application.Authentication.Options.AuthenticationOptions;

namespace TrivyOperator.Dashboard.Infrastructure.WebSecurity;

// rejects (403) cross-origin state changes and WebSocket upgrades, with or without authentication
// - checked: POST/PUT/PATCH/DELETE (a plain HTML form on any site can POST, e.g. the bodyless rebuild/recreate), and
//   WebSocket upgrades: they are GETs, so CORS never sees them (cross-site WebSocket hijacking - a same-site page on
//   another origin, e.g. another subdomain, even gets the Lax auth cookie)
// - allowed: Sec-Fetch-Site = same-origin; or an Origin that is the app's own (PublicBaseUrl when set, else the
//   request's scheme + host, after the forwarded headers) or allowed by AllowedOriginsPolicy; or neither header (not
//   a browser: curl, scripts - with authentication on they need the cookie anyway)
// - the one exception: with authentication on, the POST to the OIDC callback (/signin-oidc). In production the provider
//   sends the authorization code as a cross-site form post (response_mode=form_post, keeps the code out of the ingress
//   logs), so this check would block every sign-in. That endpoint has its own, stronger protection: state, the encrypted
//   correlation cookie, the nonce and PKCE. Exact path match (the handler's own CallbackPath, as the handler matches
//   it), POST only - never widen it to a prefix
public class SameOriginRequestMiddleware(
    AllowedOriginsPolicy allowedOriginsPolicy,
    PublicAddress publicAddress,
    IOptions<AuthenticationOptions> authenticationOptions,
    IOptionsMonitor<OpenIdConnectOptions> oidcOptions,
    ILogger<SameOriginRequestMiddleware> logger
) : IMiddleware
{
    private const string SecFetchSiteHeader = "Sec-Fetch-Site";

    // null with authentication off (no OIDC handler, nothing to exempt)
    private readonly PathString? oidcCallbackPath = authenticationOptions.Value.Enabled
        ? oidcOptions.Get(OpenIdConnectDefaults.AuthenticationScheme).CallbackPath : null;

    // the origin part of PublicBaseUrl (an origin has no path)
    private readonly string? publicOrigin = publicAddress.Origin;

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (!NeedsCheck(context) || IsAllowed(context.Request, out string? origin, out string? secFetchSite))
        {
            await next(context);
            return;
        }

        logger.LogWarning(
            "Cross-origin request rejected: {Method} {Path}, Origin {Origin}, Sec-Fetch-Site {SecFetchSite}",
            context.Request.Method,
            context.Request.Path.Value,
            origin,
            secFetchSite
        );

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
    }

    private bool NeedsCheck(HttpContext context)
    {
        string method = context.Request.Method;

        if (IsOidcCallbackPost(context.Request))
        {
            return false;
        }

        return HttpMethods.IsPost(method) ||
               HttpMethods.IsPut(method) ||
               HttpMethods.IsPatch(method) ||
               HttpMethods.IsDelete(method) ||
               context.WebSockets.IsWebSocketRequest;
    }

    // the same match as the OIDC handler (PathString equality: whole path, case-insensitive; the path base is already
    // split off), so exactly the requests the handler takes as its callback are exempt
    private bool IsOidcCallbackPost(HttpRequest request) =>
        oidcCallbackPath is { HasValue: true, } callbackPath &&
        HttpMethods.IsPost(request.Method) &&
        request.Path == callbackPath;

    private bool IsAllowed(HttpRequest request, out string? origin, out string? secFetchSite)
    {
        secFetchSite = request.Headers[SecFetchSiteHeader].ToString();
        origin = request.Headers[HeaderNames.Origin].ToString();

        if (string.Equals(secFetchSite, "same-origin", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.IsNullOrEmpty(origin))
        {
            // browsers always send Origin with these; Sec-Fetch-Site without Origin is not a case to trust
            return string.IsNullOrEmpty(secFetchSite);
        }

        string? normalizedOrigin = AllowedOriginsPolicy.Normalize(origin);
        string? ownOrigin = publicOrigin ?? AllowedOriginsPolicy.Normalize($"{request.Scheme}://{request.Host}");

        return (normalizedOrigin is not null && normalizedOrigin == ownOrigin) ||
               allowedOriginsPolicy.IsAllowed(origin);
    }
}
