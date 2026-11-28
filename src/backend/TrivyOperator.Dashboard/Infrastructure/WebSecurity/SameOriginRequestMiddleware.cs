using Microsoft.Net.Http.Headers;

namespace TrivyOperator.Dashboard.Infrastructure.WebSecurity;

// rejects (403) cross-origin state changes and WebSocket upgrades, with or without authentication
// - checked: POST/PUT/PATCH/DELETE (a plain HTML form on any site can POST, e.g. the bodyless rebuild/recreate), and
//   WebSocket upgrades: they are GETs, so CORS never sees them (cross-site WebSocket hijacking - a same-site page on
//   another origin, e.g. another subdomain, even gets the Lax auth cookie)
// - allowed: Sec-Fetch-Site = same-origin; or an Origin that is the app's own (PublicBaseUrl when set, else the
//   request's scheme + host, after the forwarded headers) or allowed by AllowedOriginsPolicy; or neither header (not
//   a browser: curl, scripts - with authentication on they need the cookie anyway)
public class SameOriginRequestMiddleware(
    AllowedOriginsPolicy allowedOriginsPolicy,
    PublicAddress publicAddress,
    ILogger<SameOriginRequestMiddleware> logger) : IMiddleware
{
    private const string SecFetchSiteHeader = "Sec-Fetch-Site";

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
            secFetchSite);

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
    }

    private static bool NeedsCheck(HttpContext context)
    {
        string method = context.Request.Method;

        return HttpMethods.IsPost(method) ||
               HttpMethods.IsPut(method) ||
               HttpMethods.IsPatch(method) ||
               HttpMethods.IsDelete(method) ||
               context.WebSockets.IsWebSocketRequest;
    }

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
